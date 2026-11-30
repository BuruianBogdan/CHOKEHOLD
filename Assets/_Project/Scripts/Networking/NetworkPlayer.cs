using ChokeHold.Gameplay;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Jucatorul in retea. Proprietarul il controleaza ca pana acum (FpsController, arme, meniuri) si isi trimite
    /// pozitia (NetworkTransform cu autoritate la proprietar), privirea, ghemuitul, lean-ul si arma din mana.
    /// Pe celelalte calculatoare e o copie: fara camera, fara mainile FP si fara UI, doar corpul de la persoana a
    /// treia animat dupa ce trimite proprietarul.
    ///
    /// Serverul alege echipa (cate un om pe rand in fiecare echipa) si locul de spawn.
    ///
    /// Fundatia retelei: tragerea, damage-ul, economia si obiectivul se sincronizeaza in pasul urmator, deci
    /// deocamdata copiile nu pot fi ranite (Health invulnerabil), ca sa nu apara stari diferite pe calculatoare.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(TeamMember))]
    public class NetworkPlayer : NetworkBehaviour, ChokeHold.UI.BuyMenu.IRelay
    {
        private struct Pose : INetworkSerializeByMemcpy
        {
            public short Pitch;          // grade x 100
            public sbyte Lean;           // -100..100
            public byte Flags;           // 1 ghemuit, 2 pe sol, 4 sprint, 8 pe scara

            public bool Has(byte flag) => (Flags & flag) != 0;
        }

        private const byte Crouch = 1, Grounded = 2, Sprint = 4, Climb = 8;
        private const float SendInterval = 1f / 30f;

        private readonly NetworkVariable<int> team = new NetworkVariable<int>(-1);
        private readonly NetworkVariable<Pose> pose = new NetworkVariable<Pose>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<FixedString64Bytes> weaponId = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // banii: ii calculeaza serverul pe copia lui (PlayerEconomy); scoreboard-ul arata banii coechipierilor
        private readonly NetworkVariable<int> money = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // numele ales in meniu (il trimite proprietarul) si ping-ul (masurat de server)
        private readonly NetworkVariable<FixedString32Bytes> displayName = new NetworkVariable<FixedString32Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<int> ping = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private float nextPing;

        public const string NameKey = "K17.PlayerName";

        public int Money => money.Value;
        public int Ping => ping.Value;

        private PlayerEconomy economy;
        private ChokeHold.UI.BuyMenu buyMenu;

        private TeamMember member;
        private FpsController fps;
        private CharacterVisuals visuals;
        private PlayerLoadout loadout;
        private NetworkTransform netTransform;
        private HitscanWeapon weapon;
        private float nextSend;
        private string shownWeapon;

        public Team Team => (Team)Mathf.Max(0, team.Value);
        public string WeaponId => weaponId.Value.ToString();

        private void Awake()
        {
            member = GetComponent<TeamMember>();
            fps = GetComponent<FpsController>();
            visuals = GetComponent<CharacterVisuals>();
            loadout = GetComponent<PlayerLoadout>();
            netTransform = GetComponent<NetworkTransform>();
            weapon = GetComponentInChildren<HitscanWeapon>(true);
            economy = GetComponent<PlayerEconomy>();
            buyMenu = GetComponent<ChokeHold.UI.BuyMenu>();
        }

        public override void OnNetworkSpawn()
        {
            name = $"Player_{OwnerClientId}";

            if (!IsOwner)
            {
                MakeRemoteCopy();
            }

            team.OnValueChanged += OnTeamChanged;
            member.Respawned += OnRespawned;
            if (IsOwner && weapon != null)
            {
                weapon.Fired += OnFired;
                weapon.ShotTraced += OnShotTraced;
            }

            displayName.OnValueChanged += OnNameChanged;
            if (IsOwner)
            {
                string chosen = PlayerPrefs.GetString(NameKey, string.Empty).Trim();
                displayName.Value = string.IsNullOrEmpty(chosen) ? $"Jucator {OwnerClientId + 1}" : Truncate(chosen, 24);
            }
            ApplyName();

            if (IsOwner && !IsServer && economy != null)
            {
                economy.IsMirror = true;
                money.OnValueChanged += OnMoneyChanged;
                economy.SetFromServer(money.Value);
                ChokeHold.UI.BuyMenu.Relay = this;
            }

            if (IsServer)
            {
                member.RemoteRespawn = IsOwner ? null : SendRespawnToOwner;
                team.Value = (int)ChooseTeam();
                SpawnAtTeamStart();
            }
            else if (team.Value >= 0)
            {
                ApplyTeam((Team)team.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            team.OnValueChanged -= OnTeamChanged;
            member.Respawned -= OnRespawned;
            member.RemoteRespawn = null;
            if (weapon != null)
            {
                weapon.Fired -= OnFired;
                weapon.ShotTraced -= OnShotTraced;
            }
            money.OnValueChanged -= OnMoneyChanged;
            displayName.OnValueChanged -= OnNameChanged;
            if (ReferenceEquals(ChokeHold.UI.BuyMenu.Relay, this))
            {
                ChokeHold.UI.BuyMenu.Relay = null;
            }
        }

        // ------------------------------------------------------------------
        // Nume, ping, schimbarea echipei in incalzire
        // ------------------------------------------------------------------

        private void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current) => ApplyName();

        private void ApplyName()
        {
            string value = displayName.Value.ToString();
            member.DisplayName = string.IsNullOrEmpty(value) ? $"Jucator {OwnerClientId + 1}" : value;
        }

        private static string Truncate(string value, int length) => value.Length <= length ? value : value.Substring(0, length);

        /// <summary>Doar in incalzire: trece in cealalta echipa daca acolo sunt mai putin de 5 oameni.</summary>
        public void RequestTeamSwitch() => TeamSwitchRpc();

        [Rpc(SendTo.Server)]
        private void TeamSwitchRpc()
        {
            RoundManager rounds = RoundManager.Instance;
            if (rounds == null || rounds.Phase != RoundPhase.Warmup)
            {
                return;
            }

            Team other = member.Team == Team.Attackers ? Team.Defenders : Team.Attackers;
            int there = 0;
            foreach (NetworkPlayer p in FindObjectsByType<NetworkPlayer>())
            {
                if (p != this && p.team.Value == (int)other) there++;
            }
            if (there >= 5)
            {
                return;
            }

            team.Value = (int)other;
            SpawnAtTeamStart();
        }

        private void UpdatePing()
        {
            if (Time.unscaledTime < nextPing)
            {
                return;
            }
            nextPing = Time.unscaledTime + 1f;
            int rtt = 0;
            if (OwnerClientId != NetworkManager.ServerClientId &&
                NetworkManager.NetworkConfig.NetworkTransport is Unity.Netcode.Transports.UTP.UnityTransport transport)
            {
                rtt = (int)transport.GetCurrentRtt(OwnerClientId);
            }
            if (ping.Value != rtt)
            {
                ping.Value = rtt;
            }
        }

        // ------------------------------------------------------------------
        // Bani si cumparare (serverul decide)
        // ------------------------------------------------------------------

        private void OnMoneyChanged(int previous, int current)
        {
            economy.SetFromServer(current);
        }

        public void BuyWeapon(WeaponData data) => BuyWeaponRpc(data.name);

        public void BuyGrenade(ChokeHold.Gameplay.Grenades.GrenadeType type) => BuyGrenadeRpc((int)type);

        [Rpc(SendTo.Server)]
        private void BuyWeaponRpc(string id)
        {
            WeaponData data = FindWeapon(id);
            if (data == null || !data.buyable || !data.AvailableTo(member.Team) || buyMenu == null ||
                !buyMenu.CanBuyFor(member) || !economy.Spend(data.price))
            {
                Debug.LogWarning($"[Retea] Cumparare refuzata pentru {name}: {id}");
                return;
            }
            GrantWeaponRpc(id);
        }

        [Rpc(SendTo.Server)]
        private void BuyGrenadeRpc(int type)
        {
            var grenade = (ChokeHold.Gameplay.Grenades.GrenadeType)type;
            if (buyMenu == null || !buyMenu.CanBuyFor(member) ||
                !economy.Spend(ChokeHold.Gameplay.Grenades.GrenadeSpec.Of(grenade).Price))
            {
                Debug.LogWarning($"[Retea] Grenada refuzata pentru {name}: {grenade}");
                return;
            }
            GrantGrenadeRpc(type);
        }

        [Rpc(SendTo.Owner)]
        private void GrantWeaponRpc(string id)
        {
            buyMenu.GrantWeapon(FindWeapon(id));
        }

        [Rpc(SendTo.Owner)]
        private void GrantGrenadeRpc(int type)
        {
            buyMenu.GrantGrenade((ChokeHold.Gameplay.Grenades.GrenadeType)type);
        }

        /// <summary>Arma din mana (pentru recompensa pe kill calculata de server).</summary>
        public WeaponData CurrentWeapon => FindWeapon(WeaponId);

        // ------------------------------------------------------------------
        // Focul (ceilalti vad animatia, aud arma si vad impactul)
        // ------------------------------------------------------------------

        private bool shotPending;

        private void OnFired()
        {
            shotPending = true;         // glontul (ShotTraced) vine imediat; cutitul nu are glont
        }

        private void OnShotTraced(Vector3 origin, Vector3 point, Vector3 normal, bool hit)
        {
            shotPending = false;
            ShotRpc(origin, point, normal, hit);
        }

        private void LateUpdate()
        {
            if (shotPending && IsSpawned && IsOwner)
            {
                shotPending = false;
                ShotRpc(transform.position + Vector3.up * 1.5f, transform.position, Vector3.up, false);
            }
        }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
        private void ShotRpc(Vector3 origin, Vector3 point, Vector3 normal, bool hit)
        {
            if (visuals.Driver != null)
            {
                visuals.Driver.PlayFire();
            }

            if (weapon != null)
            {
                weapon.PlayRemoteShot(FindWeapon(WeaponId), origin, point, normal, hit);
            }
        }

        // ------------------------------------------------------------------
        // Copia de pe alte calculatoare
        // ------------------------------------------------------------------

        /// <summary>
        /// Opreste tot ce citeste tastatura sau deseneaza pe ecranul local: FpsController, camera cu mainile si
        /// arma FP (CameraPivot), inventarul, grenadele, meniurile. Ramane corpul cu hitbox-urile si capsula.
        /// </summary>
        private void MakeRemoteCopy()
        {
            fps.IsRemote = true;

            Transform pivot = transform.Find("CameraPivot");
            if (pivot != null)
            {
                pivot.gameObject.SetActive(false);
            }

            foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
            {
                if (behaviour is NetworkBehaviour || behaviour is TeamMember || behaviour is Health ||
                    behaviour is CharacterVisuals || behaviour is FpsController)
                {
                    continue;
                }
                // pe server copia clientului isi tine banii (castig de runda, kill-uri, jammer)
                if (IsServer && behaviour is PlayerEconomy)
                {
                    continue;
                }
                behaviour.enabled = false;
            }

            foreach (Canvas canvas in GetComponentsInChildren<Canvas>(true))
            {
                canvas.gameObject.SetActive(false);
            }

            visuals.Spawn();            // corp complet, cu umbre normale (nu doar umbra, ca la jucatorul local)
            member.RefreshRole();
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (IsOwner)
            {
                SendState();
            }
            else
            {
                ShowState();
            }

            if (IsServer && economy != null && money.Value != economy.Money)
            {
                money.Value = economy.Money;
            }

            if (IsServer)
            {
                UpdatePing();
            }
        }

        private void SendState()
        {
            if (Time.unscaledTime < nextSend)
            {
                return;
            }
            nextSend = Time.unscaledTime + SendInterval;

            byte flags = 0;
            if (fps.IsCrouching) flags |= Crouch;
            if (fps.IsGrounded) flags |= Grounded;
            if (fps.IsSprinting) flags |= Sprint;
            if (fps.IsClimbing) flags |= Climb;
            Pose next = new Pose
            {
                Pitch = (short)Mathf.RoundToInt(Mathf.Clamp(fps.Pitch, -90f, 90f) * 100f),
                Lean = (sbyte)Mathf.RoundToInt(Mathf.Clamp(fps.Lean, -1f, 1f) * 100f),
                Flags = flags,
            };
            Pose current = pose.Value;
            if (next.Pitch != current.Pitch || next.Lean != current.Lean || next.Flags != current.Flags)
            {
                pose.Value = next;
            }

            string id = loadout != null && loadout.Current != null ? loadout.Current.name : string.Empty;
            if (weaponId.Value.ToString() != id)
            {
                weaponId.Value = id;
            }
        }

        private void ShowState()
        {
            Pose p = pose.Value;
            fps.SetRemoteState(p.Pitch / 100f, p.Lean / 100f, p.Has(Crouch), p.Has(Grounded), p.Has(Sprint), p.Has(Climb));

            string id = weaponId.Value.ToString();
            if (id != shownWeapon)
            {
                shownWeapon = id;
                visuals.AttachWeapon(FindWeapon(id));
            }
        }

        private WeaponData FindWeapon(string id)
        {
            WeaponCatalog catalog = loadout != null ? loadout.Catalog : null;
            if (catalog == null || string.IsNullOrEmpty(id))
            {
                return null;
            }

            foreach (WeaponData data in catalog.weapons)
            {
                if (data != null && data.name == id) return data;
            }
            foreach (WeaponData data in new[] { catalog.attackerKnife, catalog.attackerPistol, catalog.defenderKnife, catalog.defenderPistol })
            {
                if (data != null && data.name == id) return data;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Echipa si spawn (serverul decide)
        // ------------------------------------------------------------------

        private Team ChooseTeam()
        {
            RoundManager rounds = RoundManager.Instance;
            Team first = rounds != null ? rounds.PlayerTeam : Team.Attackers;
            int attackers = 0, defenders = 0;
            foreach (NetworkPlayer other in FindObjectsByType<NetworkPlayer>())
            {
                if (other == this || other.team.Value < 0) continue;
                if ((Team)other.team.Value == Team.Attackers) attackers++;
                else defenders++;
            }

            if (attackers == defenders)
            {
                return first;
            }
            return attackers < defenders ? Team.Attackers : Team.Defenders;
        }

        private void OnTeamChanged(int previous, int current)
        {
            if (current >= 0)
            {
                ApplyTeam((Team)current);
            }
        }

        private void ApplyTeam(Team value)
        {
            if (member.Team == value && visuals.Instance != null)
            {
                return;
            }

            member.SetTeam(value);
            visuals.Spawn();            // modelul echipei (CT / insurgent)
            member.RefreshRole();
            if (!IsOwner)
            {
                shownWeapon = null;     // arma se pune din nou pe modelul nou
            }
        }

        /// <summary>Primul loc liber al echipei (dupa cati oameni sunt deja in ea).</summary>
        private void SpawnAtTeamStart()
        {
            Team value = (Team)team.Value;
            ApplyTeam(value);

            int index = 0;
            foreach (NetworkPlayer other in FindObjectsByType<NetworkPlayer>())
            {
                if (other != this && other.team.Value == team.Value && other.OwnerClientId < OwnerClientId) index++;
            }

            SpawnPoint spawn = PickSpawn(value, index);
            if (spawn != null)
            {
                member.Respawn(spawn.transform.position, spawn.transform.rotation);
            }
        }

        private static SpawnPoint PickSpawn(Team value, int index)
        {
            System.Collections.Generic.List<SpawnPoint> points = new System.Collections.Generic.List<SpawnPoint>();
            foreach (SpawnPoint point in FindObjectsByType<SpawnPoint>())
            {
                if (point.Team == value) points.Add(point);
            }
            if (points.Count == 0) return null;
            points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return points[index % points.Count];
        }

        /// <summary>Pe server, pentru copia unui client: mutarea o face proprietarul (are autoritatea pe pozitie).</summary>
        private bool SendRespawnToOwner(Vector3 position, Quaternion rotation)
        {
            RespawnRpc(position, rotation);
            return true;
        }

        [Rpc(SendTo.Owner)]
        private void RespawnRpc(Vector3 position, Quaternion rotation)
        {
            member.Respawn(position, rotation);
        }

        /// <summary>Saltul la spawn se trimite fara interpolare (altfel celelalte copii ar "zbura" prin harta).</summary>
        private void OnRespawned()
        {
            if (IsSpawned && IsOwner && netTransform != null)
            {
                netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
            }
        }
    }
}
