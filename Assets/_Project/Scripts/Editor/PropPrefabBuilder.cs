using System.IO;
using System.Linq;
using ChokeHold.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChokeHold.EditorTools
{
    /// <summary>
    /// Prefab-uri pentru recuzita din Tripo (FBX-urile din Tools/Blender/k17_tripo_props.py):
    /// LODGroup din LOD0/1/2, materialul "&lt;Nume&gt;_Body" facut din texturi, BoxCollider pe forma piesei.
    /// Prefab: Assets/_Project/Prefabs/Props/&lt;Nume&gt;.prefab.
    /// </summary>
    public static class PropPrefabBuilder
    {
        private const string PropsFolder = "Assets/_Project/Art/Props";
        public const string PrefabFolder = "Assets/_Project/Prefabs/Props";

        [MenuItem("CHOKEHOLD/Map/Build Prop Prefabs")]
        public static void BuildAll()
        {
            BlacksiteK17MapBuilder.EnsureFolder(PrefabFolder);

            // texturile se reimporta cu regulile din CharacterImporter (normal map, harta metalica liniara)
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PropsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Textures/"))
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }

            int built = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { PropsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                string name = Path.GetFileNameWithoutExtension(path);
                if (GrenadePrefabBuilder.IsGrenade(name))
                {
                    continue;   // grenadele au prefab-uri proprii, in Resources/Grenades
                }
                Build(path, name);
                built++;
            }

            GrenadePrefabBuilder.BuildAll();

            AssetDatabase.SaveAssets();
            Debug.Log($"Prop prefabs: {built}");
        }

        private static void Build(string modelPath, string name)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = name;
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;

            Material material = CharacterImporter.CharacterMaterial($"{name}_Body");
            Renderer[][] levels = new Renderer[3][];
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                for (int level = 0; level < 3; level++)
                {
                    if (renderer.name.EndsWith($"LOD{level}"))
                    {
                        levels[level] = new[] { renderer };
                        // umbrele doar de la LOD0 si LOD1 (LOD2 e departe)
                        if (level == 2) renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
            }

            LODGroup group = instance.GetComponent<LODGroup>();
            if (group == null) group = instance.AddComponent<LODGroup>();
            // Pragurile = inaltimea piesei pe ecran. LOD1 sub 15%, LOD2 sub 4%: o bariera de 1 m trece pe LOD2
            // abia pe la 20 m, unde abaterea lui (max 2% din diagonala) nu se mai vede. La praguri mai mari
            // piesele aratau "deformate" de la cativa metri.
            group.SetLODs(new[]
            {
                new LOD(0.15f, levels[0] ?? new Renderer[0]),
                new LOD(0.04f, levels[1] ?? new Renderer[0]),
                new LOD(0.006f, levels[2] ?? new Renderer[0]),
            });
            group.RecalculateBounds();

            // Mers: cutia LOD0 (PropBlock), simpla, fara goluri in care sa te blochezi
            Bounds bounds = levels[0] != null ? levels[0][0].bounds : new Bounds(Vector3.up * 0.5f, Vector3.one);
            BoxCollider box = instance.GetComponent<BoxCollider>();
            if (box == null) box = instance.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            ApplyShapeLayers(instance, levels[1] != null ? levels[1][0] : levels[0]?[0]);

            string prefabPath = $"{PrefabFolder}/{name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Debug.Log($"Prop prefab: {prefabPath} size={bounds.size}");
            Object.DestroyImmediate(instance);
        }

        /// <summary>
        /// Cutia piesei pe PropBlock (doar mers) si forma ei reala, din mesh-ul dat (LOD1), pe PropShape (gloante,
        /// grenade, linia de vedere). Restul copiilor, doar desen, pe Ground.
        /// </summary>
        public static void ApplyShapeLayers(GameObject root, Renderer shapeSource)
        {
            int ground = LayerMask.NameToLayer("Ground");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = ground;
                foreach (MeshCollider old in t.GetComponents<MeshCollider>())
                {
                    Object.DestroyImmediate(old);
                }
            }
            root.layer = PropLayers.Block;

            MeshFilter filter = shapeSource != null ? shapeSource.GetComponent<MeshFilter>() : null;
            if (filter != null && filter.sharedMesh != null)
            {
                MeshCollider shape = filter.gameObject.AddComponent<MeshCollider>();
                shape.sharedMesh = filter.sharedMesh;
                filter.gameObject.layer = PropLayers.Shape;
            }
        }
    }
}
