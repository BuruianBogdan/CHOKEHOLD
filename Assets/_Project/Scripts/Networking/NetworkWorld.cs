using System.Collections.Generic;
using ChokeHold.Gameplay;
using ChokeHold.Gameplay.Grenades;
using Unity.Netcode;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Ce se schimba pe harta, aratat la fel tuturor:
    ///  - usile: cine apasa [F] cere serverului, serverul deschide / inchide usa pentru toti;
    ///  - pregatirea aparatorilor: intaririle si baricadele facute de un aparator apar la toti (serverul verifica
    ///    ca e aparator si in viata);
    ///  - grenadele: aruncarea se trimite tuturor si fiecare calculator simuleaza grenada (fum, flash, foc, ace),
    ///    dar damage-ul il da doar grenada celui care a aruncat-o (prin server, ca orice damage).
    /// Usile, peretii si baricadele sunt numerotate la fel pe toate calculatoarele (NetworkIds).
    /// Sta pe prefab-ul MatchState.
    /// </summary>
    public class NetworkWorld : NetworkBehaviour, SimpleDoor.IRelay, DefenderPrepController.INetwork
    {
        private List<SimpleDoor> doors = new List<SimpleDoor>();
        private List<Destructible> walls = new List<Destructible>();
        private List<BarricadePoint> barricades = new List<BarricadePoint>();

        public override void OnNetworkSpawn()
        {
            doors = NetworkIds.Ordered<SimpleDoor>();
            walls = NetworkIds.Ordered<Destructible>();
            barricades = NetworkIds.Ordered<BarricadePoint>();

            SimpleDoor.Relay = this;
            DefenderPrepController.Network = this;
            GrenadeInventory.Thrown += OnLocalThrow;
        }

        public override void OnNetworkDespawn()
        {
            Unhook();
        }

        public override void OnDestroy()
        {
            Unhook();
            base.OnDestroy();
        }

        private void Unhook()
        {
            if (ReferenceEquals(SimpleDoor.Relay, this)) SimpleDoor.Relay = null;
            if (ReferenceEquals(DefenderPrepController.Network, this)) DefenderPrepController.Network = null;
            GrenadeInventory.Thrown -= OnLocalThrow;
        }

        private TeamMember SenderMember(RpcParams rpcParams)
        {
            NetworkObject player = NetworkManager.SpawnManager.GetPlayerNetworkObject(rpcParams.Receive.SenderClientId);
            return player != null ? player.GetComponent<TeamMember>() : null;
        }

        // ------------------------------------------------------------------
        // Usi
        // ------------------------------------------------------------------

        public bool Route(SimpleDoor door, bool open)
        {
            int index = doors.IndexOf(door);
            if (!IsSpawned || index < 0)
            {
                return false;
            }

            if (IsServer)
            {
                door.SetOpen(open);
                DoorRpc(index, open);
            }
            else
            {
                DoorRequestRpc(index, open);
            }
            return true;
        }

        [Rpc(SendTo.Server)]
        private void DoorRequestRpc(int index, bool open, RpcParams rpcParams = default)
        {
            TeamMember sender = SenderMember(rpcParams);
            SimpleDoor door = index >= 0 && index < doors.Count ? doors[index] : null;
            if (door == null || sender == null || !sender.IsAlive ||
                Vector3.Distance(sender.transform.position, door.transform.position) > 6f)
            {
                return;
            }
            door.SetOpen(open);
            DoorRpc(index, open);
        }

        [Rpc(SendTo.NotServer)]
        private void DoorRpc(int index, bool open)
        {
            if (index >= 0 && index < doors.Count)
            {
                doors[index].SetOpen(open);
            }
        }

        // ------------------------------------------------------------------
        // Pregatirea aparatorilor (s-a facut deja local; aici ajunge la ceilalti)
        // ------------------------------------------------------------------

        public void Reinforced(Destructible wall)
        {
            int index = walls.IndexOf(wall);
            if (!IsSpawned || index < 0) return;
            if (IsServer) PrepRpc(0, index);
            else PrepRequestRpc(0, index);
        }

        public void Built(BarricadePoint point)
        {
            int index = barricades.IndexOf(point);
            if (!IsSpawned || index < 0) return;
            if (IsServer) PrepRpc(1, index);
            else PrepRequestRpc(1, index);
        }

        [Rpc(SendTo.Server)]
        private void PrepRequestRpc(int kind, int index, RpcParams rpcParams = default)
        {
            TeamMember sender = SenderMember(rpcParams);
            if (sender == null || !sender.IsAlive || sender.Team != Team.Defenders)
            {
                return;
            }
            ApplyPrep(kind, index);
            PrepRpc(kind, index);
        }

        [Rpc(SendTo.NotServer)]
        private void PrepRpc(int kind, int index)
        {
            ApplyPrep(kind, index);       // la cel care a facut-o nu schimba nimic (deja facuta)
        }

        private void ApplyPrep(int kind, int index)
        {
            if (kind == 0 && index >= 0 && index < walls.Count)
            {
                walls[index].Reinforce();
            }
            else if (kind == 1 && index >= 0 && index < barricades.Count)
            {
                barricades[index].Build();
            }
        }

        // ------------------------------------------------------------------
        // Grenade
        // ------------------------------------------------------------------

        private void OnLocalThrow(TeamMember thrower, GrenadeType type, Vector3 start, Vector3 velocity)
        {
            NetworkObject net = thrower != null ? thrower.GetComponent<NetworkObject>() : null;
            if (!IsSpawned || net == null || !net.IsOwner)
            {
                return;
            }

            if (IsServer)
            {
                ThrowRpc(net.NetworkObjectId, (int)type, start, velocity);
            }
            else
            {
                ThrowRequestRpc((int)type, start, velocity);
            }
        }

        [Rpc(SendTo.Server)]
        private void ThrowRequestRpc(int type, Vector3 start, Vector3 velocity, RpcParams rpcParams = default)
        {
            TeamMember sender = SenderMember(rpcParams);
            if (sender == null)
            {
                return;
            }
            ulong id = sender.GetComponent<NetworkObject>().NetworkObjectId;
            SpawnReplica(id, type, start, velocity);       // pe server (host): copia, fara damage
            ThrowRpc(id, type, start, velocity);
        }

        /// <summary>La toti ceilalti clienti (cel care a aruncat are deja grenada lui).</summary>
        [Rpc(SendTo.NotServer)]
        private void ThrowRpc(ulong thrower, int type, Vector3 start, Vector3 velocity)
        {
            SpawnReplica(thrower, type, start, velocity);
        }

        private void SpawnReplica(ulong thrower, int type, Vector3 start, Vector3 velocity)
        {
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(thrower, out NetworkObject net) || net.IsOwner)
            {
                return;     // e grenada mea: am aruncat-o eu
            }
            GrenadeProjectile.Spawn((GrenadeType)type, start, velocity, net.GetComponent<TeamMember>(), replica: true);
        }
    }
}
