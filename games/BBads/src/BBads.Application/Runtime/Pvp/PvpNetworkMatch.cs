using System;
using System.Collections.Generic;
using System.Numerics;

namespace BBads.Application.Pvp
{
    public sealed class PvpNetworkPlayerState
    {
        internal PvpNetworkPlayerState(int playerId, float health, Vector3 position, BBadsPvpBackpackSnapshot backpack)
        {
            PlayerId = playerId;
            Health = health;
            Position = position;
            Backpack = backpack;
        }

        public int PlayerId { get; }
        public float Health { get; }
        public Vector3 Position { get; }
        public bool Alive => Health > 0;
        public BBadsPvpBackpackSnapshot Backpack { get; }
    }

    public sealed class PvpNetworkMatchResult
    {
        internal PvpNetworkMatchResult(int tick, int winner, int loser)
        {
            Tick = tick;
            Winner = winner;
            Loser = loser;
        }

        public int Tick { get; }
        public int Winner { get; }
        public int Loser { get; }
    }

    public sealed class PvpNetworkSnapshot
    {
        internal PvpNetworkSnapshot(int tick, string stateHash, PvpNetworkPlayerState playerOne,
            PvpNetworkPlayerState playerTwo, PvpNetworkMatchResult result,
            BBadsPvpPhase? phase = null, int countdownTicksRemaining = 0)
        {
            Tick = tick;
            StateHash = stateHash;
            PlayerOne = playerOne;
            PlayerTwo = playerTwo;
            Result = result;
            Phase = phase;
            CountdownTicksRemaining = countdownTicksRemaining;
        }

        public int Tick { get; }
        public string StateHash { get; }
        public PvpNetworkPlayerState PlayerOne { get; }
        public PvpNetworkPlayerState PlayerTwo { get; }
        public PvpNetworkMatchResult Result { get; }
        public BBadsPvpPhase? Phase { get; }
        public int CountdownTicksRemaining { get; }
        public BBadsLaneState BBadsLane { get; internal set; }
    }

    public sealed class PvpNetworkCue
    {
        internal PvpNetworkCue(int sequence, int tick, int attacker, int target, PvpContactResult result)
        {
            Sequence = sequence;
            Tick = tick;
            Attacker = attacker;
            Target = target;
            Result = result;
        }

        public int Sequence { get; }
        public int Tick { get; }
        public int Attacker { get; }
        public int Target { get; }
        public PvpContactResult Result { get; }
    }

    public sealed class PvpNetworkStepResult
    {
        internal PvpNetworkStepResult(PvpNetworkSnapshot snapshot, IReadOnlyList<PvpNetworkCue> cues)
        {
            Snapshot = snapshot;
            Cues = cues;
        }

        public PvpNetworkSnapshot Snapshot { get; }
        public IReadOnlyList<PvpNetworkCue> Cues { get; }
    }

    public interface IPvpNetworkMatch
    {
        PvpNetworkSnapshot Snapshot { get; }
        PvpNetworkStepResult Advance(PvpInputFrame playerOne, PvpInputFrame playerTwo);
    }
}
