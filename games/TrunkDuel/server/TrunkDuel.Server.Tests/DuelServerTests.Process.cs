using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace TrunkDuel.Server.Tests
{
    public sealed partial class DuelServerTests
    {
        private sealed class ServerProcess : IAsyncDisposable
        {
            private readonly string config;
            private readonly DirectoryInfo temporaryProfiles;
            private readonly Process process;
            private readonly ConcurrentQueue<string> logs = new();
            internal Uri Session { get; }

            private ServerProcess(string config, DirectoryInfo temporaryProfiles, Process process, int port)
            {
                this.config = config;
                this.temporaryProfiles = temporaryProfiles;
                this.process = process;
                Session = new Uri($"http://127.0.0.1:{port}/trunk-duel/");
            }

            internal static async Task<ServerProcess> StartAsync(CancellationToken token, int port = 0,
                string duelProfiles = null)
            {
                if (port == 0)
                {
                    var listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    listener.Stop();
                }
                string config = Path.GetTempFileName();
                var temporaryProfiles = duelProfiles == null ? Directory.CreateTempSubdirectory("awith-duel-profiles-") : null;
                var settings = new Dictionary<string, object>
                {
                    ["duelPort"] = port,
                    ["duelProfileDirectory"] = duelProfiles ?? temporaryProfiles.FullName
                };
                await File.WriteAllTextAsync(config, JsonSerializer.Serialize(settings), token);
                var start = new ProcessStartInfo("dotnet")
                {
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    CreateNoWindow = true, UseShellExecute = false
                };
                foreach (string argument in new[] { Path.Combine(AppContext.BaseDirectory, "TrunkDuel.Server.dll"),
                    "--config", config, "--run-for-seconds", "120" })
                    start.ArgumentList.Add(argument);

                var process = new Process { StartInfo = start };
                var server = new ServerProcess(config, temporaryProfiles, process, port);
                process.OutputDataReceived += (_, line) => { if (line.Data != null) server.logs.Enqueue(line.Data); };
                process.ErrorDataReceived += (_, line) => { if (line.Data != null) server.logs.Enqueue(line.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                using var http = new HttpClient();
                try
                {
                    while (!process.HasExited)
                    {
                        try
                        {
                            using var response = await http.GetAsync($"http://127.0.0.1:{port}/trunk-duel/status", token);
                            if (response.IsSuccessStatusCode) return server;
                        }
                        catch (HttpRequestException) { }
                        await Task.Delay(40, token);
                    }
                    throw new InvalidOperationException("TrunkDuel.Server exited before the duel endpoint was ready.");
                }
                catch
                {
                    await server.DisposeAsync();
                    throw;
                }
            }

            public async ValueTask DisposeAsync()
            {
                try
                {
                    await StopAsync();
                    TestContext.Progress.WriteLine(string.Join(Environment.NewLine, logs));
                }
                finally
                {
                    process.Dispose();
                    File.Delete(config);
                    temporaryProfiles?.Delete(recursive: true);
                }
            }

            internal async Task StopAsync()
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }
}
