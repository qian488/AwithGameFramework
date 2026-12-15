using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

namespace AwithGameFrame.Core.Resources
{
    /// <summary>Registers the store in this host and releases it when this module stops.</summary>
    public sealed class ResourceModule : GameModule
    {
        /// <summary>Creates a resource module hosting the specified store under the given module identifier and dependencies.</summary>
        public ResourceModule(ResourceStore store, string id = "resources", IReadOnlyCollection<string> dependencies = null)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Module ID cannot be empty.", nameof(id));
            Id = id;
            Dependencies = dependencies == null ? Array.Empty<string>() : new List<string>(dependencies).AsReadOnly();
        }

        /// <summary>Resource store owned and exposed by this module.</summary>
        public ResourceStore Store { get; }
        /// <summary>Unique identifier of this module.</summary>
        public override string Id { get; }
        /// <summary>Identifiers of modules that must start before this module.</summary>
        public override IReadOnlyCollection<string> Dependencies { get; }
        /// <summary>Registers <see cref="Store"/> into the host service container.</summary>
        public override Task StartAsync(GameContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.Services.Register(Store);
            return Task.CompletedTask;
        }
        /// <summary>Disposes <see cref="Store"/> and releases all managed resources.</summary>
        public override Task StopAsync(GameContext context, CancellationToken cancellationToken) => Store.DisposeAsync().AsTask();
    }
}
