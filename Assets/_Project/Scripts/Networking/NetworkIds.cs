using System.Collections.Generic;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Numerotarea obiectelor puse in scena (usi, pereti, baricade, tinte) la fel pe toate calculatoarele:
    /// aceeasi scena da aceeasi ordine in ierarhie, deci acelasi indice pentru acelasi obiect.
    /// </summary>
    public static class NetworkIds
    {
        /// <summary>Componentele de tip T din scena (si inactive), ordonate dupa pozitia in ierarhie.</summary>
        public static List<T> Ordered<T>(System.Func<T, bool> include = null) where T : Component
        {
            List<(string key, T item)> found = new List<(string, T)>();
            foreach (T item in Object.FindObjectsByType<T>(FindObjectsInactive.Include))
            {
                if (!item.gameObject.scene.IsValid() || (include != null && !include(item)))
                {
                    continue;
                }
                found.Add((HierarchyKey(item.transform), item));
            }

            found.Sort((a, b) => string.CompareOrdinal(a.key, b.key));
            List<T> result = new List<T>(found.Count);
            foreach ((string _, T item) in found)
            {
                result.Add(item);
            }
            return result;
        }

        /// <summary>Indicii fratilor de la radacina in jos (unici si stabili pentru o scena data).</summary>
        public static string HierarchyKey(Transform t)
        {
            List<string> parts = new List<string>();
            for (Transform current = t; current != null; current = current.parent)
            {
                parts.Add(current.GetSiblingIndex().ToString("D5"));
            }
            parts.Add(t.gameObject.scene.buildIndex.ToString("D3"));
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
