using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ChokeHold.Gameplay
{
    public enum PressureLevel
    {
        Idle,        // fara lupta in zona: lumini normale
        Contested,   // ambele echipe in zona: alarma, girofare, CONTESTED pe HUD
        Overloaded   // disputa prelungita: alarma mai rapida si mai tare, OVERLOADED pe HUD
    }

    /// <summary>
    /// Pressure State (documentul de design, 8.2): cand ambele echipe sunt in acelasi site (A sau B) o perioada,
    /// zona intra in alarma. E in primul rand feedback; nu are efecte mecanice. Girofarele unui site se aprind si
    /// cat timp jammer-ul lui e pornit.
    /// </summary>
    public class PressureState : MonoBehaviour
    {
        [SerializeField] private float contestDelay = 1.5f;
        [SerializeField] private float overloadDelay = 10f;
        [SerializeField] private float releaseDelay = 2.5f;
        [Tooltip("Girofarele apartin site-ului daca sunt in volumul lui, marit cu atat.")]
        [SerializeField] private float beaconReach = 4f;

        private class Site
        {
            public JammerSite Zone;
            public readonly List<AlarmBeacon> Beacons = new List<AlarmBeacon>();
            public float Contested;     // secunde de disputa continua
            public float Calm;          // secunde fara disputa
            public PressureLevel Level;
        }

        private readonly List<Site> sites = new List<Site>();
        private RoundManager rounds;
        private float tick;

        public static PressureState Instance { get; private set; }

        /// <summary>Starea site-ului in care e jucatorul local (Idle daca nu e in niciunul).</summary>
        public PressureLevel LocalLevel { get; private set; }
        public string LocalSiteId { get; private set; } = string.Empty;

        private void Awake()
        {
            Instance = this;
            rounds = GetComponent<RoundManager>();
            foreach (JammerSite zone in FindObjectsByType<JammerSite>())
            {
                sites.Add(new Site { Zone = zone });
            }

            foreach (AlarmBeacon beacon in FindObjectsByType<AlarmBeacon>())
            {
                Site owner = sites
                    .Where(s => Grown(s.Zone).Contains(beacon.transform.position))
                    .OrderBy(s => (s.Zone.transform.position - beacon.transform.position).sqrMagnitude)
                    .FirstOrDefault();
                owner?.Beacons.Add(beacon);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private Bounds Grown(JammerSite zone)
        {
            Bounds b = zone.GetComponent<BoxCollider>().bounds;
            b.Expand(new Vector3(beaconReach * 2f, beaconReach * 2f, beaconReach * 2f));
            return b;
        }

        private void Update()
        {
            if (rounds == null)
            {
                rounds = RoundManager.Instance;
            }

            tick += Time.deltaTime;
            if (tick < 0.2f)
            {
                return;
            }
            float dt = tick;
            tick = 0f;

            bool live = rounds != null && (rounds.Phase == RoundPhase.Live || rounds.Phase == RoundPhase.JammerActive);
            TeamMember local = rounds != null ? rounds.LocalPlayer : null;
            LocalLevel = PressureLevel.Idle;
            LocalSiteId = string.Empty;

            foreach (Site site in sites)
            {
                bool attackers = false, defenders = false;
                if (live)
                {
                    foreach (TeamMember m in TeamMember.All)
                    {
                        if (!m.IsAlive || !site.Zone.Contains(m.transform.position + Vector3.up))
                        {
                            continue;
                        }
                        attackers |= m.Team == Team.Attackers;
                        defenders |= m.Team == Team.Defenders;
                    }
                }

                if (attackers && defenders)
                {
                    site.Contested += dt;
                    site.Calm = 0f;
                }
                else
                {
                    site.Calm += dt;
                    if (site.Calm >= releaseDelay || !live)
                    {
                        site.Contested = 0f;
                    }
                }

                site.Level = site.Contested >= overloadDelay ? PressureLevel.Overloaded
                    : site.Contested >= contestDelay ? PressureLevel.Contested
                    : PressureLevel.Idle;

                bool jammerHere = rounds != null && rounds.Jammer != null && rounds.Jammer.IsActive &&
                                  rounds.Jammer.ActiveNode.SiteId == site.Zone.SiteId && rounds.Phase == RoundPhase.JammerActive;
                float beaconLevel = site.Level == PressureLevel.Overloaded ? 2f
                    : site.Level == PressureLevel.Contested || jammerHere ? 1f
                    : 0f;
                foreach (AlarmBeacon beacon in site.Beacons)
                {
                    beacon.SetLevel(beaconLevel);
                }

                if (local != null && local.IsAlive && site.Zone.Contains(local.transform.position + Vector3.up))
                {
                    LocalLevel = site.Level;
                    LocalSiteId = site.Zone.SiteId;
                }
            }
        }
    }
}
