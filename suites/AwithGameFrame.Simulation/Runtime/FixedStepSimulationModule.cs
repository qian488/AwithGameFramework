using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

namespace AwithGameFrame.Simulation
{
    /// <summary>
    /// <see cref="GameHost"/> module that owns a <see cref="SimulationWorld"/> and drives it with a bounded
    /// fixed-timestep accumulator so client hosts and authoritative server shards share identical stepping rules.
    /// </summary>
    public sealed class FixedStepSimulationModule : GameModule
    {
        private readonly Action<SimulationWorld> beforeStep;
        private readonly Action<SimulationWorld> afterStep;
        private double accumulatorSeconds;
        private bool paused;

        /// <summary>Initializes a new fixed-step module wrapping <paramref name="world"/>.</summary>
        public FixedStepSimulationModule(
            SimulationWorld world,
            int maxSubStepsPerTick = 4,
            string moduleId = "AwithGameFrame.Simulation.FixedStep",
            Action<SimulationWorld> beforeStep = null,
            Action<SimulationWorld> afterStep = null)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            if (maxSubStepsPerTick < 1 || maxSubStepsPerTick > 32)
            {
                throw new ArgumentOutOfRangeException(nameof(maxSubStepsPerTick), "Max sub-steps per tick must be within 1..32.");
            }

            if (string.IsNullOrWhiteSpace(moduleId))
            {
                throw new ArgumentException("Module ID is required.", nameof(moduleId));
            }

            MaxSubStepsPerTick = maxSubStepsPerTick;
            Id = moduleId;
            this.beforeStep = beforeStep;
            this.afterStep = afterStep;
        }

        /// <inheritdoc />
        public override string Id { get; }

        /// <summary>Gets the simulation world driven by this module.</summary>
        public SimulationWorld World { get; }

        /// <summary>Gets the maximum number of fixed steps executed within a single host tick.</summary>
        public int MaxSubStepsPerTick { get; }

        /// <summary>Gets the unconsumed time remainder in seconds waiting for the next fixed step.</summary>
        public double AccumulatorSeconds => accumulatorSeconds;

        /// <summary>Gets the normalized interpolation alpha in [0, 1) between the previous and next simulation step.</summary>
        public double InterpolationAlpha => Math.Min(1.0, accumulatorSeconds / World.StepSeconds);

        /// <inheritdoc />
        public override Task StartAsync(GameContext context, CancellationToken cancellationToken)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            context.Services.Register(World);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public override Task PauseAsync(GameContext context, CancellationToken cancellationToken)
        {
            paused = true;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public override Task ResumeAsync(GameContext context, CancellationToken cancellationToken)
        {
            paused = false;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public override void Tick(GameContext context, double deltaSeconds)
        {
            if (paused || deltaSeconds <= 0.0 || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds))
            {
                return;
            }

            accumulatorSeconds += deltaSeconds;
            double stepSeconds = World.StepSeconds;
            int executed = 0;
            while (accumulatorSeconds + 1e-9 >= stepSeconds && executed < MaxSubStepsPerTick)
            {
                accumulatorSeconds = Math.Max(0.0, accumulatorSeconds - stepSeconds);
                beforeStep?.Invoke(World);
                World.Step();
                afterStep?.Invoke(World);
                executed++;
            }

            if (executed == MaxSubStepsPerTick && accumulatorSeconds > stepSeconds)
            {
                // Clamp backlog to one step to avoid spiral-of-death lag spikes.
                accumulatorSeconds = stepSeconds;
            }
        }
    }
}
