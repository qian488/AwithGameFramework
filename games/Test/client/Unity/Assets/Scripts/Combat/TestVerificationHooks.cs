using System;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using InputFrame = Test.Application.Protocol.PvpInputFrame;
using PlayerSnapshot = Test.Application.Protocol.PvpPlayerSnapshot;

namespace Test.Client.Combat
{
    internal interface IPvpSmokeDriver
    {
        void RecordJoin(PvpJoinResponse join);
        void RecordRoom(PvpRoomMessage room);
        void RecordSentInput();
        void RecordFailure(string message);
        void RecordLaneReset(BBadsPvpLaneView lane);
        void RecordTournament(PvpTournamentState state);
        void RecordSnapshot(PvpSnapshotMessage snapshot, PlayerSnapshot[] players, int localSimulationTick);
        InputFrame BuildInput(PvpSnapshotMessage snapshot, PlayerSnapshot[] players, int slot, long tick);
    }

    internal static class TestVerificationHooks
    {
        internal static Func<bool> IsPassEvidenceRequested { get; set; }
        internal static string AdventureSaveDirectory { get; set; }
        internal static Action<CombatShowcase> OnCombatShowcaseStarted { get; set; }
        internal static Action<RainPassCamp> OnRainPassCampInitialized { get; set; }

        internal static bool PassEvidenceRequested => IsPassEvidenceRequested != null && IsPassEvidenceRequested();
    }
}
