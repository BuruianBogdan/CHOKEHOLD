using ChokeHold.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ChokeHold.Networking
{
    /// <summary>
    /// Starea rundei de pe server (faza, timp ramas, runda, scor, ultimul castigator) trimisa clientilor.
    /// Pe client RoundManager nu mai numara singur (RoundManager.IsFollower) si aplica ce primeste.
    /// E un prefab mic (Prefabs/Network/MatchState) creat de server la pornire: fara management de scene in
    /// retea, obiectele de retea puse direct in scena nu se pot folosi.
    /// </summary>
    public class NetworkRoundState : NetworkBehaviour
    {
        private struct Snapshot : INetworkSerializeByMemcpy, System.IEquatable<Snapshot>
        {
            public byte Phase;
            public float Remaining;
            public short Round;
            public byte Attackers;
            public byte Defenders;
            public byte Winner;
            public byte Reason;

            public bool SameState(Snapshot other) =>
                Phase == other.Phase && Round == other.Round && Attackers == other.Attackers &&
                Defenders == other.Defenders && Winner == other.Winner && Reason == other.Reason;

            public bool Equals(Snapshot other) => SameState(other) && Mathf.Approximately(Remaining, other.Remaining);
        }

        private const float TimeResync = 1f;     // timpul se corecteaza o data pe secunda; schimbarile de faza pleaca imediat

        private readonly NetworkVariable<Snapshot> state = new NetworkVariable<Snapshot>();
        private RoundManager rounds;
        private float nextResync;

        public override void OnNetworkSpawn()
        {
            rounds = RoundManager.Instance;
            if (rounds == null)
            {
                Debug.LogError("NetworkRoundState: nu exista RoundManager in scena.");
                return;
            }
            if (!IsServer)
            {
                state.OnValueChanged += OnStateChanged;
                Apply(state.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= OnStateChanged;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || rounds == null)
            {
                return;
            }

            Snapshot now = new Snapshot
            {
                Phase = (byte)rounds.Phase,
                Remaining = rounds.PhaseTimeRemaining,
                Round = (short)rounds.RoundNumber,
                Attackers = (byte)rounds.AttackerScore,
                Defenders = (byte)rounds.DefenderScore,
                Winner = (byte)rounds.LastWinner,
                Reason = (byte)rounds.LastEndReason,
            };

            if (!now.SameState(state.Value) || Time.unscaledTime >= nextResync)
            {
                nextResync = Time.unscaledTime + TimeResync;
                state.Value = now;
            }
        }

        private void OnStateChanged(Snapshot previous, Snapshot current)
        {
            Apply(current);
        }

        private void Apply(Snapshot s)
        {
            if (rounds == null || (s.Round <= 0 && (RoundPhase)s.Phase != RoundPhase.Warmup))
            {
                return;     // serverul n-a pornit inca prima runda
            }

            rounds.ApplyServerState((RoundPhase)s.Phase, s.Remaining, s.Round, s.Attackers, s.Defenders,
                (Team)s.Winner, (RoundEndReason)s.Reason);
        }
    }
}
