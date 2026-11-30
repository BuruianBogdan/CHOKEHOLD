using System;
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
    ///
    /// Doua straturi:
    ///  - starea oficiala (cine porneste / opreste, ce jammer e pornit), tinuta de server (sau local, fara retea);
    ///  - actiunea jucatorului local: tasta tinuta, bara de progres si blocarea miscarii.
    /// Pe un client din retea actiunea locala trimite serverului inceputul, renuntarea si terminarea (Relay), iar
    /// starea oficiala vine inapoi de la server (ApplyServerState).
    /// </summary>
    public class SignalJammerController : MonoBehaviour
    {
        /// <summary>Legatura cu serverul pentru un client din retea (null fara retea sau pe server).</summary>
        public interface IRelay
        {
            void Begin(int node, bool activating);
            void Cancel();
            void Complete(int node, bool activating);
        }

        public static IRelay Relay { get; set; }

        [Header("Interactiune")]
        [SerializeField] private float activateDuration = 4f;
        [SerializeField] private float disableDuration = 7f;
        [Tooltip("Distanta pe orizontala de la centrul jammer-ului pana la jucator.")]
        [SerializeField] private float interactRange = 2.3f;
        [Tooltip("O lovitura de cel putin atatia HP opreste pornirea sau oprirea (o ia de la capat).")]
        [SerializeField] private float interruptDamage = 15f;

        /// <summary>Cat de devreme poate ajunge terminarea fata de durata (intarzierea retelei).</summary>
        private const float CompleteTolerance = 0.6f;

        private RoundManager roundManager;
        private SignalJammerNode[] nodes = new SignalJammerNode[0];

        // starea oficiala
        private SignalJammerNode actionNode;
        private float actionStart;

        // actiunea jucatorului local
        private SignalJammerNode localNode;
        private float localProgress;
        private FpsController lockedPlayer;
        private Health watchedHealth;
        private float blockedUntil;

        public SignalJammerNode ActiveNode { get; private set; }
        public bool IsActive => ActiveNode != null;

        /// <summary>Cineva (oricine) porneste un jammer acum (pentru animatia de la persoana a treia).</summary>
        public bool IsActivating { get; private set; }

        /// <summary>Cineva (oricine) opreste jammer-ul acum.</summary>
        public bool IsDisabling { get; private set; }

        /// <summary>Jucatorul local tine [F] la un jammer (bara de progres, arma lasata jos).</summary>
        public bool IsActing => localNode != null;

        /// <summary>Jucatorul care porneste sau opreste acum jammer-ul.</summary>
        public TeamMember ActingMember { get; private set; }

        /// <summary>Atacatorul care a pornit jammer-ul runda asta (recompensa personala).</summary>
        public TeamMember LastActivator { get; private set; }

        /// <summary>0..1 - progresul actiunii jucatorului local.</summary>
        public float ActionProgress => localNode != null ? Mathf.Clamp01(localProgress) : 0f;

        /// <summary>Mesaj pentru HUD, gol daca nu e nimic de facut.</summary>
        public string Hint { get; private set; } = string.Empty;

        public SignalJammerNode[] Nodes => nodes;

        /// <summary>Tasta [F] tinuta din cod (teste automate si capturi).</summary>
        public bool ForceHold { get; set; }

        private static bool IsRemoteClient => Relay != null;

        private void Awake()
        {
            roundManager = GetComponent<RoundManager>();
            nodes = FindObjectsByType<SignalJammerNode>();
            // aceeasi ordine pe toate calculatoarele (indicele nodului circula prin retea)
            Array.Sort(nodes, (a, b) => string.CompareOrdinal(a.SiteId + a.name, b.SiteId + b.name));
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

        public int IndexOf(SignalJammerNode node) => Array.IndexOf(nodes, node);

        public SignalJammerNode NodeAt(int index) => index >= 0 && index < nodes.Length ? nodes[index] : null;

        public void ResetForRound()
        {
            StopLocal(false);
            ClearAction();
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
            StopLocal(false);
            ClearAction();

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
                StopLocal(false);
                if (!IsRemoteClient)
                {
                    ClearAction();
                }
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
                    ? LocalActivate(player, holding)
                    : LocalDisable(player, holding);
            }

            if (!acting)
            {
                StopLocal(true);
            }

            if (!IsRemoteClient)
            {
                WatchRemoteActor();
            }
        }

        // ------------------------------------------------------------------
        // Actiunea jucatorului local
        // ------------------------------------------------------------------
        private bool LocalActivate(TeamMember player, bool holding)
        {
            if (player.Team != Team.Attackers || ActiveNode != null)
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

            return Progress(player, node, true, activateDuration, $"Pornesti jammer-ul {node.SiteId}...");
        }

        private bool LocalDisable(TeamMember player, bool holding)
        {
            if (player.Team != Team.Defenders || ActiveNode == null || !InRange(player, ActiveNode, 0f))
            {
                return false;
            }

            if (!holding)
            {
                Hint = $"Tine apasat [F] ca sa opresti jammer-ul {ActiveNode.SiteId}";
                return false;
            }

            return Progress(player, ActiveNode, false, disableDuration, $"Opresti jammer-ul {ActiveNode.SiteId}...");
        }

        private bool Progress(TeamMember player, SignalJammerNode node, bool activating, float duration, string hint)
        {
            if (localNode != node)
            {
                StopLocal(true);
                if (IsRemoteClient)
                {
                    Relay.Begin(IndexOf(node), activating);
                }
                else if (!ServerBegin(player, node, activating))
                {
                    Hint = "Altcineva foloseste deja jammer-ul";
                    return false;
                }

                localNode = node;
                localProgress = 0f;
                lockedPlayer = player.FpsController;
                lockedPlayer.SetInputLock(this, true);
            }

            localProgress += Time.deltaTime / duration;
            Hint = hint;

            if (localProgress >= 1f)
            {
                SignalJammerNode done = localNode;
                StopLocal(false);
                if (IsRemoteClient)
                {
                    Relay.Complete(IndexOf(done), activating);
                }
                else
                {
                    ServerComplete(player, done, activating);
                }
            }

            return true;
        }

        /// <summary>Jucatorul local nu mai tine [F] (sau a fost lovit, s-a departat, runda s-a terminat).</summary>
        private void StopLocal(bool notify)
        {
            if (localNode != null && notify)
            {
                if (IsRemoteClient)
                {
                    Relay.Cancel();
                }
                else if (roundManager != null && roundManager.LocalPlayer != null)
                {
                    ServerCancel(roundManager.LocalPlayer);
                }
            }

            localNode = null;
            localProgress = 0f;

            if (lockedPlayer != null)
            {
                lockedPlayer.SetInputLock(this, false);
                lockedPlayer = null;
            }
        }

        // ------------------------------------------------------------------
        // Starea oficiala (server sau fara retea)
        // ------------------------------------------------------------------

        /// <summary>Incepe pornirea / oprirea; refuza daca altcineva o face deja sau daca nu se poate acum.</summary>
        public bool ServerBegin(TeamMember actor, SignalJammerNode node, bool activating)
        {
            if (actor == null || node == null || !actor.IsAlive || roundManager == null)
            {
                return false;
            }

            if (ActingMember != null && ActingMember != actor)
            {
                return false;
            }

            bool allowed = activating
                ? roundManager.Phase == RoundPhase.Live && actor.Team == Team.Attackers && ActiveNode == null
                : roundManager.Phase == RoundPhase.JammerActive && actor.Team == Team.Defenders && node == ActiveNode;
            if (!allowed || !InRange(actor, node, 1f))
            {
                return false;
            }

            if (actionNode != node || ActingMember != actor)
            {
                ClearAction();
                actionNode = node;
                actionStart = Time.time;
                node.SetState(activating ? JammerState.Activating : JammerState.Disabling);
            }

            ActingMember = actor;
            IsActivating = activating;
            IsDisabling = !activating;
            return true;
        }

        public void ServerCancel(TeamMember actor)
        {
            if (ActingMember == actor)
            {
                ClearAction();
            }
        }

        /// <summary>Terminarea: doar daca a inceput la serverul acesta si a trecut destul timp.</summary>
        public void ServerComplete(TeamMember actor, SignalJammerNode node, bool activating)
        {
            if (ActingMember != actor || actionNode != node || IsActivating != activating || !actor.IsAlive)
            {
                return;
            }

            float duration = activating ? activateDuration : disableDuration;
            if (Time.time - actionStart < duration - CompleteTolerance)
            {
                return;
            }

            ClearAction();

            if (activating)
            {
                ActiveNode = node;
                LastActivator = actor;
                node.Urgency = 0f;
                node.SetState(JammerState.Active);
                roundManager.NotifyJammerActivated();
            }
            else
            {
                ActiveNode = null;
                node.SetState(JammerState.Disabled);
                roundManager.NotifyJammerDisabled();
            }
        }

        /// <summary>Pe server: cel care porneste / opreste din retea a murit sau s-a departat.</summary>
        private void WatchRemoteActor()
        {
            if (ActingMember == null || (roundManager != null && ActingMember == roundManager.LocalPlayer))
            {
                return;
            }

            if (!ActingMember.IsAlive || actionNode == null || !InRange(ActingMember, actionNode, 1.5f))
            {
                ClearAction();
            }
        }

        private void ClearAction()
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
        }

        /// <summary>Client din retea: starea oficiala primita de la server.</summary>
        public void ApplyServerState(int activeIndex, TeamMember actor, bool activating, TeamMember lastActivator, JammerState[] states)
        {
            ActiveNode = NodeAt(activeIndex);
            ActingMember = actor;
            IsActivating = actor != null && activating;
            IsDisabling = actor != null && !activating;
            LastActivator = lastActivator;

            for (int i = 0; i < nodes.Length && i < states.Length; i++)
            {
                if (nodes[i].State != states[i])
                {
                    nodes[i].SetState(states[i]);
                }
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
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

        private bool InRange(TeamMember player, SignalJammerNode node, float tolerance)
        {
            return HorizontalDistance(player, node) <= interactRange + tolerance &&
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
                StopLocal(true);
                blockedUntil = Time.time + 0.4f;
            }
        }
    }
}
