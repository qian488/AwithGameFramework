using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Flow;
using AwithGameFrame.Core.Hosting;

namespace AwithGameFrame.Extensions.Presentation
{
    /// <summary>A re-enterable navigation destination. Every entry owns exactly the view it opened.</summary>
    public sealed class ViewFlow : GameFlow
    {
        private readonly ViewService service;
        private readonly ViewRequest request;
        private ViewHandle handle;
        /// <summary>Initializes a flow that opens and closes the specified view request through the view service.</summary>
        public ViewFlow(ViewService service, ViewRequest request)
        { this.service = service ?? throw new ArgumentNullException(nameof(service)); this.request = request ?? throw new ArgumentNullException(nameof(request)); }
        /// <summary>Gets the flow identifier, matching the view request key.</summary>
        public override string Id => request.Key;
        /// <summary>Gets the handle of the currently open view, or null when not entered.</summary>
        public ViewHandle Handle => handle;
        /// <summary>Opens the configured view when entering this flow.</summary>
        public override async Task EnterAsync(GameContext context, CancellationToken cancellationToken) => handle = await service.OpenAsync(request, cancellationToken);
        /// <summary>Closes the opened view when exiting this flow.</summary>
        public override async Task ExitAsync(GameContext context, CancellationToken cancellationToken)
        {
            var current = handle; handle = null;
            if (current != null) await current.CloseAsync();
        }
    }

    /// <summary>Integrates a <see cref="ViewService"/> into a game host lifecycle.</summary>
    public sealed class PresentationModule : GameModule
    {
        private readonly ViewService service;
        /// <summary>Initializes a presentation module for the specified view service.</summary>
        public PresentationModule(ViewService service, string id = "presentation", IReadOnlyCollection<string> dependencies = null)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Module ID cannot be empty.", nameof(id));
            Id = id;
            Dependencies = new List<string>(dependencies ?? new[] { "resources" }).AsReadOnly();
        }
        /// <summary>Gets the module identifier.</summary>
        public override string Id { get; }
        /// <summary>Gets the module dependency identifiers.</summary>
        public override IReadOnlyCollection<string> Dependencies { get; }
        /// <summary>Registers the view service in the host context.</summary>
        public override Task StartAsync(GameContext context, CancellationToken cancellationToken)
        { cancellationToken.ThrowIfCancellationRequested(); context.Services.Register(service); return Task.CompletedTask; }
        /// <summary>Stops the view service and closes all open views when the module stops.</summary>
        public override Task StopAsync(GameContext context, CancellationToken cancellationToken) => service.StopAsync();
    }
}
