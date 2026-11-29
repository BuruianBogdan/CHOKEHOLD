using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChokeHold.EditorTools
{
    /// <summary>
    /// Grenadele din Tripo (FBX-urile din Tools/Blender/k17_tripo_props.py, sursa in Tools/Tripo/Source/Weapons) ca
    /// prefab-uri in Resources/Grenades/&lt;Nume&gt;, de unde le ia GrenadeFx.CreateModel. Doar LOD0 (obiect mic, tinut in
    /// mana sau aruncat), fara collider (proiectilul isi pune unul), cu originea in centrul modelului, ca la modelele
    /// provizorii din primitive.
    /// </summary>
    public static class GrenadePrefabBuilder
    {
        private const string PropsFolder = "Assets/_Project/Art/Props";
        private const string OutputFolder = "Assets/_Project/Resources/Grenades";

        private static readonly string[] Names = { "Grenade_Frag", "Grenade_Smoke", "Grenade_Flash", "Molotov", "Grenade_Needle" };

        public static bool IsGrenade(string name) => Names.Contains(name);

        [MenuItem("CHOKEHOLD/Characters/Build Grenade Prefabs")]
        public static void BuildAll()
        {
            BlacksiteK17MapBuilder.EnsureFolder(OutputFolder);
            foreach (string name in Names)
            {
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsFolder}/{name}/{name}.fbx");
                if (model == null)
                {
                    continue;
                }

                GameObject root = new GameObject(name);
                GameObject body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                body.transform.SetParent(root.transform, false);

                Material material = CharacterImporter.CharacterMaterial($"{name}_Body");
                foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true).ToArray())
                {
                    if (!renderer.name.EndsWith("LOD0"))
                    {
                        Object.DestroyImmediate(renderer.gameObject);
                        continue;
                    }
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                }
                foreach (LODGroup group in body.GetComponentsInChildren<LODGroup>(true))
                {
                    Object.DestroyImmediate(group);
                }

                Bounds bounds = body.GetComponentsInChildren<Renderer>().First().bounds;
                body.transform.localPosition = -bounds.center;

                PrefabUtility.SaveAsPrefabAsset(root, $"{OutputFolder}/{name}.prefab");
                Object.DestroyImmediate(root);
                Debug.Log($"Grenade prefab: {name} size={bounds.size}");
            }

            AssetDatabase.SaveAssets();
        }
    }
}
