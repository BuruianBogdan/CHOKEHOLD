using System.Collections.Generic;
using ChokeHold.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Damage-ul in retea (Health.Router). Clientul care loveste ceva trimite cererea la server; serverul o
    /// verifica, aplica damage-ul pe copia lui si trimite tuturor clientilor viata noua. Asa moartea unui
    /// jucator, a unei tinte sau spargerea unui perete se intampla la fel pe toate calculatoarele, iar
    /// eliminarea unei echipe (pe server) termina runda pentru toti.
    ///
    /// Tintele: jucatorii (NetworkObject) si obiectele cu Health puse in scena (tinte de antrenament, pereti care
    /// se sparg), numerotate la fel pe fiecare calculator (aceeasi scena, aceeasi ordine in ierarhie).
    ///
    /// Lovitura o calculeaza cel care trage (ce vede el pe ecran), serverul face doar verificari de bun-simt:
    /// prototip, nu anti-cheat. Sta pe prefab-ul MatchState, langa NetworkRoundState.
    /// </summary>
    public class NetworkCombat : NetworkBehaviour, Health.IDamageRouter
    {
        private const byte KindPlayer = 0, KindScene = 1;
        private const float MaxDamage = 500f;           // AW-K17 in cap
        private const float MaxReach = 250f;            // cat de departe poate fi tinta fata de cel care loveste

        private readonly List<Health> sceneTargets = new List<Health>();
        private readonly Dictionary<Health, int> sceneIndex = new Dictionary<Health, int>();

        public override void OnNetworkSpawn()
        {
            IndexSceneTargets();
            Health.Router = this;
        }

        public override void OnNetworkDespawn()
        {
            if (ReferenceEquals(Health.Router, this))
            {
                Health.Router = null;
            }
        }

        public override void OnDestroy()
        {
            if (ReferenceEquals(Health.Router, this))
            {
                Health.Router = null;
            }
            base.OnDestroy();
        }

        // ------------------------------------------------------------------
        // Health.IDamageRouter
        // ------------------------------------------------------------------

        public bool Route(Health target, float damage)
        {
            if (!IsSpawned || !TryGetKey(target, out byte kind, out ulong id))
            {
                return false;           // obiect necunoscut retelei (ex. baricada pusa local): damage local
            }

            if (IsServer)
            {
                ApplyAndBroadcast(target, kind, id, damage);
            }
            else
            {
                DamageRequestRpc(kind, id, damage);
            }
            return true;
        }

        [Rpc(SendTo.Server)]
        private void DamageRequestRpc(byte kind, ulong id, float damage, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            Health target = Resolve(kind, id);
            if (target == null || target.IsDead || target.Invulnerable)
            {
                return;
            }

            if (!Plausible(sender, target, damage, out string reason))
            {
                Debug.LogWarning($"[Retea] Damage respins de la clientul {sender} pe {target.name}: {reason}");
                return;
            }

            ApplyAndBroadcast(target, kind, id, damage);
        }

        /// <summary>Verificari de baza: cel care loveste e in joc si viu, runda nu s-a terminat, valori normale.</summary>
        private bool Plausible(ulong sender, Health target, float damage, out string reason)
        {
            reason = null;
            if (damage <= 0f || damage > MaxDamage || float.IsNaN(damage))
            {
                reason = $"damage {damage}";
                return false;
            }

            RoundManager rounds = RoundManager.Instance;
            if (rounds != null && rounds.Phase == RoundPhase.MatchEnd)
            {
                reason = "meciul s-a terminat";
                return false;
            }

            NetworkObject shooter = NetworkManager.SpawnManager.GetPlayerNetworkObject(sender);
            if (shooter == null)
            {
                reason = "fara jucator";
                return false;
            }

            Health shooterHealth = shooter.GetComponent<Health>();
            bool selfDamage = shooterHealth == target;
            if (shooterHealth != null && shooterHealth.IsDead && !selfDamage)
            {
                reason = "jucatorul e mort";
                return false;
            }

            if (!selfDamage && Vector3.Distance(shooter.transform.position, target.transform.position) > MaxReach)
            {
                reason = "prea departe";
                return false;
            }

            return true;
        }

        private void ApplyAndBroadcast(Health target, byte kind, ulong id, float damage)
        {
            target.ApplyDamage(damage);
            HealthRpc(kind, id, target.CurrentHealth, damage);
        }

        [Rpc(SendTo.NotServer)]
        private void HealthRpc(byte kind, ulong id, float health, float damage)
        {
            Health target = Resolve(kind, id);
            if (target != null)
            {
                target.SetFromServer(health, damage);
            }
        }

        // ------------------------------------------------------------------
        // Cheile tintelor
        // ------------------------------------------------------------------

        private bool TryGetKey(Health target, out byte kind, out ulong id)
        {
            NetworkObject net = target.GetComponentInParent<NetworkObject>();
            if (net != null && net.IsSpawned)
            {
                kind = KindPlayer;
                id = net.NetworkObjectId;
                return true;
            }

            if (sceneIndex.TryGetValue(target, out int index))
            {
                kind = KindScene;
                id = (ulong)index;
                return true;
            }

            kind = 0;
            id = 0;
            return false;
        }

        private Health Resolve(byte kind, ulong id)
        {
            if (kind == KindPlayer)
            {
                return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out NetworkObject net)
                    ? net.GetComponentInChildren<Health>()
                    : null;
            }

            return id < (ulong)sceneTargets.Count ? sceneTargets[(int)id] : null;
        }

        /// <summary>
        /// Obiectele cu Health din scena (fara NetworkObject), ordonate dupa pozitia in ierarhie (indicii fratilor
        /// de la radacina in jos): aceeasi scena da aceeasi ordine pe toate calculatoarele.
        /// </summary>
        private void IndexSceneTargets()
        {
            sceneTargets.Clear();
            sceneIndex.Clear();
            List<(string path, Health health)> found = new List<(string, Health)>();
            foreach (Health health in FindObjectsByType<Health>(FindObjectsInactive.Include))
            {
                if (!health.gameObject.scene.IsValid() || health.GetComponentInParent<NetworkObject>(true) != null)
                {
                    continue;
                }
                found.Add((HierarchyKey(health.transform), health));
            }

            found.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            foreach ((string _, Health health) in found)
            {
                sceneIndex[health] = sceneTargets.Count;
                sceneTargets.Add(health);
            }
        }

        private static string HierarchyKey(Transform t)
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
