using UnityEngine;
using UnityEngine.InputSystem;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Obiectivul rundei: cate un Signal Jammer fix in fiecare site (A si B).
    ///  - Atacatorii il pornesc: tin apasat [F] langa el (4 s). Porneste timerul jammer-ului (RoundManager).
    ///  - Aparatorii il opresc: tin apasat [F] langa jammer-ul pornit (7 s).
    ///  - Actiunea se intrerupe la moarte, la o lovitura puternica, daca te departezi sau daca lasi tasta.
    /// Starea: Idle -> Activating -> Active -> Disabling -> Disabled / Overloaded (vezi SignalJammerNode).
    /// </summary>
    public class SignalJammerController : MonoBehaviour
    {
        [Header("Interactiune")]
        [SerializeField] private float activateDuration = 4f;
        [SerializeField] private float disableDuration = 7f;
        [Tooltip("Distanta pe orizontala de la centrul jammer-ului pana la jucator.")]
        [SerializeField] private float interactRange = 2.3f;
        [Tooltip("O lovitura de cel putin atatia HP opreste pornirea sau oprirea (o ia de la capat).")]
        [SerializeField] private float interruptDamage = 15f;

        private RoundManager roundManager;
        private SignalJammerNode[] nodes = new SignalJammerNode[0];
        private SignalJammerNode actionNode;
        private FpsController lockedPlayer;
        private Health watchedHealth;
        private float blockedUntil;

        public SignalJammerNode ActiveNode { get; private set; }
        public bool IsActive => ActiveNode != null;
        public bool IsActivating { get; private set; }
        public bool IsDisabling { get; private set; }
        public bool IsActing => IsActivating || IsDisabling;

        /// <summary>Jucatorul care porneste sau opreste acum jammer-ul.</summary>
        public TeamMember ActingMember { get; private set; }

        /// <summary>Atacatorul care a pornit jammer-ul runda asta (recompensa personala).</summary>
        public TeamMember LastActivator { get; private set; }

        /// <summary>0..1 - progresul actiunii curente.</summary>
        public float ActionProgress { get; private set; }

        /// <summary>Mesaj pentru HUD, gol daca nu e nimic de facut.</summary>
        public string Hint { get; private set; } = string.Empty;

        public SignalJammerNode[] Nodes => nodes;

        /// <summary>Tasta [F] tinuta din cod (teste automate si capturi).</summary>
        public bool ForceHold { get; set; }

        private void Awake()
        {
            roundManager = GetComponent<RoundManager>();
            nodes = FindObjectsByType<SignalJammerNode>();
        }

        private void Start()
        {
            if (roundManager == null)
            {
                roundManager = RoundManager.Instance;
            }
        }

        private void OnDestroy()
        {
            WatchHealth(null);
        }

        public void ResetForRound()
        {
            CancelAction();
            ActiveNode = null;
            LastActivator = null;
            Hint = string.Empty;

            foreach (SignalJammerNode node in nodes)
            {
                node.SetState(JammerState.Idle);
            }
        }

        /// <summary>Timerul a expirat cu jammer-ul pornit: atacatorii castiga, jammer-ul ramane rosu.</summary>
        public void Complete()
        {
            CancelAction();

            if (ActiveNode != null)
            {
                ActiveNode.SetState(JammerState.Overloaded);
            }
        }

        private void Update()
        {
            Hint = string.Empty;

            if (roundManager == null)
            {
                return;
            }

            RoundPhase phase = roundManager.Phase;

            if (ActiveNode != null && phase == RoundPhase.JammerActive)
            {
                ActiveNode.Urgency = 1f - Mathf.Clamp01(roundManager.PhaseTimeRemaining / roundManager.JammerTime);
            }

            if (phase != RoundPhase.Live && phase != RoundPhase.JammerActive)
            {
                CancelAction();
                return;
            }

            TeamMember player = roundManager.LocalPlayer;
            WatchHealth(player != null ? player.Health : null);

            bool pressed = ForceHold || (Keyboard.current != null && Keyboard.current.fKey.isPressed);
            bool holding = pressed && Time.time >= blockedUntil;
            bool acting = false;

            if (player != null && player.IsAlive && player.FpsController != null)
            {
                acting = phase == RoundPhase.Live
                    ? UpdateActivating(player, holding)
                    : UpdateDisabling(player, holding);
            }

            if (!acting)
            {
                CancelAction();
            }
        }

        // ------------------------------------------------------------------
        // Pornire (atacatori)
        // ------------------------------------------------------------------
        private bool UpdateActivating(TeamMember player, bool holding)
        {
            if (player.Team != Team.Attackers)
            {
                return false;
            }

            SignalJammerNode node = NearestInRange(player);

            if (node == null || !player.FpsController.IsGrounded)
            {
                return false;
            }

            if (!holding)
            {
                Hint = $"Tine apasat [F] ca sa pornesti jammer-ul {node.SiteId}";
                return false;
            }

            Begin(player, node, activating: true);
            ActionProgress += Time.deltaTime / activateDuration;
            Hint = $"Pornesti jammer-ul {node.SiteId}...";

            if (ActionProgress >= 1f)
            {
                CancelAction();
                ActiveNode = node;
                LastActivator = player;
                node.Urgency = 0f;
                node.SetState(JammerState.Active);
                roundManager.NotifyJammerActivated();
            }

            return true;
        }

        // ------------------------------------------------------------------
        // Oprire (aparatori)
        // ------------------------------------------------------------------
        private bool UpdateDisabling(TeamMember player, bool holding)
        {
            if (player.Team != Team.Defenders || ActiveNode == null || !InRange(player, ActiveNode))
            {
                return false;
            }

            if (!holding)
            {
                Hint = $"Tine apasat [F] ca sa opresti jammer-ul {ActiveNode.SiteId}";
                return false;
            }

            Begin(player, ActiveNode, activating: false);
            ActionProgress += Time.deltaTime / disableDuration;
            Hint = $"Opresti jammer-ul {ActiveNode.SiteId}...";

            if (ActionProgress >= 1f)
            {
                SignalJammerNode node = ActiveNode;
                CancelAction();
                ActiveNode = null;
                node.SetState(JammerState.Disabled);
                roundManager.NotifyJammerDisabled();
            }

            return true;
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        private void Begin(TeamMember player, SignalJammerNode node, bool activating)
        {
            if (actionNode != node)
            {
                actionNode = node;
                node.SetState(activating ? JammerState.Activating : JammerState.Disabling);
            }

            IsActivating = activating;
            IsDisabling = !activating;
            ActingMember = player;

            if (lockedPlayer != player.FpsController)
            {
                lockedPlayer = player.FpsController;
                lockedPlayer.SetInputLock(this, true);
            }
        }

        private void CancelAction()
        {
            if (actionNode != null)
            {
                // pornirea neterminata il lasa in asteptare; oprirea neterminata il lasa pornit
                actionNode.SetState(actionNode == ActiveNode ? JammerState.Active : JammerState.Idle);
                actionNode = null;
            }

            IsActivating = false;
            IsDisabling = false;
            ActingMember = null;
            ActionProgress = 0f;

            if (lockedPlayer != null)
            {
                lockedPlayer.SetInputLock(this, false);
                lockedPlayer = null;
            }
        }

        private SignalJammerNode NearestInRange(TeamMember player)
        {
            SignalJammerNode best = null;
            float bestDistance = float.MaxValue;

            foreach (SignalJammerNode node in nodes)
            {
                float distance = HorizontalDistance(player, node);
                if (node != null && distance <= interactRange && distance < bestDistance)
                {
                    best = node;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private bool InRange(TeamMember player, SignalJammerNode node)
        {
            return HorizontalDistance(player, node) <= interactRange &&
                   Mathf.Abs(player.transform.position.y - node.Position.y) < 1.5f;
        }

        private static float HorizontalDistance(TeamMember player, SignalJammerNode node)
        {
            Vector3 d = player.transform.position - node.Position;
            return Mathf.Abs(d.y) < 1.5f ? new Vector2(d.x, d.z).magnitude : float.MaxValue;
        }

        private void WatchHealth(Health health)
        {
            if (watchedHealth == health)
            {
                return;
            }

            if (watchedHealth != null)
            {
                watchedHealth.Damaged -= OnDamaged;
            }

            watchedHealth = health;

            if (watchedHealth != null)
            {
                watchedHealth.Damaged += OnDamaged;
            }
        }

        private void OnDamaged(Health _, float damage)
        {
            if (IsActing && damage >= interruptDamage)
            {
                // trebuie sa lase tasta o clipa: progresul o ia de la capat
                CancelAction();
                blockedUntil = Time.time + 0.4f;
            }
        }
    }
}
