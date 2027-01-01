using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace TrunkDuel.Server
{
    internal static class ServerWebHosting
    {
        internal static WebApplication Build(int port)
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders().AddJsonConsole();
            builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, port));
            return builder.Build();
        }

    }
}
