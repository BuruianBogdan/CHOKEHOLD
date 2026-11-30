using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChokeHold.Gameplay
{
    /// <summary>Un kill pentru kill feed.</summary>
    public struct KillInfo
    {
        public TeamMember Killer;      // null = mediul (sau necunoscut)
        public TeamMember Victim;
        public string Weapon;
        public bool Headshot;
    }

    /// <summary>
    /// Kill-uri si morti pe meci, pentru scoreboard si kill feed. Pe server (sau fara retea) le numara din
    /// mortile jucatorilor (cine a dat ultima lovitura); pe clienti vin de la server, kill cu kill (ApplyKill).
    /// Se reiau de la zero la inceputul fiecarui meci. Sta pe GameMode, langa RoundManager.
    /// </summary>
    public class MatchStats : MonoBehaviour
    {
        public sealed class Line
        {
            public int Kills;
            public int Deaths;
        }

        private readonly Dictionary<TeamMember, Line> lines = new Dictionary<TeamMember, Line>();
        private RoundManager rounds;

        public static MatchStats Instance { get; private set; }

        /// <summary>Un kill nou (afisat in kill feed; pe server reteaua il trimite clientilor).</summary>
        public event Action<KillInfo> Killed;

        private void Awake()
        {
            Instance = this;
            rounds = GetComponent<RoundManager>();
        }

        private void OnEnable()
        {
            TeamMember.AnyDied += OnDied;
            if (rounds != null)
            {
                rounds.PhaseChanged += OnPhaseChanged;
            }
        }

        private void OnDisable()
        {
            TeamMember.AnyDied -= OnDied;
            if (rounds != null)
            {
                rounds.PhaseChanged -= OnPhaseChanged;
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public Line Of(TeamMember member)
        {
            if (member == null)
            {
                return new Line();
            }
            if (!lines.TryGetValue(member, out Line line))
            {
                line = new Line();
                lines[member] = line;
            }
            return line;
        }

        private void OnPhaseChanged(RoundPhase phase)
        {
            // meci nou: prima runda incepe (si dupa incalzire)
            if ((phase == RoundPhase.PreRound && rounds.RoundNumber == 1) || phase == RoundPhase.Warmup)
            {
                lines.Clear();
            }
        }

        private void OnDied(TeamMember victim)
        {
            if (RoundManager.IsFollower)
            {
                return;     // pe client kill-urile vin de la server
            }

            Health health = victim.Health;
            KillInfo info = new KillInfo
            {
                Killer = health.LastAttacker,
                Victim = victim,
                Weapon = string.IsNullOrEmpty(health.LastWeapon) ? "?" : health.LastWeapon,
                Headshot = health.LastHeadshot,
            };
            ApplyKill(info);
        }

        /// <summary>Numara kill-ul si il anunta (pe client: kill-ul primit de la server).</summary>
        public void ApplyKill(KillInfo info)
        {
            if (info.Victim != null)
            {
                Of(info.Victim).Deaths++;
            }
            // sinuciderea (cadere, propria grenada) si coechipierii nu dau kill
            if (info.Killer != null && info.Killer != info.Victim && (info.Victim == null || info.Killer.Team != info.Victim.Team))
            {
                Of(info.Killer).Kills++;
            }
            Killed?.Invoke(info);
        }
    }
}
