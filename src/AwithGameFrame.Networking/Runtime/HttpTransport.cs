using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>An HTTP request snapshot. Transport implementations must not retry it implicitly.</summary>
    public sealed class TransportRequest
    {
        /// <summary>Gets the absolute HTTP or HTTPS target URI.</summary>
        public Uri Uri { get; }
        /// <summary>Gets the HTTP method used for the request.</summary>
        public HttpMethod Method { get; }
        /// <summary>Gets the cloned request body bytes, or <c>null</c> when no body is sent.</summary>
        public byte[] Body { get; }
        /// <summary>Gets the MIME content type of <see cref="Body"/>, or <c>null</c> if unspecified.</summary>
        public string ContentType { get; }
        /// <summary>Gets the case-insensitive read-only snapshot of request headers.</summary>
        public IReadOnlyDictionary<string, string> Headers { get; }

        /// <summary>Initializes a new immutable <see cref="TransportRequest"/> snapshot.</summary>
        public TransportRequest(Uri uri, HttpMethod method, byte[] body = null, string contentType = null,
            IReadOnlyDictionary<string, string> headers = null)
        {
            if (uri == null || !uri.IsAbsoluteUri || (uri.Scheme != "http" && uri.Scheme != "https"))
                throw new ArgumentException("An absolute HTTP or HTTPS URI is required.", nameof(uri));
            Uri = uri;
            Method = method ?? throw new ArgumentNullException(nameof(method));
            Body = body == null ? null : (byte[])body.Clone();
            ContentType = contentType;
            Headers = CopyHeaders(headers);
        }

        internal static IReadOnlyDictionary<string, string> CopyHeaders(IReadOnlyDictionary<string, string> headers)
        {
            var snapshot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (headers != null)
                foreach (var pair in headers)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null)
                        throw new ArgumentException("HTTP header names and values cannot be null or empty.", nameof(headers));
                    snapshot.Add(pair.Key, pair.Value);
                }
            return new ReadOnlyDictionary<string, string>(snapshot);
        }
    }

    /// <summary>Represents a buffered HTTP response returned by an <see cref="IHttpTransport"/>.</summary>
    public sealed class TransportResponse
    {
        /// <summary>Gets the HTTP status code in the range 100 to 599.</summary>
        public int StatusCode { get; }
        /// <summary>Gets the buffered response body bytes.</summary>
        public byte[] Body { get; }
        /// <summary>Gets a value indicating whether <see cref="StatusCode"/> is in the 2xx success range.</summary>
        public bool IsSuccessStatusCode => StatusCode >= 200 && StatusCode <= 299;

        /// <summary>Initializes a new <see cref="TransportResponse"/> with the specified status code and body.</summary>
        public TransportResponse(int statusCode, byte[] body)
        {
            if (statusCode < 100 || statusCode > 599) throw new ArgumentOutOfRangeException(nameof(statusCode));
            StatusCode = statusCode;
            Body = body ?? Array.Empty<byte>();
        }
    }

    /// <summary>Abstraction for sending single-attempt HTTP requests.</summary>
    public interface IHttpTransport
    {
        /// <summary>Send once. Cancellation interrupts waiting; it does not prove that a server operation was undone.</summary>
        Task<TransportResponse> SendAsync(TransportRequest request, CancellationToken cancellationToken);
    }

    /// <summary>Owns its HttpClient. Inject a handler for platform integration or deterministic HTTP tests.</summary>
    public sealed class HttpClientTransport : IHttpTransport, IDisposable
    {
        /// <summary>Default maximum buffered response body size in bytes (16 MiB).</summary>
        public const int DefaultMaxResponseBodyBytes = 16 * 1024 * 1024;

        private readonly HttpClient client;

        /// <summary>Maximum buffered response body size in bytes, including bodies of unsuccessful responses.</summary>
        public int MaxResponseBodyBytes { get; }

        /// <summary>Initializes a new <see cref="HttpClientTransport"/> with the default response size limit and redirects disabled.</summary>
        public HttpClientTransport() : this(DefaultMaxResponseBodyBytes) { }

        /// <summary>Initializes a new <see cref="HttpClientTransport"/> with the specified response size limit and redirects disabled.</summary>
        public HttpClientTransport(int maxResponseBodyBytes)
            : this(new HttpClientHandler { AllowAutoRedirect = false }, maxResponseBodyBytes) { }

        /// <summary>Initializes a new <see cref="HttpClientTransport"/> using the provided handler and the default response size limit.</summary>
        public HttpClientTransport(HttpMessageHandler handler, bool disposeHandler = true)
            : this(handler, DefaultMaxResponseBodyBytes, disposeHandler) { }

        /// <summary>Initializes a new <see cref="HttpClientTransport"/> using the provided handler and response size limit.</summary>
        /// <param name="handler">The HTTP message handler used to send requests.</param>
        /// <param name="maxResponseBodyBytes">Nonnegative response limit. Zero permits only empty bodies.</param>
        /// <param name="disposeHandler">True to dispose <paramref name="handler"/> when this transport is disposed.</param>
        public HttpClientTransport(HttpMessageHandler handler, int maxResponseBodyBytes, bool disposeHandler = true)
        {
            if (maxResponseBodyBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxResponseBodyBytes));
            MaxResponseBodyBytes = maxResponseBodyBytes;
            client = new HttpClient(handler ?? throw new ArgumentNullException(nameof(handler)), disposeHandler);
            // ProtocolClient owns the timeout so its cause cannot be confused with caller cancellation.
            client.Timeout = Timeout.InfiniteTimeSpan;
        }

        /// <summary>Sends a single HTTP request and buffers the response up to <see cref="MaxResponseBodyBytes"/>.</summary>
        public async Task<TransportResponse> SendAsync(TransportRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();
            using (var message = new HttpRequestMessage(request.Method, request.Uri))
            {
                if (request.Body != null)
                {
                    message.Content = new ByteArrayContent(request.Body);
                    if (request.ContentType != null) message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType);
                }
                foreach (var header in request.Headers) message.Headers.Add(header.Key, header.Value);
                using (var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (response.Content == null) return new TransportResponse((int)response.StatusCode, Array.Empty<byte>());
                    if (response.Content.Headers.ContentLength > MaxResponseBodyBytes) throw ResponseTooLarge();
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new MemoryStream())
                    {
                        var buffer = new byte[Math.Min(MaxResponseBodyBytes, 81919) + 1];
                        while (true)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            // Read at most one byte beyond the limit, even if Content-Length is absent or false.
                            var count = (int)Math.Min(buffer.Length, (long)MaxResponseBodyBytes - output.Length + 1);
                            var read = await input.ReadAsync(buffer, 0, count, cancellationToken).ConfigureAwait(false);
                            cancellationToken.ThrowIfCancellationRequested();
                            if (read == 0) break;
                            if (read > MaxResponseBodyBytes - output.Length) throw ResponseTooLarge();
                            output.Write(buffer, 0, read);
                        }
                        return new TransportResponse((int)response.StatusCode, output.ToArray());
                    }
                }
            }
        }

        private HttpRequestException ResponseTooLarge() =>
            new HttpRequestException($"The HTTP response body exceeds the configured limit of {MaxResponseBodyBytes} bytes.");

        /// <summary>Disposes the underlying <see cref="HttpClient"/>.</summary>
        public void Dispose() => client.Dispose();
    }
}
