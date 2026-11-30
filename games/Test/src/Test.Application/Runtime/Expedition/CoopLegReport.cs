using System;
using System.Numerics;
using Test.Application.Combat;
using Test.Domain.Combat;

namespace Test.Application.Expedition
{
    public sealed class CoopLegReport
    {
        public int SwordHealth { get; set; }
        public int BowHealth { get; set; }
        public int SwordPosture { get; set; }
        public int BowPosture { get; set; }
        public int Arrows { get; set; }
        public bool RescueUsed { get; set; }

        public static CoopLegReport From(RaidState state) => new CoopLegReport
        {
            SwordHealth = state.Sword.Vitality.Health, BowHealth = state.Bow.Vitality.Health,
            SwordPosture = state.Sword.Vitality.Posture, BowPosture = state.Bow.Vitality.Posture,
            Arrows = state.ArrowsRemaining ?? 0, RescueUsed = state.RescueUsed
        };
    }

    public sealed class CoopExpeditionRecording : IDisposable
    {
        private readonly RaidSession raid;
        private readonly ContractReplay replay;
        private bool exceeded;

        public CoopExpeditionRecording(RaidSession raid, string route, string version, string fingerprint, string configurationHash)
        {
            this.raid = raid;
            replay = new ContractReplay { ContractId = route, ContentVersion = version,
                Fingerprint = fingerprint, ConfigurationHash = configurationHash };
            Capture(raid.State);
            raid.Stepped += Capture;
        }

        public ContractReplay Finish()
        {
            if (exceeded || raid.State.Outcome != RaidOutcome.Victory) return null;
            replay.RecordedAtUtc = DateTime.UtcNow;
            return replay;
        }

        private void Capture(RaidState state)
        {
            if (replay.Frames.Count == ContractReplay.MaximumTicks) { exceeded = true; return; }
            var actors = new ReplayActor[3];
            for (int index = 0; index < actors.Length; index++)
            {
                var actor = index == 2 ? state.Boss : state.Player(index);
                var view = raid.View(index);
                actors[index] = new ReplayActor
                {
                    Position = new Vector3(actor.Position.X, 0, actor.Position.Y), Facing = view.Facing,
                    Health = actor.Vitality.Health, Posture = actor.Vitality.Posture, HealthLimit = view.HealthLimit,
                    PostureLimit = view.PostureLimit, Phase = view.Phase, PhaseProgress = view.PhaseProgress,
                    AttackArc = view.AttackArc, Guarding = view.Guarding, Dodging = view.Dodging, Moving = view.Moving, Broken = view.Broken
                };
            }
            replay.Frames.Add(new ReplayFrame
            {
                PoseTick = state.Tick, Encounter = Encounter.Gate,
                Status = state.Outcome == RaidOutcome.Victory ? RunStatus.Victory : RunStatus.Fighting,
                Actors = actors, Arrows = state.Arrow is ArrowFlight arrow
                    ? new[] { new ReplayArrow { Position = arrow.Position, Velocity = arrow.Velocity } } : Array.Empty<ReplayArrow>(),
                RescueRemaining = state.RescueRemaining
            });
        }

        public void Dispose() => raid.Stepped -= Capture;
    }
}
