using System;
using System.IO;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Test.Server
{
    internal sealed class ServerWebHosting : IDisposable
    {
        private readonly X509Certificate2 certificate;
        private readonly byte[] tokenHash;
        private readonly int maxConcurrentWebSockets;

        internal ServerWebHosting(ServerOptions options)
        {
            maxConcurrentWebSockets = options.MaxConcurrentWebSockets;
            if (options.AuthTokenEnvironmentVariable != null)
                tokenHash = Hash(ReadSecret(options.AuthTokenEnvironmentVariable));

            if (options.TlsCertificatePath != null)
            {
                string password = options.TlsCertificatePasswordEnvironmentVariable == null ? null :
                    ReadSecret(options.TlsCertificatePasswordEnvironmentVariable);
                var keyStorage = OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet;
                certificate = new X509Certificate2(options.TlsCertificatePath, password, keyStorage);
                if (!certificate.HasPrivateKey)
                {
                    certificate.Dispose();
                    throw new InvalidDataException("The TLS certificate must contain a private key.");
                }
            }
        }

        internal WebApplication Build(int port, bool localDuel = false)
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders().AddJsonConsole();
            builder.WebHost.ConfigureKestrel(server =>
            {
                server.Limits.MaxConcurrentUpgradedConnections = maxConcurrentWebSockets;
                server.Listen(IPAddress.Loopback, port, listener =>
                {
                    if (!localDuel && certificate != null) listener.UseHttps(certificate);
                });
            });
            var web = builder.Build();
            web.UseRouting();
            if (!localDuel && tokenHash != null)
            {
                web.Use(async (context, next) =>
                {
                    var endpoint = context.GetEndpoint();
                    if (endpoint == null || endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null ||
                        (context.Request.IsHttps && IsAuthorized(context.Request.Headers.Authorization)))
                    {
                        await next(context);
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.Headers.WWWAuthenticate = "Bearer";
                });
            }

            web.UseWebSockets();
            return web;
        }

        private bool IsAuthorized(string header) => AuthenticationHeaderValue.TryParse(header, out var authorization) &&
            authorization.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(authorization.Parameter) &&
            CryptographicOperations.FixedTimeEquals(tokenHash, Hash(authorization.Parameter));

        private static string ReadSecret(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("A credential environment variable name is empty.");
            string secret = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(secret) ?
                throw new InvalidDataException($"Credential environment variable '{name}' is missing or empty.") :
                secret;
        }

        private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

        public void Dispose() => certificate?.Dispose();
    }
}
