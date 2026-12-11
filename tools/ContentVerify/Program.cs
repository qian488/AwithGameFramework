using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking.Content;

namespace AwithGameFrame.Tools.ContentVerification
{
    /// <summary>Local HTTP acceptance tool for actual published engine files. Not a production HTTP server.</summary>
    internal static class Program
    {
        private static readonly JsonSerializerOptions ReportJsonOptions = new JsonSerializerOptions { WriteIndented = true };

        private static async Task<int> Main(string[] arguments)
        {
            if (arguments.Length == 3 && arguments[0] == "sign")
            {
                var bytes = File.ReadAllBytes(arguments[1]);
                ContentManifest.FromJson(bytes);
                using var signer = ReadKey(arguments[2]);
                var signature = signer.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var file = new FileStream(Path.ChangeExtension(arguments[1], ".sig"), FileMode.CreateNew);
                file.Write(signature);
                return 0;
            }
            if (arguments.Length != 0 && arguments[0] == "remote")
                return await VerifyRemoteAsync(arguments[1..]);

            if (arguments.Length is not (3 or 4))
                throw new ArgumentException("Usage: ContentVerify <published-directory> <installation-directory> <report.json> [public-key.pem]");
            string root = NormalizePath(arguments[0]);
            string installation = NormalizePath(arguments[1]);
            string reportPath = NormalizePath(arguments[2]);
            if (ContainsPath(root, installation) || ContainsPath(installation, root))
            {
                Console.Error.WriteLine("Published and installation directories must be separate trees.");
                return 1;
            }
            if (ContainsPath(root, reportPath) || ContainsPath(installation, reportPath))
            {
                Console.Error.WriteLine("The report must be outside the published and installation trees.");
                return 1;
            }
            using var cancellation = new CancellationTokenSource();
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            var uri = new Uri("http://127.0.0.1:" + endpoint.Port + "/");
            int requests = 0;
            var server = ServeAsync(listener, root, () => Interlocked.Increment(ref requests), cancellation.Token);
            try
            {
                bool signatureVerified = arguments.Length == 4;
                await using var updater = new ContentUpdateService(installation);
                ContentSnapshot snapshot;
                if (signatureVerified)
                {
                    using var key = ReadKey(arguments[3]);
                    snapshot = await updater.UpdateSignedAsync(uri, key);
                }
                else
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                    var bytes = await http.GetByteArrayAsync(new Uri(uri, "content-manifest.json"));
                    snapshot = await updater.UpdateAsync(ContentManifest.FromJson(bytes), uri);
                }
                var manifest = snapshot.Manifest;
                CheckCurrent(updater, snapshot);
                var report = new
                {
                    version = manifest.Version,
                    fingerprint = manifest.Fingerprint,
                    directory = snapshot.Directory,
                    files = manifest.Files.Count,
                    requests,
                    signatureVerified,
                    transport = "localhost HTTP"
                };
                File.WriteAllText(reportPath, JsonSerializer.Serialize(report, ReportJsonOptions));
                Console.WriteLine("CONTENT_HTTP_INSTALL_PASSED files=" + manifest.Files.Count + " requests=" + requests + " directory=" + snapshot.Directory);
                return 0;
            }
            finally
            {
                cancellation.Cancel(); listener.Stop();
                try { await server; }
                catch (OperationCanceledException) { }
                catch (SocketException) when (cancellation.IsCancellationRequested) { }
                catch (ObjectDisposedException) when (cancellation.IsCancellationRequested) { }
            }
        }

        private static async Task<int> VerifyRemoteAsync(string[] arguments)
        {
            if (arguments.Length != 8)
                throw new ArgumentException("Usage: ContentVerify remote <base-uri> <installation-directory> <report.json> <public-key.pem> <fingerprint or -> <next-base-uri or -> <next-fingerprint or -> <require-immutable-cache>");

            var firstUri = ReadRemoteUri(arguments[0]);
            string installation = NormalizePath(arguments[1]);
            string reportPath = NormalizePath(arguments[2]);
            if (ContainsPath(installation, reportPath))
                throw new ArgumentException("The report must be outside the installation tree.");
            if (Directory.Exists(installation) || File.Exists(installation) || File.Exists(reportPath))
                throw new IOException("Use a new installation directory and report path for remote verification.");
            var nextUri = arguments[5] == "-" ? null : ReadRemoteUri(arguments[5]);
            if (nextUri == null && arguments[6] != "-")
                throw new ArgumentException("Supply the next version URI with its fingerprint.");

            using var key = ReadKey(arguments[3]);
            var requireImmutableCache = bool.Parse(arguments[7]);
            var observations = new List<CacheObservation>();
            await using var updater = new ContentUpdateService(installation, new CacheRecordingHandler(observations, requireImmutableCache));
            var first = await updater.UpdateSignedAsync(firstUri, key, OptionalValue(arguments[4]));
            CheckCurrent(updater, first);
            ContentSnapshot next = null;
            ContentSnapshot rolledBack = null;
            if (nextUri != null)
            {
                next = await updater.UpdateSignedAsync(nextUri, key, OptionalValue(arguments[6]));
                CheckCurrent(updater, next);
                if (next.Fingerprint == first.Fingerprint)
                    throw new InvalidDataException("Rollback verification requires two distinct content versions.");
                rolledBack = await updater.RollbackAsync();
                if (rolledBack.Fingerprint != first.Fingerprint || updater.OpenInstalled(next.Fingerprint) == null)
                    throw new InvalidDataException("Rollback failed to restore the first version and preserve the next version.");
                CheckCurrent(updater, first);
            }

            var report = new
            {
                transport = firstUri.Scheme,
                baseUri = firstUri.AbsoluteUri,
                nextBaseUri = nextUri?.AbsoluteUri,
                version = first.Manifest.Version,
                fingerprint = first.Fingerprint,
                directory = first.Directory,
                files = first.Manifest.Files.Count,
                nextVersion = next?.Manifest.Version,
                nextFingerprint = next?.Fingerprint,
                rollbackFingerprint = rolledBack?.Fingerprint,
                signatureVerified = true,
                requests = observations.Count,
                requireImmutableCache,
                cache = observations
            };
            using var reportStream = File.Open(reportPath, FileMode.CreateNew);
            JsonSerializer.Serialize(reportStream, report, ReportJsonOptions);
            Console.WriteLine("CONTENT_REMOTE_INSTALL_PASSED requests=" + observations.Count + " directory=" + first.Directory);
            return 0;
        }

