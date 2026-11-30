using System;
using System.IO;
using System.Text;
using ChokeHold.Gameplay;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Porneste reteaua cand se incarca harta: host (implicit, deci jocul singur merge ca inainte: esti
    /// serverul si unicul jucator) sau client la o adresa.
    ///
    /// Linia de comanda: <c>-join 192.168.1.20</c> (client), <c>-host</c>, <c>-port 7777</c>,
    /// <c>-netlog cale.txt</c> (scrie pozitiile jucatorilor o data pe secunda, pentru teste).
    /// In editor: meniul CHOKEHOLD/Network alege host sau client pentru urmatorul Play.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    [RequireComponent(typeof(UnityTransport))]
    public class NetworkSession : MonoBehaviour
    {
        public const ushort DefaultPort = 7777;
        public const string EditorJoinKey = "K17.NetJoinAddress";

        [SerializeField] private GameObject playerPrefab;
        [Tooltip("Starea rundei trimisa clientilor (NetworkRoundState); o creeaza serverul.")]
        [SerializeField] private GameObject matchStatePrefab;
        [SerializeField] private ushort port = DefaultPort;

        private NetworkManager manager;
        private string joinAddress;
        private string netLogPath;
        private bool testWalk;
        private bool testPlant;
        private int testPlantRound;
        private bool hostWithLobby;
        private bool autoStart;
        private bool fromMenu;
        private float returnToMenuAt = -1f;
        private float nextLog;
        private string status = string.Empty;
        private float statusUntil;

        /// <summary>Acest calculator e doar client (runda o conduce serverul).</summary>
        public static bool IsClientOnly { get; private set; }

        public static NetworkSession Instance { get; private set; }

        public string Status => status;

        private void Awake()
        {
            Instance = this;
            manager = GetComponent<NetworkManager>();
            ReadLaunchOptions();

            IsClientOnly = !string.IsNullOrEmpty(joinAddress);
            RoundManager.IsFollower = IsClientOnly;
            // meci gazduit (din meniu sau -host): lobby de incalzire pana porneste host-ul meciul
            RoundManager.UseWarmup = !IsClientOnly && hostWithLobby;

            // MatchState e inregistrat in lista DefaultNetworkPrefabs (o tine la zi Netcode in editor)
            manager.NetworkConfig.PlayerPrefab = playerPrefab;
            // aceeasi harta e deja incarcata pe toate calculatoarele (un singur nivel): fara incarcare de scene prin retea
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.ConnectionApprovalCallback = Approve;
        }

        private void Start()
        {
            UnityTransport transport = GetComponent<UnityTransport>();
            manager.OnClientConnectedCallback += OnClientConnected;
            manager.OnClientDisconnectCallback += OnClientDisconnected;

            if (IsClientOnly)
            {
                transport.SetConnectionData(joinAddress, port);
                bool ok = manager.StartClient();
                Show(ok ? $"Conectare la {joinAddress}:{port}..." : $"Nu pot porni clientul spre {joinAddress}:{port}", 30f);
            }
            else
            {
                transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
                bool ok = manager.StartHost();
                Show(ok ? $"HOST pe portul {port}" : $"Nu pot porni host-ul pe portul {port} (e deja folosit?)", ok ? 6f : 30f);
                if (ok && matchStatePrefab != null)
                {
                    Instantiate(matchStatePrefab).GetComponent<NetworkObject>().Spawn();
                }
            }
        }

        private void OnDestroy()
        {
            if (manager != null)
            {
                manager.OnClientConnectedCallback -= OnClientConnected;
                manager.OnClientDisconnectCallback -= OnClientDisconnected;
                manager.ConnectionApprovalCallback = null;
            }
            if (Instance == this)
            {
                Instance = null;
            }
            IsClientOnly = false;
            RoundManager.IsFollower = false;
        }

        private void ReadLaunchOptions()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "-join":
                        joinAddress = string.IsNullOrEmpty(next) || next.StartsWith("-") ? "127.0.0.1" : next;
                        break;
                    case "-host":
                        joinAddress = null;
                        hostWithLobby = true;
                        break;
                    case "-autostart":
                        autoStart = true;
                        break;
                    case "-port" when ushort.TryParse(next, out ushort p):
                        port = p;
                        break;
                    case "-netlog" when !string.IsNullOrEmpty(next):
                        netLogPath = next;
                        break;
                    case "-testwalk":
                        testWalk = true;
                        break;
                    case "-testplant":
                        testPlant = true;
                        break;
                }
            }
            bool fromCommandLine = Array.IndexOf(args, "-join") >= 0 || Array.IndexOf(args, "-host") >= 0;
            if (!fromCommandLine && LaunchOptions.Mode != LaunchOptions.LaunchMode.None)
            {
                // ales in meniul principal
                fromCommandLine = true;
                joinAddress = LaunchOptions.Mode == LaunchOptions.LaunchMode.Join ? LaunchOptions.Address : null;
                hostWithLobby = LaunchOptions.Mode == LaunchOptions.LaunchMode.Host;
                port = LaunchOptions.Port;
                fromMenu = true;
            }
