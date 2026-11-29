using System.Collections.Generic;
using System.Linq;
using ChokeHold.Gameplay;
using UnityEditor;
using UnityEngine;

namespace ChokeHold.EditorTools
{
    /// <summary>
    /// Recuzita din runda a doua de Tripo (vezi Tools/Tripo/Round2_Prompts.md):
    ///  - aspect nou pentru cutiile de gameplay (coliziunea ramane a cutiei): containere, bariere Hesco si de beton,
    ///    stive de lazi, camionul, usile, peretii care se sparg (scanduri);
    ///  - antene pe acoperisuri, langa unitatile de ventilatie;
    ///  - obiecte mici puse pe mese si pe lazi (terminalul din valiza, incarcatura de spart, scrambler-ul, broasca);
    ///  - piese de perete: comanda usilor si terminalul The House in Control Room.
    /// Girofarele (Alarm_Beacon) le pune Pressure State (BlacksiteK17MapBuilder.Pressure).
    /// </summary>
    public static partial class BlacksiteK17MapBuilder
    {
        // ------------------------------------------------------------------
        // Aspect nou pentru cutii
        // ------------------------------------------------------------------

        private static int SwapTripoVisualsRound2(GameObject root)
        {
            int count = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).ToList())
            {
                BoxCollider box = t.GetComponent<BoxCollider>();
                Transform kit = t.Find("Kit");
                if (box == null || kit == null || t.Find(TripoKitName) != null)
                {
                    continue;
                }

                Bounds b = box.bounds;
                string n = t.name;
                bool done = false;

                if (n.StartsWith("Container"))
                {
                    done = SwapTiled(t, kit, b, "Container_Shipping", 6f);
                }
                else if (n.StartsWith("HighCover_"))
                {
                    done = IsOutdoors(b)
                        ? SwapTiled(t, kit, b, "Barrier_Hesco", 1f, overlap: 0.25f)
                        : SwapTiled(t, kit, b, "Barrier_Concrete_High", 0.9f, overlap: 0.2f);
                }
                else if (n.StartsWith("LowCover_") && !IsOutdoors(b))
                {
                    done = SwapTiled(t, kit, b, "Barrier_Concrete", 2f, overlap: 0.3f);
                }
                else if (n.StartsWith("BigCrate_"))
                {
                    done = SwapSingle(t, kit, b, "Crate_Stack_Military");
                }
                else if (n.StartsWith("CrateStack_"))
                {
                    done = SwapStacked(t, b, "Crate_Stack_Military", 2);
                }
                else if (n.EndsWith("_Truck"))
                {
                    done = SwapSingle(t, kit, b, "Truck_Military");
                }
                else if (n == "Security_Lockers")
                {
                    done = SwapTiled(t, kit, b, "Locker_Row", 1.8f, faceOpenSide: true);
                }
                else if (n == "Panel" && t.parent != null && t.parent.name == "Leaf")
                {
                    done = SwapDoorLeaf(t, b);
                }

                if (done)
                {
                    kit.gameObject.SetActive(false);
                    count++;
                }
            }

