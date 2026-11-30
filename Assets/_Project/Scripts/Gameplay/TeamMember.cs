using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Orice participant la runda: jucatorul, un bot sau un manechin de test.
    /// Leaga Health de echipa si stie sa "moara" si sa fie respawnat fara a fi distrus.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class TeamMember : MonoBehaviour
    {
        [SerializeField] private Team team = Team.Attackers;

        [Tooltip("Jucatorii si botii pleaca din SpawnPoint-urile echipei. Manechinele de test raman unde au fost puse.")]
        [SerializeField] private bool respawnAtSpawnPoint = true;

        private static readonly List<TeamMember> all = new List<TeamMember>();

        private Health health;
        private FpsController fpsController;
        private HitscanWeapon weapon;
        private CharacterController characterController;
        private Renderer[] renderers;
        private Collider[] colliders;

        private Vector3 startPosition;
        private Quaternion startRotation;

        public static IReadOnlyList<TeamMember> All => all;

        /// <summary>Anunta moartea oricarui membru (RoundManager verifica eliminarea).</summary>
        public static event Action<TeamMember> AnyDied;

        public Team Team => team;
        public Health Health => health;
        public FpsController FpsController => fpsController;
        public bool IsAlive => health != null && !health.IsDead;
        /// <summary>Jucatorul care se joaca pe acest calculator (nu copia unui jucator din retea, nu o tinta).</summary>
        public bool IsLocalPlayer => fpsController != null && !fpsController.IsRemote;

        /// <summary>Un om (local sau din retea), nu o tinta de antrenament.</summary>
        public bool IsHuman => fpsController != null;

        private string displayName;

        /// <summary>Numele din scoreboard si kill feed (al jucatorului din meniu; tintele: "Tinta ...").</summary>
        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(displayName))
                {
                    return displayName;
                }
                if (!name.StartsWith("Dummy_"))
                {
                    return name.Replace('_', ' ');
                }
                // tintele: "Dummy_Defender_SiteA" -> "Tinta SiteA" (echipa se vede din culoare si tabel)
                string rest = name.Substring(6).Replace("Defender_", string.Empty).Replace("Attacker_", string.Empty);
                return "Tinta " + rest.Replace('_', ' ');
            }
            set => displayName = value;
        }
        public bool RespawnsAtSpawnPoint => respawnAtSpawnPoint;

        /// <summary>
        /// Pe server, pentru copia unui jucator din retea: trimite respawn-ul proprietarului (el isi muta singur
        /// pozitia). Intoarce true daca s-a ocupat de mutare.
        /// </summary>
        public Func<Vector3, Quaternion, bool> RemoteRespawn { get; set; }

        /// <summary>Dupa ce jucatorul a fost mutat la respawn (reteaua trimite saltul fara interpolare).</summary>
        public event Action Respawned;

        private void Awake()
        {
            health = GetComponent<Health>();
            health.DestroyOnDeath = false;

            fpsController = GetComponent<FpsController>();
            weapon = GetComponentInChildren<HitscanWeapon>(true);
            characterController = GetComponent<CharacterController>();

            RefreshRole();

            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        /// <summary>Dupa ce reteaua a stabilit cine controleaza jucatorul (sau dupa ce s-a schimbat modelul).</summary>
        public void RefreshRole()
        {
            renderers = IsLocalPlayer ? null : GetComponentsInChildren<Renderer>(true);
            colliders = IsLocalPlayer ? null : GetComponentsInChildren<Collider>(true);
        }

        private void OnEnable()
        {
            all.Add(this);
            health.Died += OnHealthDied;
        }

        private void OnDisable()
        {
            all.Remove(this);
            health.Died -= OnHealthDied;
        }

        public void SetTeam(Team newTeam)
        {
            team = newTeam;
        }

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            bool wasDead = health.IsDead;

            // Copia unui jucator din retea: proprietarul se muta singur si isi reface inventarul.
            if (RemoteRespawn != null && RemoteRespawn(position, rotation))
            {
                health.ResetHealth();
                SetAliveState(true);
                return;
            }

            // CharacterController suprascrie pozitia daca e activ in timpul teleportarii.
            if (characterController != null)
            {
                characterController.enabled = false;
            }

            transform.SetPositionAndRotation(position, rotation);
            if (fpsController != null)
            {
                fpsController.ResetMotion();
            }

            if (characterController != null)
            {
                characterController.enabled = true;
            }

            health.ResetHealth();
            SetAliveState(true);
            Respawned?.Invoke();

            // Jucatorul are inventar (arme pastrate intre runde, ca in CS); altfel doar incarcatorul se umple.
            PlayerLoadout loadout = GetComponent<PlayerLoadout>();
            if (loadout != null)
            {
                loadout.OnRespawn(wasDead);
            }
            else if (weapon != null)
            {
                weapon.RefillAmmo();
            }
        }

        /// <summary>
        /// Pe client, la runda noua: copia unui jucator din retea revine la viata pe loc (pozitia o trimite
        /// proprietarul lui).
        /// </summary>
        public void ReviveInPlace()
        {
            health.ResetHealth();
            SetAliveState(true);
        }

        public void RespawnAtStart()
        {
            Respawn(startPosition, startRotation);
        }

        private void OnHealthDied(Health _)
        {
            SetAliveState(false);
            AnyDied?.Invoke(this);
        }

        private void SetAliveState(bool alive)
        {
            // Personajele cu ragdoll raman vizibile dupa moarte; Ragdoll le opreste hitbox-urile.
            Ragdoll ragdoll = GetComponentInChildren<Ragdoll>(true);
            if (ragdoll != null)
            {
                ragdoll.SetAlive(alive);

                if (!IsLocalPlayer)
                {
                    return;
                }
            }

            if (IsLocalPlayer)
            {
                // Jucatorul mort ramane pe loc si poate doar sa se uite in jur.
                fpsController.SetInputLock(this, !alive);

                if (weapon != null)
                {
                    weapon.enabled = alive;
                }

                return;
            }

            foreach (Renderer memberRenderer in renderers)
            {
                if (memberRenderer != null)
                {
                    memberRenderer.enabled = alive;
                }
            }

            foreach (Collider memberCollider in colliders)
            {
                if (memberCollider != null)
                {
                    memberCollider.enabled = alive;
                }
            }
        }
    }
}
