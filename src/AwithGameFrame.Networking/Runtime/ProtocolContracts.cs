using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>Classifies transport, lifecycle, and serialization failures for protocol requests.</summary>
    public enum NetworkFailure
    {
        /// <summary>No transport or protocol failure occurred.</summary>
        None,
        /// <summary>The request exceeded its configured timeout.</summary>
        Timeout,
        /// <summary>The request was cancelled via the caller's cancellation token.</summary>
        CallerCancelled,
        /// <summary>The request was invalidated because a new session began.</summary>
        SessionChanged,
        /// <summary>The request could not complete because the client was disposed.</summary>
        ClientDisposed,
        /// <summary>A transport or I/O failure prevented receiving a response.</summary>
        NetworkError,
        /// <summary>The server returned a non-2xx HTTP status code.</summary>
        HttpError,
        /// <summary>Encoding the request payload failed.</summary>
        EncodingError,
        /// <summary>The response was missing or could not be decoded into a protocol envelope.</summary>
        InvalidResponse
    }

    /// <summary>Transport and business outcomes are independent. Data is delivered only for business status zero.</summary>
    public sealed class NetworkResult<T>
    {
        /// <summary>Gets the transport or protocol failure category, or <see cref="NetworkFailure.None"/> when a response envelope was decoded.</summary>
        public NetworkFailure Failure { get; }
        /// <summary>Gets the HTTP status code when an HTTP response was received.</summary>
        public int? HttpStatusCode { get; }
        /// <summary>Gets the business status code from the decoded envelope, where zero indicates business success.</summary>
        public int? BusinessStatus { get; }
        /// <summary>Gets the error or business status message, if any.</summary>
        public string Message { get; }
        /// <summary>Gets the decoded response payload when <see cref="BusinessStatus"/> is zero, or the default value otherwise.</summary>
        public T Data { get; }
        /// <summary>Gets the session epoch under which the request was initiated.</summary>
        public long SessionEpoch { get; }
        /// <summary>Gets a value indicating whether the call had no transport failure and returned business status zero.</summary>
        public bool IsSuccess => Failure == NetworkFailure.None && BusinessStatus == 0;

        internal NetworkResult(NetworkFailure failure, long sessionEpoch, int? httpStatusCode = null,
            int? businessStatus = null, string message = null, T data = default)
        {
            Failure = failure;
            SessionEpoch = sessionEpoch;
            HttpStatusCode = httpStatusCode;
            BusinessStatus = businessStatus;
            Message = message;
            Data = data;
        }
    }

    /// <summary>Describes a typed HTTP protocol endpoint with its method, relative route, and body semantics.</summary>
    public sealed class ProtocolEndpoint<TRequest, TResponse>
    {
        /// <summary>Gets the HTTP method for this endpoint.</summary>
        public HttpMethod Method { get; }
        /// <summary>Gets the validated relative route path without a fragment.</summary>
        public string RelativePath { get; }
        /// <summary>Gets a value indicating whether requests to this endpoint encode and send a request body.</summary>
        public bool HasRequestBody { get; }

        /// <summary>Initializes a new <see cref="ProtocolEndpoint{TRequest, TResponse}"/> with the specified method and relative route.</summary>
        public ProtocolEndpoint(HttpMethod method, string relativePath, bool hasRequestBody = true)
        {
            Method = method ?? throw new ArgumentNullException(nameof(method));
            if (string.IsNullOrWhiteSpace(relativePath) || !Uri.TryCreate(relativePath, UriKind.Relative, out _) ||
                relativePath != relativePath.Trim() ||
                relativePath.StartsWith("//", StringComparison.Ordinal) || relativePath.Contains('\\') || relativePath.Contains('#'))
                throw new ArgumentException("A relative HTTP route without a fragment is required.", nameof(relativePath));
            RelativePath = relativePath;
            HasRequestBody = hasRequestBody;
        }
    }

    /// <summary>Marker type representing an endpoint request with no payload.</summary>
    public readonly struct EmptyRequest { }

    /// <summary>Standard response envelope carrying a business status code, optional message, and optional payload.</summary>
    [DataContract]
    public sealed class ProtocolEnvelope<T>
    {
        /// <summary>Gets or sets the business status code, where zero indicates success.</summary>
        [DataMember(Name = "status", IsRequired = true)] public int Status { get; set; }
        /// <summary>Gets or sets the optional status or error message.</summary>
        [DataMember(Name = "message", EmitDefaultValue = false)] public string Message { get; set; }
        /// <summary>Gets or sets the response payload when present.</summary>
        [DataMember(Name = "data", EmitDefaultValue = false)] public T Data { get; set; }
    }

    /// <summary>Encodes protocol requests and decodes protocol response envelopes.</summary>
    public interface IProtocolCodec
    {
        /// <summary>Gets the HTTP Content-Type header value for encoded request bodies.</summary>
        string ContentType { get; }
        /// <summary>Serializes a request object into wire bytes.</summary>
        byte[] Encode<T>(T request);
        /// <summary>Deserializes response wire bytes into a <see cref="ProtocolEnvelope{T}"/>.</summary>
        ProtocolEnvelope<T> Decode<T>(byte[] response);
    }

    /// <summary>Optional BCL JSON codec. DTOs should explicitly declare DataContract/DataMember wire names.</summary>
    public sealed class DataContractJsonProtocolCodec : IProtocolCodec
    {
        /// <summary>Gets the UTF-8 JSON media type header value.</summary>
        public string ContentType => "application/json; charset=utf-8";

        /// <summary>Serializes the request to UTF-8 JSON bytes using <see cref="DataContractJsonSerializer"/>.</summary>
        public byte[] Encode<T>(T request)
        {
            using (var output = new MemoryStream())
            {
                CreateSerializer(typeof(T)).WriteObject(output, request);
                return output.ToArray();
            }
        }

        /// <summary>Deserializes UTF-8 JSON bytes into a <see cref="ProtocolEnvelope{T}"/> using <see cref="DataContractJsonSerializer"/>.</summary>
        public ProtocolEnvelope<T> Decode<T>(byte[] response)
        {
            if (response == null || response.Length == 0) throw new SerializationException("The response body is empty.");
            using (var input = new MemoryStream(response, writable: false))
                return (ProtocolEnvelope<T>)CreateSerializer(typeof(ProtocolEnvelope<T>)).ReadObject(input);
        }

        private static DataContractJsonSerializer CreateSerializer(Type type) =>
            new DataContractJsonSerializer(type, new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
    }

    /// <summary>Session-aware client interface for sending typed single-attempt protocol requests.</summary>
    public interface IProtocolClient
    {
        /// <summary>Gets the current monotonic session epoch.</summary>
        long SessionEpoch { get; }
        /// <summary>Starts a new session with the given headers and invalidates any in-flight calls from earlier epochs.</summary>
        long BeginSession(IReadOnlyDictionary<string, string> headers = null);
        /// <summary>Returns whether the specified session epoch is still active.</summary>
        bool IsCurrentEpoch(long sessionEpoch);
        /// <summary>Sends a single-attempt request to the specified endpoint and returns its transport and business outcome.</summary>
        Task<NetworkResult<TResponse>> SendAsync<TRequest, TResponse>(ProtocolEndpoint<TRequest, TResponse> endpoint,
            TRequest request, TimeSpan? timeout = null, CancellationToken cancellationToken = default);
    }
}
