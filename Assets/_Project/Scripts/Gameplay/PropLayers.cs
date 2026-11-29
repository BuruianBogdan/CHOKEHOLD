using UnityEngine;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Fiecare piesa de recuzita are doua coliziuni:
    ///  - PropBlock: cutia ei, doar pentru mers (jucatorii si corpurile cazute). Simpla, fara goluri in care sa te
    ///    blochezi; gloantele, grenadele si liniile de vedere o ignora.
    ///  - PropShape: forma reala a modelului (mesh collider), pentru gloante, grenade si linia de vedere a exploziilor.
    ///    Prin golurile piesei (intre rafturi, pe sub camion) se vede si se poate trage. Jucatorii n-o simt.
    /// </summary>
    public static class PropLayers
    {
        public const string BlockName = "PropBlock";
        public const string ShapeName = "PropShape";

        public static int Block => LayerMask.NameToLayer(BlockName);
        public static int Shape => LayerMask.NameToLayer(ShapeName);

        /// <summary>Bitul stratului PropBlock (0 daca stratul lipseste).</summary>
        public static int BlockMask => Block >= 0 ? 1 << Block : 0;
        public static int ShapeMask => Shape >= 0 ? 1 << Shape : 0;

        /// <summary>Regulile de coliziune intre straturi, aplicate la pornire (si in editor, in setarile proiectului).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyCollisionRules()
        {
            int block = Block, shape = Shape;
            if (block < 0 || shape < 0)
            {
                return;
            }

            for (int layer = 0; layer < 32; layer++)
            {
                // cutia: doar jucatorii si ragdoll-urile (Default); forma: tot ce zboara (grenade pe "Ignore Raycast")
                Physics.IgnoreLayerCollision(block, layer, layer != 0);
                Physics.IgnoreLayerCollision(shape, layer, layer == 0 || layer == block);
            }
        }
    }
}
