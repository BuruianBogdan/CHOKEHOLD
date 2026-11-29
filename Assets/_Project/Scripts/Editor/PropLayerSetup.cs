using ChokeHold.Gameplay;
using UnityEditor;
using UnityEngine;

namespace ChokeHold.EditorTools
{
    /// <summary>Creeaza straturile PropBlock (10) si PropShape (11) si regulile lor de coliziune in setarile proiectului.</summary>
    public static class PropLayerSetup
    {
        private const int BlockIndex = 10;
        private const int ShapeIndex = 11;

        [MenuItem("CHOKEHOLD/Map/Setup Prop Collision Layers")]
        public static void Run()
        {
            SerializedObject tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            Set(layers, BlockIndex, PropLayers.BlockName);
            Set(layers, ShapeIndex, PropLayers.ShapeName);
            tags.ApplyModifiedPropertiesWithoutUndo();

            // in editor IgnoreLayerCollision scrie in matricea din Project Settings > Physics
            PropLayers.ApplyCollisionRules();
            AssetDatabase.SaveAssets();
            Debug.Log($"Prop layers: block={PropLayers.Block} shape={PropLayers.Shape} " +
                      $"block-default={!Physics.GetIgnoreLayerCollision(PropLayers.Block, 0)} shape-default={!Physics.GetIgnoreLayerCollision(PropLayers.Shape, 0)} " +
                      $"shape-grenade={!Physics.GetIgnoreLayerCollision(PropLayers.Shape, 2)} block-grenade={!Physics.GetIgnoreLayerCollision(PropLayers.Block, 2)}");
        }

        private static void Set(SerializedProperty layers, int index, string name)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(index);
            if (!string.IsNullOrEmpty(slot.stringValue) && slot.stringValue != name)
            {
                Debug.LogWarning($"Stratul {index} e deja folosit: {slot.stringValue}");
                return;
            }
            slot.stringValue = name;
        }
    }
}
