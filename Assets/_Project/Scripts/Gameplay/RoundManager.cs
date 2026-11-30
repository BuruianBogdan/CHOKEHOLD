using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace ChokeHold.Gameplay
{
    public enum RoundPhase
    {
        PreRound,     // freeze time: jucatorii sunt la spawn, nu se pot misca
        Live,         // runda in desfasurare, jammer-ul nepornit
        JammerActive, // Signal Jammer pornit, ruleaza timerul lui
        RoundEnd,     // pauza scurta cu rezultatul rundei
        MatchEnd,     // o echipa a castigat meciul
        Warmup        // lobby inainte de meci: lumea intra, alege echipa, se incalzeste; host-ul porneste meciul
    }

    public enum RoundEndReason
    {
        AttackersEliminated,
        DefendersEliminated,
        TimeExpired,
        JammerCompleted,
        JammerDisabled
    }

    /// <summary>
    /// Bucla de runda: freeze time -> runda -> (jammer pornit) -> sfarsit de runda -> runda urmatoare.
    ///
    /// Reguli de castig:
    ///  - Atacatorii castiga daca jammer-ul ramane pornit pana la capatul timerului sau daca toti aparatorii sunt eliminati.
    ///  - Aparatorii castiga daca expira timpul fara ca jammer-ul sa fie pornit, daca il opresc,
    ///    sau daca elimina toti atacatorii INAINTE sa fie pornit.
    /// </summary>
    public class RoundManager : MonoBehaviour
    {
        [Header("Timpi (secunde)")]
        [Tooltip("Faza de pregatire cand jucatorul e aparator: intareste pereti, monteaza baricade. Atacatorii asteapta.")]
        [SerializeField] private float prepTime = 30f;

        [Tooltip("Pauza scurta la inceput de runda cand jucatorul e atacator (nu are ce pregati).")]
        [SerializeField] private float preRoundTime = 5f;
        [SerializeField] private float roundTime = 100f;
        [FormerlySerializedAs("bombTime")]
        [SerializeField] private float jammerTime = 40f;
        [SerializeField] private float roundEndTime = 5f;

        [Header("Meci")]
        [SerializeField] private int roundsToWin = 7;
        [SerializeField] private Team playerTeam = Team.Attackers;

        [Header("References")]
        [FormerlySerializedAs("bomb")]
        [SerializeField] private SignalJammerController jammer;
        [SerializeField] private DefenderPrepController prep;

        private bool matchIsOver;

        public static RoundManager Instance { get; private set; }

        public RoundPhase Phase { get; private set; }
        public float PhaseTimeRemaining { get; private set; }
        public int RoundNumber { get; private set; }
        public int AttackerScore { get; private set; }
        public int DefenderScore { get; private set; }
        public int RoundsToWin => roundsToWin;
        public float RoundTime => roundTime;

        /// <summary>Secundele trecute din runda propriu-zisa (0 in pregatire); timpul de cumparare se masoara de aici.</summary>
        public float LiveElapsed => Phase == RoundPhase.Live ? roundTime - PhaseTimeRemaining : 0f;
        public Team LastWinner { get; private set; }
        public RoundEndReason LastEndReason { get; private set; }
        /// <summary>Jucatorul de pe acest calculator (in retea apare dupa conectare, deci se cauta din nou cand lipseste).</summary>
        public TeamMember LocalPlayer
        {
            get
            {
                if (localPlayer == null || !localPlayer.IsLocalPlayer)
                {
                    localPlayer = null;
                    foreach (TeamMember member in TeamMember.All)
                    {
                        if (member.IsLocalPlayer)
                        {
                            localPlayer = member;
                            break;
                        }
                    }
                }
                return localPlayer;
            }
        }

        private TeamMember localPlayer;

        /// <summary>Echipa primului jucator (in retea: a host-ului).</summary>
        public Team PlayerTeam => playerTeam;

        /// <summary>
        /// Client in retea (nu server): runda o conduce serverul, aici doar se urmeaza starea primita
        /// (faza, timp, scor). Se seteaza inainte de Start.
        /// </summary>
        public static bool IsFollower { get; set; }

        /// <summary>Meci in retea gazduit: incepe cu incalzirea (lobby) si porneste cand vrea host-ul.</summary>
        public static bool UseWarmup { get; set; }

        /// <summary>Castigatorul si motivul fiecarei runde din meciul curent (ecranul de rezultate).</summary>
        public IReadOnlyList<(Team winner, RoundEndReason reason)> History => history;

        private readonly List<(Team winner, RoundEndReason reason)> history = new List<(Team, RoundEndReason)>();
        private readonly Dictionary<TeamMember, float> warmupDeaths = new Dictionary<TeamMember, float>();
        private const float WarmupRespawn = 3f;

        /// <summary>Host-ul porneste meciul din incalzire (sau unul nou dupa final).</summary>
        public void StartMatch()
        {
            if (IsFollower || (Phase != RoundPhase.Warmup && Phase != RoundPhase.MatchEnd))
            {
                return;
            }
            warmupDeaths.Clear();
            RestartMatch();
        }
        public float JammerTime => jammerTime;
        public SignalJammerController Jammer => jammer;
        public DefenderPrepController Prep => prep;

        public event Action<RoundPhase> PhaseChanged;
        public event Action<Team, RoundEndReason> RoundEnded;

        private void Awake()
        {
            Instance = this;

            if (jammer == null)
            {
                jammer = GetComponent<SignalJammerController>();
            }

            if (prep == null)
            {
                prep = GetComponent<DefenderPrepController>();
            }
        }

        private void OnEnable()
        {
            TeamMember.AnyDied += OnMemberDied;
            Health.CanBeDamaged = DamageAllowed;
        }

        /// <summary>
        /// In pregatire (atacatorii inghetati la spawn, aparatorii pregatesc site-urile) nimeni nu poate rani un
        /// jucator: fara spawn-kill pe atacatorii care nu se pot misca. Peretii, baricadele si tintele raman.
        /// </summary>
        private bool DamageAllowed(Health target)
        {
            if (Phase != RoundPhase.PreRound)
            {
                return true;
            }
            TeamMember member = target.GetComponent<TeamMember>();
            if (member == null || !member.IsHuman)
            {
                return true;
            }
            // doar alt jucator nu te poate rani; caderea sau propria grenada da damage ca de obicei
            TeamMember attacker = Health.PendingAttacker != null ? Health.PendingAttacker : target.LastAttacker;
            return attacker == null || attacker == member || !attacker.IsHuman;
        }

        private void OnDisable()
        {
            TeamMember.AnyDied -= OnMemberDied;
            if (Health.CanBeDamaged == (System.Func<Health, bool>)DamageAllowed)
            {
                Health.CanBeDamaged = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            if (IsFollower)
            {
                return;
            }

            if (LocalPlayer != null)
            {
                LocalPlayer.SetTeam(playerTeam);
            }

            if (UseWarmup)
            {
                SetFreeze(false);
                SetPhase(RoundPhase.Warmup, 0f);
                return;
            }

            StartRound();
        }

        /// <summary>In incalzire cine moare revine la spawn-ul echipei dupa cateva secunde.</summary>
        private void UpdateWarmup()
        {
            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame && !PlayerInputGate.Blocked)
            {
                StartMatch();
                return;
            }

            if (warmupDeaths.Count == 0)
            {
                return;
            }

            SpawnPoint[] spawnPoints = FindObjectsByType<SpawnPoint>();
            foreach (TeamMember member in new List<TeamMember>(warmupDeaths.Keys))
            {
                if (member == null)
                {
                    warmupDeaths.Remove(member);
                    continue;
                }
                if (Time.time - warmupDeaths[member] < WarmupRespawn)
                {
                    continue;
                }
                warmupDeaths.Remove(member);
                if (!member.RespawnsAtSpawnPoint)
                {
                    member.RespawnAtStart();
                    continue;
                }
                SpawnPoint point = FindSpawnPoint(spawnPoints, member.Team, UnityEngine.Random.Range(0, 5));
                if (point != null)
                {
                    member.Respawn(point.transform.position, point.transform.rotation);
                }
            }
        }

        private void Update()
        {
            if (IsFollower)
            {
                // intre doua stari primite de la server timpul curge local, ca ceasul sa nu sara
                PhaseTimeRemaining = Mathf.Max(0f, PhaseTimeRemaining - Time.deltaTime);
                return;
            }

            if (Phase == RoundPhase.Warmup)
            {
                UpdateWarmup();
                return;
            }

            if (Phase == RoundPhase.MatchEnd)
            {
                if (Keyboard.current != null &&
                    Keyboard.current.enterKey.wasPressedThisFrame)
                {
                    RestartMatch();
                }

                return;
            }

            PhaseTimeRemaining -= Time.deltaTime;

            if (PhaseTimeRemaining > 0f)
            {
                return;
            }

            PhaseTimeRemaining = 0f;

            switch (Phase)
            {
                case RoundPhase.PreRound:
                    SetFreeze(false);
                    SetPhase(RoundPhase.Live, roundTime);
                    CheckElimination();     // o echipa intreaga moarta inainte (ex. cazaturi): runda se termina acum
                    break;

                case RoundPhase.Live:
                    EndRound(Team.Defenders, RoundEndReason.TimeExpired);
                    break;

                case RoundPhase.JammerActive:
                    if (jammer != null)
                    {
                        jammer.Complete();
                    }

                    EndRound(Team.Attackers, RoundEndReason.JammerCompleted);
                    break;

                case RoundPhase.RoundEnd:
                    if (matchIsOver)
                    {
                        SetPhase(RoundPhase.MatchEnd, 0f);
                    }
                    else
                    {
                        StartRound();
                    }

                    break;
            }
        }

        // ------------------------------------------------------------------
        // Apelate de SignalJammerController
        // ------------------------------------------------------------------
        public void NotifyJammerActivated()
        {
            if (IsFollower || Phase != RoundPhase.Live)
            {
                return;
            }

            SetPhase(RoundPhase.JammerActive, jammerTime);
        }

        public void NotifyJammerDisabled()
        {
            if (IsFollower || Phase != RoundPhase.JammerActive)
            {
                return;
            }

            EndRound(Team.Defenders, RoundEndReason.JammerDisabled);
        }

        // ------------------------------------------------------------------
        // Runda
        // ------------------------------------------------------------------
        private void StartRound()
        {
            RoundNumber++;

            // Harta revine la starea initiala: pereti sparti refacuti, intariri si baricade scoase.
            Destructible.ResetAll();
            BarricadePoint.ResetAll();

            RespawnEveryone();
            SetFreeze(true);

            if (jammer != null)
            {
                jammer.ResetForRound();
            }

            if (prep != null)
            {
                prep.ResetForRound();
            }

            // Pregatirea lunga are rost doar cand un om apara (local sau din retea).
            bool humanDefends = false;
            foreach (TeamMember member in TeamMember.All)
            {
                humanDefends |= member.IsHuman && member.Team == Team.Defenders;
            }

            SetPhase(RoundPhase.PreRound, humanDefends ? prepTime : preRoundTime);
        }

        /// <summary>
        /// Clientul primeste starea rundei de la server. Schimbarile de faza fac local ce face serverul pe harta
        /// si pe jucatorul local (pereti refacuti, inghetarea atacatorilor, mesajele de final de runda).
        /// </summary>
        public void ApplyServerState(RoundPhase phase, float remaining, int round, int attackers, int defenders,
            Team lastWinner, RoundEndReason lastReason)
        {
            bool newRound = round != RoundNumber;
            RoundPhase previous = Phase;
            if (round < RoundNumber || (newRound && round == 1) || phase == RoundPhase.Warmup)
            {
                history.Clear();       // meci nou (sau incalzire)
            }
            if (phase == RoundPhase.RoundEnd && history.Count < round)
            {
                history.Add((lastWinner, lastReason));
            }
            RoundNumber = round;
            AttackerScore = attackers;
            DefenderScore = defenders;

            if (newRound)
            {
                // ca RespawnEveryone de pe server: copiile celorlalti jucatori invie (isi trimit singuri pozitia),
                // tintele revin la locul lor; jucatorul local e mutat de server (mesaj separat)
                foreach (TeamMember member in new List<TeamMember>(TeamMember.All))
                {
                    if (member.IsLocalPlayer)
                    {
                        continue;
                    }
                    if (member.IsHuman)
                    {
                        member.ReviveInPlace();
                    }
                    else
                    {
                        member.RespawnAtStart();
                    }
                }

                Destructible.ResetAll();
                BarricadePoint.ResetAll();
                if (jammer != null)
                {
                    jammer.ResetForRound();
                }
                if (prep != null)
                {
                    prep.ResetForRound();
                }
            }

            if (phase == previous && !newRound)
            {
                PhaseTimeRemaining = remaining;
                return;
            }

            LastWinner = lastWinner;
            LastEndReason = lastReason;
            SetFreeze(phase == RoundPhase.PreRound);
            SetPhase(phase, remaining);
            if (phase == RoundPhase.RoundEnd)
            {
                RoundEnded?.Invoke(lastWinner, lastReason);
            }
        }

        private void RestartMatch()
        {
            AttackerScore = 0;
            DefenderScore = 0;
            RoundNumber = 0;
            matchIsOver = false;
            history.Clear();

            StartRound();
        }

        private void EndRound(Team winner, RoundEndReason reason)
        {
            if (Phase == RoundPhase.RoundEnd || Phase == RoundPhase.MatchEnd)
            {
                return;
            }

            LastWinner = winner;
            LastEndReason = reason;
            history.Add((winner, reason));

            if (winner == Team.Attackers)
            {
                AttackerScore++;
            }
            else
            {
                DefenderScore++;
            }

            matchIsOver =
                AttackerScore >= roundsToWin ||
                DefenderScore >= roundsToWin;

            SetPhase(RoundPhase.RoundEnd, roundEndTime);
            RoundEnded?.Invoke(winner, reason);

            Debug.Log(
                $"Runda {RoundNumber}: castiga {winner} ({reason}). " +
                $"Scor {AttackerScore} - {DefenderScore}"
            );
        }

        private void SetPhase(RoundPhase phase, float duration)
        {
            Phase = phase;
            PhaseTimeRemaining = duration;
            PhaseChanged?.Invoke(phase);
        }

        private void OnMemberDied(TeamMember member)
        {
            if (!IsFollower && Phase == RoundPhase.Warmup)
            {
                warmupDeaths[member] = Time.time;
                return;
            }

            CheckElimination();
        }

        private void CheckElimination()
        {
            if (IsFollower || (Phase != RoundPhase.Live && Phase != RoundPhase.JammerActive))
            {
                return;
            }

            CountTeam(Team.Attackers, out int attackersTotal, out int attackersAlive);
            CountTeam(Team.Defenders, out int defendersTotal, out int defendersAlive);

            // O echipa fara niciun membru in scena (ex. testezi singur) nu conteaza ca "eliminata".
            if (defendersTotal > 0 && defendersAlive == 0)
            {
                EndRound(Team.Attackers, RoundEndReason.DefendersEliminated);
                return;
            }

            // Cu jammer-ul pornit aparatorii trebuie sa-l si opreasca - eliminarea atacatorilor nu ajunge.
            if (Phase == RoundPhase.Live &&
                attackersTotal > 0 && attackersAlive == 0)
            {
                EndRound(Team.Defenders, RoundEndReason.AttackersEliminated);
            }
        }

        private static void CountTeam(Team team, out int total, out int alive)
        {
            total = 0;
            alive = 0;

            foreach (TeamMember member in TeamMember.All)
            {
                if (member.Team != team)
                {
                    continue;
                }

                total++;

                if (member.IsAlive)
                {
                    alive++;
                }
            }
        }

        // ------------------------------------------------------------------
        // Spawn
        // ------------------------------------------------------------------
        private void RespawnEveryone()
        {
            SpawnPoint[] spawnPoints =
                FindObjectsByType<SpawnPoint>();

            Dictionary<Team, int> nextSpawnIndex = new Dictionary<Team, int>
            {
                { Team.Attackers, 0 },
                { Team.Defenders, 0 }
            };

            // Copie: Respawn nu modifica lista, dar e mai sigur sa nu iteram direct pe ea.
            List<TeamMember> members = new List<TeamMember>(TeamMember.All);

            foreach (TeamMember member in members)
            {
                if (!member.RespawnsAtSpawnPoint)
                {
                    member.RespawnAtStart();
                    continue;
                }

                SpawnPoint spawnPoint = FindSpawnPoint(
                    spawnPoints,
                    member.Team,
                    nextSpawnIndex[member.Team]
                );

                nextSpawnIndex[member.Team]++;

                if (spawnPoint != null)
                {
                    member.Respawn(
                        spawnPoint.transform.position,
                        spawnPoint.transform.rotation
                    );
                }
                else
                {
                    Debug.LogWarning(
                        $"Nu exista SpawnPoint pentru echipa {member.Team}. " +
                        $"{member.name} ramane pe loc.",
                        member
                    );

                    member.RespawnAtStart();
                }
            }
        }

        private static SpawnPoint FindSpawnPoint(
            SpawnPoint[] spawnPoints, Team team, int index)
        {
            List<SpawnPoint> teamPoints = new List<SpawnPoint>();

            foreach (SpawnPoint spawnPoint in spawnPoints)
            {
                if (spawnPoint.Team == team)
                {
                    teamPoints.Add(spawnPoint);
                }
            }

            if (teamPoints.Count == 0)
            {
                return null;
            }

            // FindObjectsByType nu garanteaza ordinea - sortam dupa nume ca sa fie stabil.
            teamPoints.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            return teamPoints[index % teamPoints.Count];
        }

        /// <summary>
        /// In faza de pregatire doar atacatorii stau pe loc; aparatorii se misca si pregatesc site-urile.
        /// </summary>
        private void SetFreeze(bool frozen)
        {
            foreach (TeamMember member in TeamMember.All)
            {
                if (member.FpsController == null)
                {
                    continue;
                }

                bool locked = frozen && member.Team == Team.Attackers;
                member.FpsController.SetInputLock(this, locked);
            }
        }
    }
}
