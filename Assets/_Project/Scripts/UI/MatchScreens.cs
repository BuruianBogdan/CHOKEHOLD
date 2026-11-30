using System.Collections.Generic;
using System.Linq;
using System.Text;
using ChokeHold.Gameplay;
using ChokeHold.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChokeHold.UI
{
    /// <summary>
    /// Ecranele meciului, peste HUD:
    ///  - kill feed (dreapta sus): cine pe cine, cu ce, in cap;
    ///  - scoreboard (tine apasat Tab): echipele, kill-uri, morti, banii coechipierilor, ping;
    ///  - lobby-ul din incalzire: cine e in ce echipa, [M] schimba echipa, host-ul porneste meciul cu [Enter];
    ///  - rezultatele la final: castigatorul, scorul, istoria rundelor, cei mai buni, meci nou / meniu.
    /// Sta pe GameMode, langa RoundManager.
    /// </summary>
    public class MatchScreens : MonoBehaviour
    {
        private const int FeedLines = 5;
        private const float FeedTime = 6f;

        private RoundManager rounds;
        private MatchStats stats;

        private TMP_Text feedText;
        private readonly List<(string line, float until)> feed = new List<(string, float)>();

        private RectTransform scoreboard;
        private TMP_Text scoreTitle;
        private TMP_Text[] attackersColumns;
        private TMP_Text[] defendersColumns;

        private RectTransform lobby;
        private TMP_Text lobbyText;

        private RectTransform results;
        private TMP_Text resultsTitle;
        private TMP_Text resultsBody;
        private TMP_Text newMatchLabel;
        private GameObject newMatchButton;
        private bool resultsOpen;

        public bool ScoreboardVisible => scoreboard != null && scoreboard.gameObject.activeSelf;

        /// <summary>Tab tinut din cod (teste, capturi).</summary>
        public bool ForceScoreboard { get; set; }
        public bool ResultsVisible => resultsOpen;
        public string FeedText => feedText != null ? feedText.text : string.Empty;

        private void Start()
        {
            rounds = GetComponent<RoundManager>();
            stats = GetComponent<MatchStats>();
            if (stats != null)
            {
                stats.Killed += OnKilled;
            }
            Build();
        }

        private void OnDestroy()
        {
            if (stats != null)
            {
                stats.Killed -= OnKilled;
            }
            if (resultsOpen)
            {
                PlayerInputGate.Request(false);
            }
        }

        private void Update()
        {
            if (rounds == null)
            {
                return;
            }

            UpdateFeed();

            bool tab = ForceScoreboard || (Keyboard.current != null && Keyboard.current.tabKey.isPressed);
            scoreboard.gameObject.SetActive(tab && rounds.Phase != RoundPhase.MatchEnd);
            if (scoreboard.gameObject.activeSelf)
            {
                FillScoreboard();
            }

            UpdateLobby();
            UpdateResults();
        }

        // ------------------------------------------------------------------
        // Kill feed
        // ------------------------------------------------------------------

        private void OnKilled(KillInfo info)
        {
            if (info.Victim == null)
            {
                return;
            }

            string victim = Colored(info.Victim);
            string weapon = $"<color=#{UIKit.Hex(UIKit.Muted)}>[{info.Weapon}{(info.Headshot ? " · cap" : string.Empty)}]</color>";
            string line = info.Killer == null || info.Killer == info.Victim
                ? $"{weapon} {victim}"
                : $"{Colored(info.Killer)} {weapon} {victim}";
            feed.Add((line, Time.time + FeedTime));
            if (feed.Count > FeedLines)
            {
                feed.RemoveAt(0);
            }
        }

        private static string Colored(TeamMember member) =>
            $"<color=#{UIKit.Hex(UIKit.TeamColor(member.Team))}>{member.DisplayName}</color>";

        private void UpdateFeed()
        {
            feed.RemoveAll(f => Time.time > f.until);
            feedText.text = string.Join("\n", feed.Select(f => f.line));
        }

        // ------------------------------------------------------------------
        // Scoreboard
        // ------------------------------------------------------------------

        private void FillScoreboard()
        {
            scoreTitle.text =
                $"<color=#{UIKit.Hex(UIKit.Attackers)}>ATACATORI {rounds.AttackerScore}</color>   -   " +
                $"<color=#{UIKit.Hex(UIKit.Defenders)}>{rounds.DefenderScore} APARATORI</color>" +
                $"\n<size=55%><color=#{UIKit.Hex(UIKit.Muted)}>runda {Mathf.Max(1, rounds.RoundNumber)} · primul la {rounds.RoundsToWin}</color></size>";
            TeamMember local = rounds.LocalPlayer;
            FillTable(attackersColumns, Team.Attackers, local);
            FillTable(defendersColumns, Team.Defenders, local);
        }

        /// <summary>Coloanele unui tabel (nume, K, D, bani, ping), fiecare un text separat ca sa fie aliniate.</summary>
        private void FillTable(TMP_Text[] columns, Team team, TeamMember local)
        {
            bool ownTeam = local != null && local.Team == team;
            string muted = UIKit.Hex(UIKit.Muted);
            StringBuilder[] cells = { new StringBuilder(), new StringBuilder(), new StringBuilder(), new StringBuilder(), new StringBuilder() };
            string[] headers = { team == Team.Attackers ? "ATACATORI" : "APARATORI", "K", "D", "BANI", "PING" };
            for (int c = 0; c < cells.Length; c++)
            {
                string header = c == 0 ? $"<color=#{UIKit.Hex(UIKit.TeamColor(team))}>{headers[c]}</color>" : $"<color=#{muted}>{headers[c]}</color>";
                cells[c].AppendLine(header);
            }

            IEnumerable<TeamMember> members = TeamMember.All.Where(m => m != null && m.Team == team)
                .OrderByDescending(m => m.IsHuman)
                .ThenByDescending(m => stats != null ? stats.Of(m).Kills : 0)
                .ThenBy(m => stats != null ? stats.Of(m).Deaths : 0)
                .ThenBy(m => m.DisplayName);
            foreach (TeamMember m in members)
            {
                MatchStats.Line line = stats != null ? stats.Of(m) : new MatchStats.Line();
                NetworkPlayer net = m.GetComponent<NetworkPlayer>();
                PlayerEconomy cash = m.GetComponent<PlayerEconomy>();
                int moneyValue = m == local && cash != null ? cash.Money : net != null ? net.Money : -1;
                string[] values =
                {
                    m.DisplayName.Length > 24 ? m.DisplayName.Substring(0, 24) : m.DisplayName,
                    line.Kills.ToString(),
                    line.Deaths.ToString(),
                    ownTeam && moneyValue >= 0 ? $"${moneyValue}" : "-",
                    net != null ? net.Ping.ToString() : m.IsHuman ? "0" : "BOT",
                };
                string color = m == local ? UIKit.Hex(UIKit.Accent) : !m.IsAlive ? "777777" : "FFFFFF";
                for (int c = 0; c < cells.Length; c++)
                {
                    cells[c].AppendLine($"<color=#{color}>{values[c]}</color>");
                }
            }

            for (int c = 0; c < cells.Length; c++)
            {
                columns[c].text = cells[c].ToString();
            }
        }

        private static TMP_Text[] Columns(RectTransform parent, string name, float centerX)
        {
            // nume (stanga), apoi K, D, bani, ping centrate
            float[] x = { -175f, 95f, 155f, 245f, 330f };
            float[] width = { 330f, 60f, 60f, 120f, 80f };
            TMP_Text[] columns = new TMP_Text[x.Length];
            for (int c = 0; c < x.Length; c++)
            {
                columns[c] = UIKit.Text(parent, $"{name} {c}", new Vector2(0.5f, 0.5f), new Vector2(centerX + x[c], -60f),
                    new Vector2(width[c], 560f), 26f, c == 0 ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Top);
                columns[c].lineSpacing = 12f;
                columns[c].textWrappingMode = TextWrappingModes.NoWrap;      // un rand pe jucator, coloanele raman aliniate
                columns[c].overflowMode = TextOverflowModes.Ellipsis;
            }
            return columns;
        }

        // ------------------------------------------------------------------
        // Lobby (incalzire)
        // ------------------------------------------------------------------

        private void UpdateLobby()
        {
            bool warmup = rounds.Phase == RoundPhase.Warmup;
            lobby.gameObject.SetActive(warmup);
            if (!warmup)
            {
                return;
            }

            NetworkPlayer mine = rounds.LocalPlayer != null ? rounds.LocalPlayer.GetComponent<NetworkPlayer>() : null;
            if (mine != null && Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame && !PlayerInputGate.Blocked)
            {
                mine.RequestTeamSwitch();
            }

            bool host = !RoundManager.IsFollower;
            string Names(Team team) => string.Join("\n", TeamMember.All.Where(m => m != null && m.IsHuman && m.Team == team).Select(m => m.DisplayName));
            lobbyText.text =
                "<size=120%>INCALZIRE · LOBBY</size>\n" +
                $"<color=#{UIKit.Hex(UIKit.Attackers)}>ATACATORI</color>\n{Names(Team.Attackers)}\n\n" +
                $"<color=#{UIKit.Hex(UIKit.Defenders)}>APARATORI</color>\n{Names(Team.Defenders)}\n\n" +
                $"<color=#{UIKit.Hex(UIKit.Muted)}>[M] schimba echipa · [Tab] scoreboard</color>\n" +
                (host ? $"<color=#{UIKit.Hex(UIKit.Accent)}>[Enter] porneste meciul</color>"
                      : $"<color=#{UIKit.Hex(UIKit.Muted)}>Asteptam host-ul sa porneasca meciul...</color>");
        }

        // ------------------------------------------------------------------
        // Rezultate
        // ------------------------------------------------------------------

        private void UpdateResults()
        {
            bool show = rounds.Phase == RoundPhase.MatchEnd;
            if (show != resultsOpen)
            {
                resultsOpen = show;
                results.gameObject.SetActive(show);
                PlayerInputGate.Request(show);
                Cursor.lockState = show ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = show;
                if (show)
                {
                    FillResults();
                }
            }
        }

        private void FillResults()
        {
            bool attackersWon = rounds.AttackerScore > rounds.DefenderScore;
            Color color = attackersWon ? UIKit.Attackers : UIKit.Defenders;
            resultsTitle.text = $"<color=#{UIKit.Hex(color)}>{(attackersWon ? "ATACATORII" : "APARATORII")} CASTIGA MECIUL</color>\n" +
                                $"<size=70%>{rounds.AttackerScore} - {rounds.DefenderScore}</size>";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<b>RUNDELE</b>");
            int index = 1;
            foreach ((Team winner, RoundEndReason reason) in rounds.History)
            {
                sb.AppendLine($"<color=#{UIKit.Hex(UIKit.TeamColor(winner))}>{index,2}. {(winner == Team.Attackers ? "Atacatorii" : "Aparatorii")}</color>" +
                              $"  <color=#{UIKit.Hex(UIKit.Muted)}>{RoundHUD.DescribeReason(reason)}</color>");
                index++;
            }

            sb.AppendLine();
            sb.AppendLine("<b>CEI MAI BUNI</b>");
            foreach (TeamMember m in TeamMember.All.Where(m => m != null && m.IsHuman)
                         .OrderByDescending(m => stats != null ? stats.Of(m).Kills : 0).Take(5))
            {
                MatchStats.Line line = stats != null ? stats.Of(m) : new MatchStats.Line();
                sb.AppendLine($"{Colored(m)}  {line.Kills} kill-uri · {line.Deaths} morti");
            }
            resultsBody.text = sb.ToString();

            bool host = !RoundManager.IsFollower;
            newMatchButton.SetActive(host);
            newMatchLabel.text = host ? "Meci nou  [Enter]" : string.Empty;
        }

        // ------------------------------------------------------------------
        // Constructie
        // ------------------------------------------------------------------

        private void Build()
        {
            RectTransform root = UIKit.Canvas(transform, "MatchScreens Canvas", 60, true);
            Vector2 center = new Vector2(0.5f, 0.5f);

            feedText = UIKit.Text(root, "KillFeed", new Vector2(1f, 1f), new Vector2(-330f, -150f), new Vector2(620f, 220f),
                24f, TextAlignmentOptions.TopRight);

            scoreboard = UIKit.Box(root, "Scoreboard", center, Vector2.zero, new Vector2(1500f, 760f), UIKit.Panel);
            scoreTitle = UIKit.Text(scoreboard, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(1400f, 110f), 46f, TextAlignmentOptions.Center);
            attackersColumns = Columns(scoreboard, "Attackers", -370f);
            defendersColumns = Columns(scoreboard, "Defenders", 370f);
            scoreboard.gameObject.SetActive(false);

            lobby = UIKit.Box(root, "Lobby", new Vector2(0f, 0.5f), new Vector2(240f, 80f), new Vector2(420f, 560f), new Color(0f, 0f, 0f, 0.55f));
            lobbyText = UIKit.Text(lobby, "Text", center, Vector2.zero, new Vector2(380f, 520f), 24f, TextAlignmentOptions.Center);
            lobby.gameObject.SetActive(false);

            results = UIKit.Box(root, "Results", center, Vector2.zero, new Vector2(1300f, 860f), UIKit.Panel);
            results.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            resultsTitle = UIKit.Text(results, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1200f, 170f), 60f, TextAlignmentOptions.Center);
            resultsBody = UIKit.Text(results, "Body", center, new Vector2(0f, -20f), new Vector2(1100f, 480f), 26f, TextAlignmentOptions.Top);
            newMatchLabel = UIKit.MakeButton(results, "NewMatch", new Vector2(0.5f, 0f), new Vector2(-220f, 80f), new Vector2(400f, 70f),
                "Meci nou  [Enter]", () => rounds.StartMatch());
            newMatchButton = newMatchLabel.transform.parent.gameObject;
            UIKit.MakeButton(results, "Menu", new Vector2(0.5f, 0f), new Vector2(220f, 80f), new Vector2(400f, 70f),
                "Meniu principal", GameFlow.ReturnToMenu);
            results.gameObject.SetActive(false);
        }
    }
}
