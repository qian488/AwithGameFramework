using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BBads.Server
{
    internal sealed class ServerHealthProbe
    {
        private readonly WebApplication web;
        private int ready;

        internal ServerHealthProbe(int port, BBadsRooms rooms)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<IHostLifetime, ProbeHostLifetime>();
            builder.WebHost.ConfigureKestrel(server =>
            {
                server.Listen(IPAddress.Loopback, port);
                server.Limits.MaxConcurrentConnections = 32;
                server.Limits.MaxRequestBodySize = 16 * 1024;
                server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
                server.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(5);
            });

            web = builder.Build();
            web.MapGet("/healthz", (Func<IResult>)(() => Results.Ok(new { healthy = true })));
            web.MapGet("/readyz", (Func<IResult>)Readiness);
            rooms.MapEndpoints(web);
        }

        internal Task StartAsync(CancellationToken cancellationToken) => web.StartAsync(cancellationToken);

        internal void SetReady(bool value) => Volatile.Write(ref ready, value ? 1 : 0);

        internal async Task StopAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await web.StopAsync(deadline.Token); }
            finally { await web.DisposeAsync(); }
        }

        private IResult Readiness()
        {
            bool isReady = Volatile.Read(ref ready) != 0;
            return Results.Json(new { ready = isReady },
                statusCode: isReady ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        }

        // Program owns process signals and coordinates startup cancellation and shutdown.
        private sealed class ProbeHostLifetime : IHostLifetime
        {
            public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        }
    }
}
