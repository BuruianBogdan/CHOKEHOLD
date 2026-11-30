using System.Collections.Generic;
using ChokeHold.Gameplay;
using ChokeHold.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChokeHold.EditorTools
{
    /// <summary>
    /// Scena meniului principal si lista de scene din build: MainMenu (prima, pornirea jocului), apoi harta.
    /// Pe harta, GameMode primeste statisticile (MatchStats) si ecranele meciului (MatchScreens).
    /// </summary>
    public static class MainMenuSetup
    {
        public const string MenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string MapScenePath = "Assets/BlacksiteK17_Map_Greybox.unity";

        [MenuItem("CHOKEHOLD/Menu/Setup Main Menu And Build Scenes")]
        public static void Setup()
        {
            EnsureMatchComponents();
            Scene map = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(map);
            EditorSceneManager.SaveOpenScenes();

            CreateMenuScene();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MenuScenePath, true),
                new EditorBuildSettingsScene(MapScenePath, true),
            };

            EditorSceneManager.OpenScene(MapScenePath);
            Debug.Log("Meniu: scena MainMenu creata; build = MainMenu, BlacksiteK17_Map_Greybox");
        }

        /// <summary>Statisticile si ecranele meciului pe GameMode (si generatorul hartii le pune).</summary>
        public static void EnsureMatchComponents()
        {
            RoundManager rounds = Object.FindAnyObjectByType<RoundManager>();
            if (rounds == null)
            {
                Debug.LogWarning("Meniu: nu exista RoundManager (GameMode) in scena.");
                return;
            }
            if (rounds.GetComponent<MatchStats>() == null) rounds.gameObject.AddComponent<MatchStats>();
            if (rounds.GetComponent<MatchScreens>() == null) rounds.gameObject.AddComponent<MatchScreens>();
        }

        private static void CreateMenuScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject cameraObject = new GameObject("Main Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.04f, 0.05f);
            cameraObject.AddComponent<AudioListener>();
            cameraObject.tag = "MainCamera";

            GameObject menu = new GameObject("MainMenu");
            menu.AddComponent<MainMenu>();

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MenuScenePath));
            EditorSceneManager.SaveScene(scene, MenuScenePath);
        }
    }
}