            count += SwapSoftWalls(root);
            count += SwapDecor(root, "Roll_Door", "Door_Rollup");
            return count;
        }

        /// <summary>Doua (sau mai multe) piese una peste alta, pe toata inaltimea cutiei.</summary>
        private static bool SwapStacked(Transform box, Bounds b, string prefabName, int levels)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/{prefabName}.prefab");
            if (prefab == null)
            {
                return false;
            }

            Transform holder = NewTripoKit(box);
            bool alongX = b.size.x >= b.size.z;
            Vector3 native = prefab.GetComponent<BoxCollider>().size;
            float level = b.size.y / levels;
            for (int i = 0; i < levels; i++)
            {
                // fiecare nivel rotit altfel, ca stiva sa nu para copiata
                float yaw = (alongX ? 0f : 90f) + (i % 2 == 0 ? 0f : 180f);
                GameObject piece = PlaceVisual(prefab, holder, new Vector3(b.center.x, b.min.y + level * i, b.center.z), yaw);
                float length = alongX ? b.size.x : b.size.z;
                float depth = alongX ? b.size.z : b.size.x;
                piece.transform.localScale = new Vector3(length / native.x, level / native.y, depth / native.z);
            }
            return true;
        }

        /// <summary>Usa (canatul care se deschide): usa grea de securitate, intinsa pe canat.</summary>
        private static bool SwapDoorLeaf(Transform panel, Bounds b)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/Door_Security.prefab");
            if (prefab == null)
            {
                return false;
            }

            Transform holder = NewTripoKit(panel);
            bool alongX = b.size.x >= b.size.z;
            Vector3 native = prefab.GetComponent<BoxCollider>().size;
            GameObject piece = PlaceVisual(prefab, holder, new Vector3(b.center.x, b.min.y, b.center.z), alongX ? 0f : 90f);
            float length = alongX ? b.size.x : b.size.z;
            float depth = alongX ? b.size.z : b.size.x;
            piece.transform.localScale = new Vector3(length / native.x, b.size.y / native.y, Mathf.Max(depth, 0.08f) / native.z);
            // gloantele lovesc canatul usii (coliziunea lui), nu modelul
            foreach (MeshCollider shape in piece.GetComponentsInChildren<MeshCollider>(true)) Object.DestroyImmediate(shape);
            // usa se misca: fara static batching (altfel modelul ar ramane pe loc cand canatul se roteste)
            foreach (Transform c in piece.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(c.gameObject, 0);
            }
            return true;
        }

        /// <summary>
        /// Peretii care se sparg (segmente de 2 m, cuburi cu Destructible): peretele de scanduri pe fiecare segment.
        /// Cubul ramane (coliziunea si viata lui), doar nu se mai deseneaza; Destructible ascunde si modelul cand se sparge.
        /// </summary>
        private static int SwapSoftWalls(GameObject root)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/Wood_Wall_Breakable.prefab");
            if (prefab == null)
            {
                return 0;
            }

            Vector3 native = prefab.GetComponent<BoxCollider>().size;
            int count = 0;
            foreach (Destructible wall in root.GetComponentsInChildren<Destructible>(true))
            {
                if (!wall.name.Contains("Soft") || wall.transform.Find(TripoKitName) != null)
                {
                    continue;
                }

                MeshRenderer cube = wall.GetComponent<MeshRenderer>();
                BoxCollider box = wall.GetComponent<BoxCollider>();
                if (cube == null || box == null)
                {
                    continue;
                }

                Bounds b = box.bounds;
                bool alongX = b.size.x >= b.size.z;
                Transform holder = NewTripoKit(wall.transform);
                GameObject piece = PlaceVisual(prefab, holder, new Vector3(b.center.x, b.min.y, b.center.z), alongX ? 0f : 90f);
                float length = alongX ? b.size.x : b.size.z;
                float depth = alongX ? b.size.z : b.size.x;
                piece.transform.localScale = new Vector3(length / native.x, b.size.y / native.y, depth / native.z);
                // gloantele trebuie sa loveasca cubul (are viata peretelui), nu modelul
                foreach (MeshCollider shape in piece.GetComponentsInChildren<MeshCollider>(true)) Object.DestroyImmediate(shape);
                // se sparge si se reface: fara static batching
                foreach (Transform c in piece.GetComponentsInChildren<Transform>(true))
                {
                    GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.OccludeeStatic);
                }
                cube.enabled = false;
                count++;
            }
            return count;
        }

        /// <summary>Decor fara componente (ex. usa rulanta de pe magazie): modelul Tripo pe conturul lui.</summary>
        private static int SwapDecor(GameObject root, string namePart, string prefabName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/{prefabName}.prefab");
            if (prefab == null)
            {
                return 0;
            }

            Vector3 native = prefab.GetComponent<BoxCollider>().size;
            int count = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true).ToList())
            {
                if (!r.name.Contains(namePart) || PathContains(r.transform, TripoPropsGroup) || PathContains(r.transform, TripoKitName) ||
                    r.transform.Find(TripoKitName) != null)
                {
                    continue;
                }

                Bounds b = r.bounds;
                bool alongX = b.size.x >= b.size.z;
                Transform holder = NewTripoKit(r.transform);
                // fata usii spre exterior: dinspre partea fara perete
                Vector3 side = alongX ? Vector3.forward : Vector3.right;
                Vector3 front = OpenDistance(b.center, side, alongX ? b.size.z : b.size.x) >= OpenDistance(b.center, -side, alongX ? b.size.z : b.size.x) ? side : -side;
                GameObject piece = PlaceVisual(prefab, holder, new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.LookRotation(front).eulerAngles.y);
                float length = alongX ? b.size.x : b.size.z;
                piece.transform.localScale = new Vector3(length / native.x, b.size.y / native.y, 1f);
                r.enabled = false;
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------------
        // Coliziunea dupa forma (PropLayers)
        // ------------------------------------------------------------------

        /// <summary>
        /// Cutiile de gameplay cu model (copilul "Kit" sau modelul Tripo din "TripoKit"): cutia ramane doar pentru mers
        /// (PropBlock), iar gloantele si grenadele lovesc forma modelului (PropShape). Peretii care se sparg, usile si
        /// baricadele raman cu cutia lor pentru tot (viata, deschidere). Se poate rula de mai multe ori.
        /// </summary>
        private static int ApplyShapeCollision(GameObject root)
        {
            int count = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).ToList())
            {
                BoxCollider box = t.GetComponent<BoxCollider>();
                Transform kit = t.Find("Kit");
                Transform tripo = t.Find(TripoKitName);
                if (box == null || box.isTrigger || (kit == null && tripo == null) ||
                    t.GetComponentInParent<Destructible>() != null || t.GetComponentInParent<SimpleDoor>() != null ||
                    t.GetComponentInParent<BarricadePoint>() != null)
                {
                    continue;
                }

                if (tripo != null)
                {
                    // modelul Tripo are deja forma (mesh collider pe LOD1); daca nu, o luam din desenul lui
                    if (tripo.GetComponentsInChildren<MeshCollider>(true).Length == 0)
                    {
                        AddShapes(tripo);
                    }
                }
                else
                {
                    AddShapes(kit);
                }

                t.gameObject.layer = PropLayers.Block;
                count++;
            }
            return count;
        }

        /// <summary>Mesh collider pe fiecare piesa desenata din grup (forma pentru gloante), o singura data.</summary>
        private static void AddShapes(Transform visuals)
        {
            foreach (MeshFilter filter in visuals.GetComponentsInChildren<MeshFilter>(true))
            {
                Renderer r = filter.GetComponent<Renderer>();
                if (filter.sharedMesh == null || r == null || filter.GetComponent<MeshCollider>() != null)
                {
                    continue;
                }
                // din modelele cu LOD-uri, doar LOD1 (destul de exact, de cateva ori mai ieftin)
                if (filter.name.Contains("_LOD") && !filter.name.EndsWith("_LOD1"))
                {
                    continue;
                }

                MeshCollider shape = filter.gameObject.AddComponent<MeshCollider>();
                shape.sharedMesh = filter.sharedMesh;
                filter.gameObject.layer = PropLayers.Shape;
            }
        }

        // ------------------------------------------------------------------
        // Piese puse dupa recuzita de pe pereti
        // ------------------------------------------------------------------

        private static int PlaceRound2Extras(Transform group, List<string> report)
        {
            int placed = 0;
            placed += PlaceRooftopAntennas(group, report);

            // obiecte mici pe mese si lazi (de mana, nu pe jos)
            placed += PlaceOnTop(group, "T1 Spawn", "Crate_Military", "House_Terminal_Field", report);
            placed += PlaceOnTop(group, "T1 Spawn", "Crate_Military", "Breach_Charge", report);
            placed += PlaceOnTop(group, "Security Room", "Desk_Office", "Signal_Scrambler", report);
            placed += PlaceOnTop(group, "Lab Annex", "Workbench_Lab", "Reinforced_Lock", report);

            // Control Room: comanda usilor langa usa, terminalul The House pe perete
            placed += PlaceDoorPanels(group, "Control Room", report);
            placed += PlaceOnWall(group, "Control Room", "House_Terminal_Wall", 1.05f, report);

            placed += PlaceAlarmBeacons(group, report);
            return placed;
        }

        /// <summary>
        /// Girofarele de alarma pentru Pressure State: doua pe peretii fiecarui site (A si B), sus, pe parti opuse,
        /// ca alarma sa se vada din toata camera. AlarmBeacon le aprinde (PressureState decide cand).
        /// </summary>
        private static int PlaceAlarmBeacons(Transform group, List<string> report)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/Alarm_Beacon.prefab");
            if (prefab == null)
            {
                return 0;
            }

            Transform holder = new GameObject("Pressure Beacons").transform;
            holder.SetParent(group, false);
            int placed = 0;
            foreach (JammerSite site in Object.FindObjectsByType<JammerSite>(FindObjectsSortMode.None).OrderBy(s => s.SiteId))
            {
                Vector3 c = site.transform.position;
                Vector3 origin = new Vector3(c.x, c.y + 2.9f, c.z);
                List<Vector3> used = new List<Vector3>();
                for (int a = 0; a < 16 && used.Count < 2; a++)
                {
                    // directiile in ordinea: 0, 180, 90, 270, apoi diagonale (pereti opusi intai)
                    float yaw = new[] { 0f, 180f, 90f, 270f, 45f, 225f, 135f, 315f, 22f, 202f, 112f, 292f, 67f, 247f, 157f, 337f }[a];
                    Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    if (used.Any(u => Vector3.Dot(u, dir) > 0.5f) ||
                        !Physics.Raycast(origin, dir, out RaycastHit hit, 22f, ~0, QueryTriggerInteraction.Ignore) || !IsStructuralWall(hit.collider))
                    {
                        continue;
                    }

                    Vector3 n = new Vector3(hit.normal.x, 0f, hit.normal.z);
                    n = Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector3(Mathf.Sign(n.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(n.z));
                    if (TryMountOnWall(prefab, hit.point + n * 0.6f, -n, holder, out GameObject beacon))
                    {
                        beacon.AddComponent<AlarmBeacon>();
                        beacon.name = $"Alarm_Beacon_{site.SiteId}{used.Count + 1}";
                        used.Add(dir);
                        placed++;
                    }
                }
                if (used.Count < 2)
                {
                    report.Add($"site {site.SiteId}: doar {used.Count} girofare");
                }
            }
            return placed;
        }

        /// <summary>O antena langa fiecare unitate de ventilatie de pe acoperis, pe acoperis plat si liber.</summary>
        private static int PlaceRooftopAntennas(Transform group, List<string> report)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/Antenna_Rooftop.prefab");
            if (prefab == null)
            {
                return 0;
            }

            Transform holder = new GameObject("Rooftops").transform;
            holder.SetParent(group, false);
            Vector3 size = prefab.GetComponent<BoxCollider>().size;
            int placed = 0;
            foreach (Transform hvac in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("Roof_HVAC_")).OrderBy(t => t.name))
            {
                Bounds b = hvac.GetComponent<BoxCollider>().bounds;
                bool done = false;
                foreach (Vector3 dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    float reach = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0f, Mathf.Abs(dir.z))) + size.x / 2f + 1.2f;
                    Vector3 at = new Vector3(b.center.x, b.min.y, b.center.z) + dir * reach;
                    if (!FlatAndFree(at, size, b.min.y))
                    {
                        continue;
                    }

                    GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    instance.transform.SetParent(holder, false);
                    instance.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-dir));
                    FinishProp(instance);
                    Physics.SyncTransforms();
                    placed++;
                    done = true;
                    break;
                }
                if (!done)
                {
                    report.Add($"antena fara loc langa {hvac.name}");
                }
            }
            return placed;
        }

        private static bool FlatAndFree(Vector3 at, Vector3 size, float floorY)
        {
            foreach (Vector3 o in new[] { Vector3.zero, new Vector3(size.x / 2f, 0f, size.z / 2f), new Vector3(-size.x / 2f, 0f, size.z / 2f), new Vector3(size.x / 2f, 0f, -size.z / 2f), new Vector3(-size.x / 2f, 0f, -size.z / 2f) })
            {
                Vector3 p = at + o + Vector3.up * 0.5f;
                if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 1f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - floorY) > 0.1f)
                {
                    return false;
                }
            }
            Vector3 center = at + Vector3.up * (size.y / 2f + 0.05f);
            return !Physics.CheckBox(center, new Vector3(size.x / 2f + 0.3f, size.y / 2f - 0.03f, size.z / 2f + 0.3f), Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        }

        /// <summary>Un obiect mic pe capacul unei piese deja puse in zona (lada, birou, masa de lucru).</summary>
        private static int PlaceOnTop(Transform group, string zoneName, string hostName, string itemName, List<string> report)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/{itemName}.prefab");
            Transform zone = group.Find(zoneName.Replace("/", "-"));
            if (prefab == null || zone == null)
            {
                return 0;
            }

            Vector3 size = prefab.GetComponent<BoxCollider>().size;
            // o singura piesa mica pe fiecare gazda (copiii gazdei sunt doar LOD-urile ei)
            foreach (Transform host in zone.Cast<Transform>().Where(t => t.name.StartsWith(hostName) && t.Cast<Transform>().All(c => c.name.StartsWith(hostName))))
            {
                Bounds top = host.GetComponent<BoxCollider>().bounds;
                if (top.size.x < size.x + 0.1f || top.size.z < size.z + 0.1f)
                {
                    continue;
                }

                // pe capac, putin spre fata piesei; locul liber si fara alt obiect deja pus acolo
                foreach (float shift in new[] { 0.2f, -0.2f, 0f })
                {
                    Vector3 at = host.position + host.right * shift * (top.size.x - size.x) + Vector3.up * (top.max.y - host.position.y + 0.3f);
                    if (!Physics.Raycast(at, Vector3.down, out RaycastHit hit, 0.6f, ~0, QueryTriggerInteraction.Ignore) || hit.collider.transform != host)
                    {
                        continue;
                    }

                    Vector3 center = hit.point + Vector3.up * (size.y / 2f + 0.02f);
                    if (Physics.CheckBox(center, size / 2f * 0.95f, host.rotation, ~0, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    instance.transform.SetParent(host, true);
                    instance.transform.SetPositionAndRotation(hit.point + Vector3.up * 0.005f, host.rotation * Quaternion.Euler(0f, 180f, 0f));
                    // obiect mic pe alt obiect: fara collider propriu (al gazdei e destul) si in afara verificarii de goluri
                    Object.DestroyImmediate(instance.GetComponent<BoxCollider>());
                    FinishProp(instance);
                    Physics.SyncTransforms();
                    return 1;
                }
            }

            report.Add($"{zoneName}: {itemName} fara loc pe {hostName}");
            return 0;
        }

        /// <summary>Comanda usilor pe perete, langa fiecare usa a zonei, la inaltimea mainii.</summary>
        private static int PlaceDoorPanels(Transform group, string zoneName, List<string> report)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/Door_Control_Panel.prefab");
            MapZone zone = Object.FindObjectsByType<MapZone>(FindObjectsSortMode.None).FirstOrDefault(z => z.DisplayName == zoneName);
            if (prefab == null || zone == null)
            {
                return 0;
            }

            Bounds area = new Bounds(zone.transform.position + Vector3.up * 1.5f, new Vector3(zone.Size.x + 2f, 4f, zone.Size.z + 2f));
            Transform holder = group.Find(zoneName.Replace("/", "-"));
            int placed = 0;
            foreach (SimpleDoor door in Object.FindObjectsByType<SimpleDoor>(FindObjectsSortMode.None))
            {
                if (!area.Contains(door.transform.position + Vector3.up))
                {
                    continue;
                }

                Bounds d = door.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
                bool alongX = d.size.x >= d.size.z;
                Vector3 across = alongX ? Vector3.right : Vector3.forward;
                Vector3 normal = alongX ? Vector3.forward : Vector3.right;
                // din interiorul camerei (spre centrul zonei)
                if (Vector3.Dot(zone.transform.position - d.center, normal) < 0f)
                {
                    normal = -normal;
                }

                bool done = false;
                foreach (float s in new[] { 1f, -1f })
                {
                    Vector3 probe = d.center + across * s * ((alongX ? d.size.x : d.size.z) / 2f + 0.45f) + normal * 0.6f;
                    probe.y = door.transform.position.y + 1.35f;
                    if (TryMountOnWall(prefab, probe, -normal, holder, out _))
                    {
                        placed++;
                        done = true;
                        break;
                    }
                }
                if (!done)
                {
                    report.Add($"{zoneName}: comanda usii fara perete langa {door.name}");
                }
            }

            // golurile de usa fara usa (doar rama): panoul pe perete, la 0,6-1,4 m de rama
            if (placed == 0)
            {
                List<Bounds> jambs = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r.name.StartsWith("Jamb") && area.Contains(r.bounds.center))
                    .Select(r => r.bounds).ToList();
                foreach (PropWallSpot spot in FindWallSpots(zone))
                {
                    if (placed >= 2)
                    {
                        break;
                    }

                    float near = jambs.Count == 0 ? 99f : jambs.Min(j => Vector2.Distance(new Vector2(j.center.x, j.center.z), new Vector2(spot.Point.x, spot.Point.z)));
                    if (near < 0.6f || near > 1.4f)
                    {
                        continue;
                    }

                    Vector3 probe = spot.Point + spot.Normal * 0.6f + Vector3.up * 1.35f;
                    if (TryMountOnWall(prefab, probe, -spot.Normal, holder, out _))
                    {
                        placed++;
                    }
                }
                if (placed == 0)
                {
                    report.Add($"{zoneName}: comanda usilor fara loc langa o usa");
                }
            }
            return placed;
        }

        /// <summary>O piesa de perete pe primul perete liber al zonei, la inaltimea data (de la podea pana la centrul ei).</summary>
        private static int PlaceOnWall(Transform group, string zoneName, string prefabName, float centerHeight, List<string> report)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropPrefabBuilder.PrefabFolder}/{prefabName}.prefab");
            MapZone zone = Object.FindObjectsByType<MapZone>(FindObjectsSortMode.None).FirstOrDefault(z => z.DisplayName == zoneName);
            if (prefab == null || zone == null)
            {
                return 0;
            }

            Transform holder = group.Find(zoneName.Replace("/", "-"));
            foreach (PropWallSpot spot in FindWallSpots(zone))
            {
                Vector3 probe = spot.Point + spot.Normal * 0.6f + Vector3.up * centerHeight;
                if (TryMountOnWall(prefab, probe, -spot.Normal, holder, out _))
                {
                    return 1;
                }
            }
            report.Add($"{zoneName}: {prefabName} fara perete liber");
            return 0;
        }

        /// <summary>
        /// Piesa cu spatele pe perete: din punctul dat se cauta peretele pe directia data; piesa intreaga trebuie sa
        /// aiba perete in spate (cele 4 colturi), loc liber in fata si sa nu fie langa o usa care se deschide peste ea.
        /// </summary>
        private static bool TryMountOnWall(GameObject prefab, Vector3 probe, Vector3 toWall, Transform parent, out GameObject instance)
        {
            instance = null;
            if (parent == null || !Physics.Raycast(probe, toWall, out RaycastHit wall, 1.5f, ~0, QueryTriggerInteraction.Ignore) || !IsStructuralWall(wall.collider))
            {
                return false;
            }

            Vector3 n = -toWall;
            Vector3 right = Vector3.Cross(Vector3.up, n);
            Vector3 size = prefab.GetComponent<BoxCollider>().size;
            Vector3 bottomCenter = wall.point + n * (size.z / 2f + 0.01f) - Vector3.up * (size.y / 2f);

            foreach (Vector3 corner in new[] { right * size.x / 2f + Vector3.up * size.y * 0.9f, -right * size.x / 2f + Vector3.up * size.y * 0.9f, right * size.x / 2f + Vector3.up * size.y * 0.1f, -right * size.x / 2f + Vector3.up * size.y * 0.1f })
            {
                Vector3 o = bottomCenter + corner + n * 0.2f;
                if (!Physics.Raycast(o, toWall, out RaycastHit back, size.z / 2f + 0.4f, ~0, QueryTriggerInteraction.Ignore) || !IsStructuralWall(back.collider))
                {
                    return false;
                }
            }

            Vector3 center = bottomCenter + Vector3.up * size.y / 2f;
            if (Physics.CheckBox(center + n * 0.02f, size / 2f * 0.95f, Quaternion.LookRotation(n), ~0, QueryTriggerInteraction.Ignore) ||
                Physics.Raycast(center + n * (size.z / 2f + 0.02f), n, 0.8f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetParent(parent, false);
            instance.transform.SetPositionAndRotation(bottomCenter, Quaternion.LookRotation(n));
            // pe perete, deasupra capului sau la nivelul mainii: fara collider (nu blocheaza si nu face goluri)
            Object.DestroyImmediate(instance.GetComponent<BoxCollider>());
            FinishProp(instance);
            Physics.SyncTransforms();
            return true;
        }
    }
}
