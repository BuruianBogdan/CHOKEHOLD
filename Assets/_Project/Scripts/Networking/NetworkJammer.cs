using ChokeHold.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Signal Jammer-ul in retea. Clientul care tine [F] trimite serverului inceputul, renuntarea si terminarea
    /// (SignalJammerController.Relay); serverul verifica (echipa, faza, distanta, durata) si conduce starea
    /// oficiala, pe care o trimite tuturor: ce jammer e pornit, cine porneste / opreste acum, starea fiecarui nod.
    /// Sta pe prefab-ul MatchState.
    /// </summary>
    public class NetworkJammer : NetworkBehaviour, SignalJammerController.IRelay
    {
        private struct Snapshot : INetworkSerializeByMemcpy, System.IEquatable<Snapshot>
        {
            public sbyte Active;
            public ulong Actor;            // NetworkObjectId + 1 (0 = nimeni)
            public bool Activating;
            public ulong LastActivator;    // NetworkObjectId + 1
            public byte State0, State1, State2, State3;

            public bool Equals(Snapshot o) =>
                Active == o.Active && Actor == o.Actor && Activating == o.Activating && LastActivator == o.LastActivator &&
                State0 == o.State0 && State1 == o.State1 && State2 == o.State2 && State3 == o.State3;
        }

        private readonly NetworkVariable<Snapshot> state = new NetworkVariable<Snapshot>();
        private SignalJammerController jammer;

        public override void OnNetworkSpawn()
        {
            RoundManager rounds = RoundManager.Instance;
            jammer = rounds != null ? rounds.Jammer : null;
            if (jammer == null)
            {
                return;
            }

            if (!IsServer)
            {
                SignalJammerController.Relay = this;
                state.OnValueChanged += OnStateChanged;
                Apply(state.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= OnStateChanged;
            if (ReferenceEquals(SignalJammerController.Relay, this))
            {
                SignalJammerController.Relay = null;
            }
        }

        public override void OnDestroy()
        {
            if (ReferenceEquals(SignalJammerController.Relay, this))
            {
                SignalJammerController.Relay = null;
            }
            base.OnDestroy();
        }

        // ------------------------------------------------------------------
        // Server: starea oficiala trimisa tuturor
        // ------------------------------------------------------------------
        private void Update()
        {
            if (!IsSpawned || !IsServer || jammer == null)
            {
                return;
            }

            Snapshot now = new Snapshot
            {
                Active = (sbyte)jammer.IndexOf(jammer.ActiveNode),
                Actor = IdOf(jammer.ActingMember),
                Activating = jammer.IsActivating,
                LastActivator = IdOf(jammer.LastActivator),
                State0 = StateOf(0), State1 = StateOf(1), State2 = StateOf(2), State3 = StateOf(3),
            };
            if (!now.Equals(state.Value))
            {
                state.Value = now;
            }
        }

        private byte StateOf(int index)
        {
            SignalJammerNode node = jammer.NodeAt(index);
            return node != null ? (byte)node.State : (byte)0;
        }

        private static ulong IdOf(TeamMember member)
        {
            NetworkObject net = member != null ? member.GetComponent<NetworkObject>() : null;
            return net != null && net.IsSpawned ? net.NetworkObjectId + 1 : 0;
        }

        private TeamMember MemberOf(ulong id)
        {
            return id != 0 && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id - 1, out NetworkObject net)
                ? net.GetComponent<TeamMember>()
                : null;
        }

        private TeamMember SenderMember(RpcParams rpcParams)
        {
            NetworkObject player = NetworkManager.SpawnManager.GetPlayerNetworkObject(rpcParams.Receive.SenderClientId);
            return player != null ? player.GetComponent<TeamMember>() : null;
        }

        // ------------------------------------------------------------------
        // Client -> server
        // ------------------------------------------------------------------
        public void Begin(int node, bool activating) => BeginRpc(node, activating);
        public void Cancel() => CancelRpc();
        public void Complete(int node, bool activating) => CompleteRpc(node, activating);

        [Rpc(SendTo.Server)]
        private void BeginRpc(int node, bool activating, RpcParams rpcParams = default)
        {
            jammer.ServerBegin(SenderMember(rpcParams), jammer.NodeAt(node), activating);
        }

        [Rpc(SendTo.Server)]
        private void CancelRpc(RpcParams rpcParams = default)
        {
            jammer.ServerCancel(SenderMember(rpcParams));
        }

        [Rpc(SendTo.Server)]
        private void CompleteRpc(int node, bool activating, RpcParams rpcParams = default)
        {
            jammer.ServerComplete(SenderMember(rpcParams), jammer.NodeAt(node), activating);
        }

        // ------------------------------------------------------------------
        // Client: aplica starea primita
        // ------------------------------------------------------------------
        private void OnStateChanged(Snapshot previous, Snapshot current)
        {
            Apply(current);
        }

        private void Apply(Snapshot s)
        {
            if (jammer == null)
            {
                return;
            }

            JammerState[] states =
            {
                (JammerState)s.State0, (JammerState)s.State1, (JammerState)s.State2, (JammerState)s.State3,
            };
            jammer.ApplyServerState(s.Active, MemberOf(s.Actor), s.Activating, MemberOf(s.LastActivator), states);
        }
    }
}
