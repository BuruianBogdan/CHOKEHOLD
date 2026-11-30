using System;
using ChokeHold.Gameplay;
using ChokeHold.Networking;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChokeHold.EditorTools
{
    /// <summary>
    /// Pregateste scena pentru retea:
    /// - jucatorul din scena devine prefab-ul de retea (Prefabs/Network/Player.prefab) si iese din scena: fiecare
    ///   calculator primeste jucatorul lui la conectare;
    /// - obiectul "Network" (NetworkManager, Unity Transport, NetworkSession si o camera de asteptare);
    /// - GameMode devine NetworkObject, cu NetworkRoundState.
    /// Se poate rula de mai multe ori. Generatorul hartii o apeleaza si el (EnsureScene).
    /// </summary>
    public static class NetworkSetup
    {
        public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Network/Player.prefab";
        public const string MatchStatePrefabPath = "Assets/_Project/Prefabs/Network/MatchState.prefab";
        private const string NetworkRootName = "Network";

        [MenuItem("CHOKEHOLD/Network/Setup Multiplayer")]
        public static void SetupMenu()
        {
            EnsureScene();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        [MenuItem("CHOKEHOLD/Network/Play As Host")]
        public static void PlayAsHost()
        {
            EditorPrefs.SetString(NetworkSession.EditorJoinKey, string.Empty);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("CHOKEHOLD/Network/Play As Client (127.0.0.1)")]
        public static void PlayAsClient()
        {
            EditorPrefs.SetString(NetworkSession.EditorJoinKey, "127.0.0.1");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("CHOKEHOLD/Network/Toggle Net Log")]
        public static void ToggleNetLog()
        {
            bool on = !EditorPrefs.GetBool(NetworkSession.EditorJoinKey + ".log", false);
            EditorPrefs.SetBool(NetworkSession.EditorJoinKey + ".log", on);
            Debug.Log($"Jurnalul de retea (Temp/net-host.txt / net-client.txt): {(on ? "pornit" : "oprit")}");
        }

        public static void EnsureScene()
        {
            GameObject prefab = EnsurePlayerPrefab();
            GameObject matchState = EnsureMatchStatePrefab();
            EnsureNetworkRoot(prefab, matchState);

            // Fara management de scene in retea, un NetworkObject pus in scena e sters pe client: GameMode ramane
            // obiect obisnuit, starea rundei sta pe prefab-ul MatchState
            RoundManager rounds = UnityEngine.Object.FindAnyObjectByType<RoundManager>();
            if (rounds != null)
            {
                RemoveComponent<NetworkRoundState>(rounds.gameObject);
                RemoveComponent<NetworkObject>(rounds.gameObject);
            }
            else
            {
                Debug.LogWarning("Retea: nu exista RoundManager (GameMode) in scena.");
            }
        }

        private static GameObject EnsureMatchStatePrefab()
        {
            bool loaded = AssetDatabase.LoadAssetAtPath<GameObject>(MatchStatePrefabPath) != null;
            GameObject go = loaded ? PrefabUtility.LoadPrefabContents(MatchStatePrefabPath) : new GameObject("MatchState");
            EnsureComponent<NetworkObject>(go);
            EnsureComponent<NetworkRoundState>(go);       // faza, timpul, scorul
            EnsureComponent<NetworkCombat>(go);           // damage-ul prin server
            EnsureComponent<NetworkJammer>(go);           // obiectivul
            EnsureComponent<NetworkWorld>(go);            // usi, baricade, intariri, grenade
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, MatchStatePrefabPath);
            if (loaded)
            {
                PrefabUtility.UnloadPrefabContents(go);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
            return saved;
        }

        private static void RemoveComponent<T>(GameObject go) where T : Component
        {
            T component = go.GetComponent<T>();
            if (component != null)
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
        }

        // ------------------------------------------------------------------
        // Jucatorul
        // ------------------------------------------------------------------

        /// <summary>Jucatorul din scena (daca mai e) devine prefab; altfel se completeaza prefab-ul existent.</summary>
        private static GameObject EnsurePlayerPrefab()
        {
            FpsController scenePlayer = UnityEngine.Object.FindAnyObjectByType<FpsController>(FindObjectsInactive.Include);
            if (scenePlayer != null)
            {
                AddNetworkComponents(scenePlayer.gameObject);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PlayerPrefabPath));
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(scenePlayer.gameObject, PlayerPrefabPath, out bool ok);
                if (!ok)
                {
                    Debug.LogError("Retea: nu am putut salva prefab-ul jucatorului.");
                    return null;
                }
                UnityEngine.Object.DestroyImmediate(scenePlayer.gameObject);
                Debug.Log($"Retea: jucatorul din scena e acum prefab-ul {PlayerPrefabPath}");
                return saved;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath) == null)
            {
                Debug.LogError("Retea: nu exista nici jucator in scena, nici prefab-ul jucatorului.");
                return null;
            }

            EditPlayer(player => AddNetworkComponents(player.gameObject));
            return AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        }

        private static void AddNetworkComponents(GameObject player)
        {
            EnsureComponent<NetworkObject>(player);

            NetworkTransform net = EnsureComponent<NetworkTransform>(player);
            net.AuthorityMode = NetworkTransform.AuthorityModes.Owner;    // proprietarul isi misca jucatorul (prototip)
            net.SyncPositionX = net.SyncPositionY = net.SyncPositionZ = true;
            net.SyncRotAngleX = false;
            net.SyncRotAngleY = true;
            net.SyncRotAngleZ = false;
            net.SyncScaleX = net.SyncScaleY = net.SyncScaleZ = false;
            net.InLocalSpace = false;
            net.Interpolate = true;
            EditorUtility.SetDirty(net);

            EnsureComponent<NetworkPlayer>(player);
        }

        /// <summary>
        /// Uneltele de editor care lucrau pe jucatorul din scena (arme, maini FP, model) lucreaza acum pe prefab:
        /// pe jucatorul din scena daca inca exista, altfel pe continutul prefab-ului, salvat la final.
        /// </summary>
        public static bool EditPlayer(Action<FpsController> edit)
        {
            FpsController scenePlayer = UnityEngine.Object.FindAnyObjectByType<FpsController>(FindObjectsInactive.Include);
            if (scenePlayer != null)
            {
                edit(scenePlayer);
                return true;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath) == null)
            {
                return false;
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                FpsController player = contents.GetComponent<FpsController>();
                if (player == null)
                {
                    return false;
                }
                edit(player);
                PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        // ------------------------------------------------------------------
        // NetworkManager
        // ------------------------------------------------------------------

        private static void EnsureNetworkRoot(GameObject playerPrefab, GameObject matchStatePrefab)
        {
            GameObject root = GameObject.Find(NetworkRootName);
            if (root == null)
            {
                root = new GameObject(NetworkRootName);
            }

            EnsureComponent<UnityTransport>(root);
            NetworkManager manager = EnsureComponent<NetworkManager>(root);
            if (manager.NetworkConfig == null)
            {
                manager.NetworkConfig = new NetworkConfig();
            }
            manager.NetworkConfig.NetworkTransport = root.GetComponent<UnityTransport>();
            manager.NetworkConfig.PlayerPrefab = playerPrefab;
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.ConnectionApproval = true;
            EditorUtility.SetDirty(manager);

            NetworkSession session = EnsureComponent<NetworkSession>(root);
            SerializedObject so = new SerializedObject(session);
            so.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            so.FindProperty("matchStatePrefab").objectReferenceValue = matchStatePrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Camera de asteptare: pana te conectezi (sau dupa ce host-ul pleaca) nu exista jucator, deci nici camera
            Transform waiting = root.transform.Find("WaitingCamera");
            if (waiting == null)
            {
                GameObject cam = new GameObject("WaitingCamera");
                cam.transform.SetParent(root.transform, false);
                cam.transform.SetPositionAndRotation(new Vector3(0f, 70f, -95f), Quaternion.Euler(38f, 0f, 0f));
                Camera camera = cam.AddComponent<Camera>();
                camera.farClipPlane = 400f;
                cam.AddComponent<AudioListener>();
                waiting = cam.transform;
            }
            // vederea de sus pana te conectezi si spectatorul dupa moarte
            SpectatorCamera spectator = EnsureComponent<SpectatorCamera>(root);
            so = new SerializedObject(spectator);
            so.FindProperty("cameraObject").objectReferenceValue = waiting.gameObject;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            T existing = go.GetComponent<T>();
            return existing != null ? existing : go.AddComponent<T>();
        }
    }
}