#if UNITY_EDITOR
            if (!fromCommandLine)
            {
                joinAddress = UnityEditor.EditorPrefs.GetString(EditorJoinKey, string.Empty);
            }
            if (netLogPath == null && UnityEditor.EditorPrefs.GetBool(EditorJoinKey + ".log", false))
            {
                netLogPath = Path.Combine(Application.dataPath, "..", "Temp", IsJoining ? "net-client.txt" : "net-host.txt");
            }
#endif
        }

        private bool IsJoining => !string.IsNullOrEmpty(joinAddress);

        /// <summary>Accepta pe oricine pana la 10 jucatori (5v5); jucatorul primeste prefab-ul implicit.</summary>
        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int players = manager.ConnectedClientsIds.Count;
            response.Approved = players < 10;
            response.CreatePlayerObject = true;
            response.Reason = response.Approved ? string.Empty : "Meciul e plin (10 jucatori).";
        }

        private void OnClientConnected(ulong clientId)
        {
            if (manager.IsServer)
            {
                Show($"HOST · {manager.ConnectedClientsIds.Count} jucatori conectati", 5f);
            }
            else if (clientId == manager.LocalClientId)
            {
                Show($"Conectat la {joinAddress}:{port}", 5f);
            }
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (manager.IsServer)
            {
                Show($"Un jucator a iesit · {manager.ConnectedClientsIds.Count} jucatori", 5f);
                return;
            }

            string reason = manager.DisconnectReason;
            Show(string.IsNullOrEmpty(reason) ? "Conexiunea cu host-ul s-a pierdut." : reason, 3600f);
            if (fromMenu)
            {
                returnToMenuAt = Time.unscaledTime + 4f;     // mesajul ramane cateva secunde, apoi meniul
            }
        }

        private void Show(string text, float seconds)
        {
            status = text;
            statusUntil = Time.unscaledTime + seconds;
            Debug.Log("[Retea] " + text);
        }

        private void Update()
        {
            if (netLogPath != null && Time.unscaledTime >= nextLog)
            {
                nextLog = Time.unscaledTime + 1f;
                WriteNetLog();
            }

            if (testWalk)
            {
                TestWalk();
            }

            if (testPlant)
            {
                TestPlant();
            }

            // doar pentru teste (-autostart): meciul porneste singur cand intra al doilea jucator
            if (autoStart && manager.IsServer && manager.ConnectedClientsIds.Count >= 2 &&
                RoundManager.Instance != null && RoundManager.Instance.Phase == RoundPhase.Warmup)
            {
                RoundManager.Instance.StartMatch();
            }

            if (returnToMenuAt > 0f && Time.unscaledTime >= returnToMenuAt)
            {
                returnToMenuAt = -1f;
                GameFlow.ReturnToMenu();
            }
        }

        /// <summary>
        /// Doar pentru teste (-testplant): cand incepe o runda in care sunt doi oameni, atacatorul local merge la
        /// jammer-ul A si il porneste (tasta [F] tinuta din cod).
        /// </summary>
        private void TestPlant()
        {
            RoundManager rounds = RoundManager.Instance;
            TeamMember local = rounds != null ? rounds.LocalPlayer : null;
            SignalJammerController jammer = rounds != null ? rounds.Jammer : null;
            if (local == null || jammer == null || local.Team != Team.Attackers || manager.ConnectedClientsIds.Count < 2)
            {
                return;
            }

            if (rounds.Phase == RoundPhase.Live && testPlantRound != rounds.RoundNumber && !jammer.IsActive)
            {
                testPlantRound = rounds.RoundNumber;
                SignalJammerNode node = jammer.NodeAt(0);
                local.Respawn(node.Position + node.transform.forward * 1.4f + Vector3.up * 0.05f, Quaternion.LookRotation(-node.transform.forward));
                jammer.ForceHold = true;
            }

            if (jammer.IsActive || rounds.Phase != RoundPhase.Live)
            {
                jammer.ForceHold = false;
            }
        }

        /// <summary>Doar pentru teste (-testwalk): jucatorul local merge inainte si inapoi, cate 2 s.</summary>
        private void TestWalk()
        {
            TeamMember local = RoundManager.Instance != null ? RoundManager.Instance.LocalPlayer : null;
            if (local == null || local.FpsController == null)
            {
                return;
            }
            float direction = Mathf.FloorToInt(Time.time / 2f) % 2 == 0 ? 1f : -1f;
            local.FpsController.SetSimulatedInput(new Vector2(0f, direction), false, false, false);
        }

        private void WriteNetLog()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append($"t={Time.time:F1} server={manager.IsServer} client={manager.IsClient} connected={manager.IsConnectedClient} local={manager.LocalClientId}");
            RoundManager rounds = RoundManager.Instance;
            if (rounds != null)
            {
                sb.Append($" phase={rounds.Phase} left={rounds.PhaseTimeRemaining:F1} round={rounds.RoundNumber} score={rounds.AttackerScore}-{rounds.DefenderScore}");
                SignalJammerController jammer = rounds.Jammer;
                if (jammer != null)
                {
                    sb.Append($" jammer={(jammer.ActiveNode != null ? jammer.ActiveNode.SiteId : "-")} acting={(jammer.ActingMember != null ? jammer.ActingMember.name : "-")}");
                }
            }
            int doorsOpen = 0;
            foreach (SimpleDoor door in FindObjectsByType<SimpleDoor>())
            {
                if (door.IsOpen) doorsOpen++;
            }
            sb.Append($" doorsOpen={doorsOpen} grenades={FindObjectsByType<Gameplay.Grenades.GrenadeProjectile>().Length}");
            sb.AppendLine();
            foreach (NetworkPlayer player in FindObjectsByType<NetworkPlayer>())
            {
                Transform t = player.transform;
                Health hp = player.GetComponent<Health>();
                PlayerEconomy cash = player.GetComponent<PlayerEconomy>();
                sb.AppendLine($"  {player.name} owner={player.OwnerClientId} mine={player.IsOwner} team={player.Team} hp={hp.CurrentHealth:F0}{(hp.IsDead ? " MORT" : "")} money={(cash != null ? cash.Money : -1)} pos=({t.position.x:F2},{t.position.y:F2},{t.position.z:F2}) yaw={t.eulerAngles.y:F0} weapon={player.WeaponId}");
            }
            foreach (TeamMember member in TeamMember.All)
            {
                if (!member.IsHuman && member.Health.CurrentHealth < member.Health.MaximumHealth)
                {
                    sb.AppendLine($"  tinta {member.name} hp={member.Health.CurrentHealth:F0}{(member.Health.IsDead ? " MORT" : "")}");
                }
            }
            try
            {
                File.AppendAllText(netLogPath, sb.ToString());
            }
            catch (IOException)
            {
            }
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(status) || Time.unscaledTime > statusUntil)
            {
                return;
            }

            GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            style.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
            GUI.Label(new Rect(16f, 12f, 900f, 28f), status, style);
        }
    }
}
