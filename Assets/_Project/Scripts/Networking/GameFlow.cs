using ChokeHold.Gameplay;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChokeHold.Networking
{
    /// <summary>Cum a fost pornit meciul din meniul principal (linia de comanda are prioritate).</summary>
    public static class LaunchOptions
    {
        public enum LaunchMode
        {
            None,       // pornit direct pe harta (editor): joc singur
            Solo,       // joc singur, fara lobby
            Host,       // gazduiesti: lobby de incalzire, prietenii intra, tu pornesti meciul
            Join,       // intri la cineva
        }

        public static LaunchMode Mode { get; set; } = LaunchMode.None;
        public static string Address { get; set; } = "127.0.0.1";
        public static ushort Port { get; set; } = NetworkSession.DefaultPort;
    }

    /// <summary>Trecerea intre meniu si harta.</summary>
    public static class GameFlow
    {
        public const string MenuScene = "MainMenu";
        public const string MapScene = "BlacksiteK17_Map_Greybox";

        public static void StartGame(LaunchOptions.LaunchMode mode, string address = null)
        {
            LaunchOptions.Mode = mode;
            if (!string.IsNullOrEmpty(address))
            {
                LaunchOptions.Address = address.Trim();
            }
            PlayerInputGate.Reset();
            SceneManager.LoadScene(MapScene);
        }

        /// <summary>Iesi din meci (sau il inchizi, daca esti host) si revii in meniul principal.</summary>
        public static void ReturnToMenu()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null)
            {
                manager.Shutdown();
                Object.Destroy(manager.gameObject);         // NetworkManager trece peste schimbarea scenei; harta are altul
            }

            PlayerInputGate.Reset();
            RoundManager.IsFollower = false;
            RoundManager.UseWarmup = false;
            LaunchOptions.Mode = LaunchOptions.LaunchMode.None;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Application.CanStreamedLevelBeLoaded(MenuScene))
            {
                SceneManager.LoadScene(MenuScene);
            }
            else
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