        private static string OptionalValue(string value) => value == "-" ? null : value;

        private static Uri ReadRemoteUri(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && (uri.Scheme != Uri.UriSchemeHttp || !uri.IsLoopback)) ||
                !uri.AbsolutePath.EndsWith('/') || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                uri.UserInfo.Length != 0)
                throw new ArgumentException("Expected an HTTPS version directory URI ending in '/', or HTTP on loopback.");
            return uri;
        }

        private static void CheckCurrent(ContentUpdateService updater, ContentSnapshot expected)
        {
            if (updater.OpenCurrent()?.Fingerprint != expected.Fingerprint)
                throw new InvalidDataException("Installed content pointer differs.");
        }

        private sealed record CacheObservation(string url, int status, string cacheControl, string age, string etag);

        private sealed class CacheRecordingHandler : DelegatingHandler
        {
            private readonly List<CacheObservation> observations;
            private readonly bool requireImmutable;

            public CacheRecordingHandler(List<CacheObservation> observations, bool requireImmutable)
                : base(new HttpClientHandler { AllowAutoRedirect = false })
            {
                this.observations = observations;
                this.requireImmutable = requireImmutable;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var response = await base.SendAsync(request, cancellationToken);
                var policy = response.Headers.CacheControl;
                observations.Add(new CacheObservation(request.RequestUri.AbsoluteUri, (int)response.StatusCode,
                    policy?.ToString(), response.Headers.Age?.ToString(), response.Headers.ETag?.ToString()));
                if (requireImmutable && response.IsSuccessStatusCode &&
                    (policy == null || !policy.Public || policy.Private || policy.NoCache || policy.NoStore ||
                    (policy.SharedMaxAge ?? policy.MaxAge ?? TimeSpan.Zero) <= TimeSpan.Zero ||
                    !policy.Extensions.Any(directive =>
                        directive.Name.Equals("immutable", StringComparison.OrdinalIgnoreCase) && directive.Value == null)))
                {
                    response.Dispose();
                    throw new InvalidDataException("The versioned content response lacks a public, immutable cache policy: " + request.RequestUri.AbsolutePath);
                }
                return response;
            }
        }

        private static RSA ReadKey(string path)
        {
            var key = RSA.Create();
            try
            {
                key.ImportFromPem(File.ReadAllText(path));
                if (key.KeySize < 2048) throw new CryptographicException("Use an RSA key of at least 2048 bits.");
                return key;
            }
            catch { key.Dispose(); throw; }
        }

        private static string NormalizePath(string path)
        {
            string fullPath = Path.GetFullPath(path);
            return fullPath.Length == Path.GetPathRoot(fullPath).Length ? fullPath
                : fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool ContainsPath(string directory, string path)
        {
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(directory, path, comparison)) return true;
            string prefix = directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? directory : directory + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, comparison);
        }

        private static async Task ServeAsync(TcpListener listener, string root, Action served, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(token);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                var line = await reader.ReadLineAsync(token);
                if (line == null) continue;
                var request = line.Split(' ');
                string header;
                int headerBytes = line.Length;
                do
                {
                    header = await reader.ReadLineAsync(token);
                    headerBytes += header?.Length ?? 0;
                    if (headerBytes > 16384) throw new InvalidDataException("HTTP acceptance request is too large.");
                } while (!string.IsNullOrEmpty(header));
                string relative = request.Length == 3 ? Uri.UnescapeDataString(request[1].TrimStart('/')) : "";
                string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
                if (request.Length != 3 || request[0] != "GET" ||
                    !ContainsPath(root, path) ||
                    !File.Exists(path))
                {
                    var rejected = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(rejected, token);
                    continue;
                }
                using var input = File.OpenRead(path);
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + input.Length + "\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(response, token);
                await input.CopyToAsync(stream, token);
                served();
            }
        }
    }
}
