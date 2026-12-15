using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

namespace AwithGameFrame.Core.Flow
{
    /// <summary>Attaches flow entry, frame ticks and final exit to a GameHost session.</summary>
    public sealed class FlowModule : GameModule
    {
        private readonly FlowMachine _machine;
        private readonly IGameFlow _initialFlow;

        /// <summary>Initializes a new <see cref="FlowModule"/> wrapping the given <see cref="FlowMachine"/>.</summary>
        public FlowModule(FlowMachine machine, IGameFlow initialFlow = null, string id = "flow", IReadOnlyCollection<string> dependencies = null)
        {
            _machine = machine ?? throw new ArgumentNullException(nameof(machine));
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Module ID cannot be empty.", nameof(id));
            _initialFlow = initialFlow;
            Id = id;
            Dependencies = dependencies == null ? Array.Empty<string>() : new List<string>(dependencies).AsReadOnly();
        }

        /// <summary>Gets the module identifier.</summary>
        public override string Id { get; }
        /// <summary>Gets the identifiers of modules this module depends on.</summary>
        public override IReadOnlyCollection<string> Dependencies { get; }
        /// <summary>Switches to the configured initial flow, if any.</summary>
        public override Task StartAsync(GameContext context, CancellationToken cancellationToken) =>
            _initialFlow == null ? Task.CompletedTask : _machine.SwitchAsync(_initialFlow, cancellationToken);
        /// <summary>Stops the underlying flow machine and exits any active flow.</summary>
        public override Task StopAsync(GameContext context, CancellationToken cancellationToken) => _machine.StopAsync();
        /// <summary>Forwards frame ticks to the underlying flow machine.</summary>
        public override void Tick(GameContext context, double deltaSeconds) => _machine.Tick(deltaSeconds);
    }
}
