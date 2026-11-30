using System.Linq;
using System.Net;
using System.Net.Sockets;
using ChokeHold.Networking;
using TMPro;
using UnityEngine;

namespace ChokeHold.UI
{
    /// <summary>
    /// Meniul principal (scena MainMenu): numele jucatorului, joc singur, gazduieste (prietenii intra la adresa
    /// ta), intra la cineva dupa adresa IP, iesire. Numele si ultima adresa se tin minte.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        private const string LastJoinKey = "K17.LastJoinAddress";

        private TMP_InputField nameField;
        private TMP_InputField addressField;
        private TMP_Text status;

        private void Start()
        {
            // pornit cu -host / -join (servere, teste): direct pe harta, linia de comanda decide
            string[] args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-host") >= 0 || System.Array.IndexOf(args, "-join") >= 0)
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(GameFlow.MapScene);
                return;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Build();
        }

        private void Build()
        {
            RectTransform root = UIKit.Canvas(transform, "MainMenu Canvas", 10, true);
            Vector2 center = new Vector2(0.5f, 0.5f);

            UIKit.Text(root, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1400f, 160f), 120f,
                TextAlignmentOptions.Center, UIKit.Accent).text = "CHOKEHOLD";
            UIKit.Text(root, "Subtitle", new Vector2(0.5f, 1f), new Vector2(0f, -265f), new Vector2(1400f, 50f), 30f,
                TextAlignmentOptions.Center, UIKit.Muted).text = "Blacksite K-17  ·  5v5 tactic";

            RectTransform panel = UIKit.Box(root, "Panel", center, new Vector2(0f, -90f), new Vector2(760f, 640f), UIKit.Panel);

            UIKit.Text(panel, "NameLabel", new Vector2(0.5f, 1f), new Vector2(-215f, -60f), new Vector2(260f, 50f), 26f,
                TextAlignmentOptions.Left, UIKit.Muted).text = "Numele tau";
            nameField = UIKit.Input(panel, "Name", new Vector2(0.5f, 1f), new Vector2(110f, -60f), new Vector2(400f, 56f),
                PlayerPrefs.GetString(NetworkPlayer.NameKey, string.Empty), "Jucator");
            nameField.characterLimit = 24;

            UIKit.MakeButton(panel, "Solo", new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(640f, 70f),
                "Joc singur (cu tinte)", () => Launch(LaunchOptions.LaunchMode.Solo));
            UIKit.MakeButton(panel, "Host", new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(640f, 70f),
                "Gazduieste un meci", () => Launch(LaunchOptions.LaunchMode.Host));

            UIKit.Text(panel, "HostInfo", new Vector2(0.5f, 1f), new Vector2(0f, -305f), new Vector2(700f, 36f), 20f,
                TextAlignmentOptions.Center, UIKit.Muted).text = $"Prietenii intra la adresa ta: {LocalAddress()}  (port {NetworkSession.DefaultPort}, UDP)";

            addressField = UIKit.Input(panel, "Address", new Vector2(0.5f, 1f), new Vector2(-130f, -385f), new Vector2(380f, 70f),
                PlayerPrefs.GetString(LastJoinKey, "127.0.0.1"), "adresa IP a host-ului");
            UIKit.MakeButton(panel, "Join", new Vector2(0.5f, 1f), new Vector2(195f, -385f), new Vector2(250f, 70f),
                "Intra", () => Launch(LaunchOptions.LaunchMode.Join));

            UIKit.MakeButton(panel, "Quit", new Vector2(0.5f, 1f), new Vector2(0f, -490f), new Vector2(640f, 70f),
                "Iesire", Quit);

            status = UIKit.Text(panel, "Status", new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(700f, 40f), 22f,
                TextAlignmentOptions.Center, UIKit.Accent);

            UIKit.Text(root, "Controls", new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(1600f, 40f), 20f,
                TextAlignmentOptions.Center, UIKit.Muted).text =
                "WASD · Shift sprint · Ctrl ghemuit · Q / E lean · F jammer / usi · B cumparare · G grenade · Tab scoreboard · Esc setari";
        }

        private void Launch(LaunchOptions.LaunchMode mode)
        {
            PlayerPrefs.SetString(NetworkPlayer.NameKey, nameField.text.Trim());
            string address = addressField.text.Trim();
            if (mode == LaunchOptions.LaunchMode.Join)
            {
                if (string.IsNullOrEmpty(address))
                {
                    status.text = "Scrie adresa IP a host-ului.";
                    return;
                }
                PlayerPrefs.SetString(LastJoinKey, address);
            }
            PlayerPrefs.Save();
            status.text = mode == LaunchOptions.LaunchMode.Join ? $"Intru la {address}..." : "Se incarca harta...";
            GameFlow.StartGame(mode, address);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Adresa IPv4 din reteaua locala (pentru prietenii din aceeasi retea).</summary>
        private static string LocalAddress()
        {
            try
            {
                IPAddress address = Dns.GetHostAddresses(Dns.GetHostName())
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
                return address != null ? address.ToString() : "127.0.0.1";
            }
            catch (SocketException)
            {
                return "127.0.0.1";
            }
        }
    }
}
