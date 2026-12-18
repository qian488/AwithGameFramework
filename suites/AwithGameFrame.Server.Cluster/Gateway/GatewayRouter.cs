using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Server.Cluster.Topology;

namespace AwithGameFrame.Server.Cluster.Gateway
{
    /// <summary>Standardized status codes returned by <see cref="GatewayRouter"/>.</summary>
    public enum GatewayStatusCode
    {
        /// <summary>Request succeeded.</summary>
        Ok = 200,

        /// <summary>Request was malformed.</summary>
        BadRequest = 400,

        /// <summary>Authentication failed or credentials were missing.</summary>
        Unauthorized = 401,

        /// <summary>No route mapping matched the request path.</summary>
        NotFound = 404,

        /// <summary>Caller exceeded configured rate limit.</summary>
        TooManyRequests = 429,

        /// <summary>Downstream handler failed unexpectedly.</summary>
        InternalError = 500,

        /// <summary>No healthy downstream node with capacity was available.</summary>
        ServiceUnavailable = 503
    }

    /// <summary>Authenticated client identity produced by <see cref="IGatewayAuthenticator"/>.</summary>
    public sealed class GatewayIdentity
    {
        /// <summary>Initializes an authenticated identity.</summary>
        public GatewayIdentity(string playerId, string sessionId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            if (string.IsNullOrWhiteSpace(sessionId))
            {
                throw new ArgumentException("Session ID is required.", nameof(sessionId));
            }

            PlayerId = playerId;
            SessionId = sessionId;
        }

        /// <summary>Gets the canonical player identifier.</summary>
        public string PlayerId { get; }

        /// <summary>Gets the active client session identifier.</summary>
        public string SessionId { get; }
    }

    /// <summary>Incoming request envelope processed by <see cref="GatewayRouter"/>.</summary>
    public sealed class GatewayRequest
    {
        /// <summary>Initializes a new gateway request envelope.</summary>
        public GatewayRequest(string requestId, string route, string authToken, string payload = "", string clientKey = null)
        {
            if (string.IsNullOrWhiteSpace(requestId))
            {
                throw new ArgumentException("Request ID is required.", nameof(requestId));
            }

            if (string.IsNullOrWhiteSpace(route))
            {
                throw new ArgumentException("Route is required.", nameof(route));
            }

            RequestId = requestId;
            Route = route;
            AuthToken = authToken ?? string.Empty;
            Payload = payload ?? string.Empty;
            ClientKey = clientKey;
        }

        /// <summary>Gets the caller-assigned request correlation ID.</summary>
        public string RequestId { get; }

        /// <summary>Gets the logical route path (for example, <c>/logic/match/create</c>).</summary>
        public string Route { get; }

        /// <summary>Gets the bearer/session authentication token.</summary>
        public string AuthToken { get; }

        /// <summary>Gets the serialized request payload.</summary>
        public string Payload { get; }

        /// <summary>Gets an optional client network key (such as remote IP) for secondary rate limiting.</summary>
        public string ClientKey { get; }
    }

    /// <summary>Response envelope returned by <see cref="GatewayRouter"/>.</summary>
    public sealed class GatewayResponse
    {
        /// <summary>Initializes a gateway response.</summary>
        public GatewayResponse(GatewayStatusCode statusCode, string payload = "", string targetNodeId = null, string errorMessage = null)
        {
            StatusCode = statusCode;
            Payload = payload ?? string.Empty;
            TargetNodeId = targetNodeId;
            ErrorMessage = errorMessage;
        }

        /// <summary>Gets the response status code.</summary>
        public GatewayStatusCode StatusCode { get; }

        /// <summary>Gets the serialized response payload.</summary>
        public string Payload { get; }

        /// <summary>Gets the downstream node ID that handled the request, if routed.</summary>
        public string TargetNodeId { get; }

        /// <summary>Gets an optional error diagnostic message.</summary>
        public string ErrorMessage { get; }

        /// <summary>Gets a value indicating whether <see cref="StatusCode"/> is <see cref="GatewayStatusCode.Ok"/>.</summary>
        public bool IsSuccess => StatusCode == GatewayStatusCode.Ok;
    }

    /// <summary>Authenticates gateway tokens into canonical <see cref="GatewayIdentity"/> instances.</summary>
    public interface IGatewayAuthenticator
    {
        /// <summary>Validates <paramref name="authToken"/> and returns the identity, or <c>null</c> if invalid.</summary>
        Task<GatewayIdentity> AuthenticateAsync(string authToken, CancellationToken cancellationToken = default);
    }

    /// <summary>Per-key rate limiter protecting gateway ingress and downstream services.</summary>
    public interface IRateLimiter
    {
        /// <summary>Attempts to consume <paramref name="cost"/> tokens for <paramref name="key"/> at <paramref name="utcNow"/>.</summary>
        bool TryAcquire(string key, DateTimeOffset utcNow, int cost = 1);
    }

    /// <summary>Invokes a selected downstream cluster node (HTTP/gRPC/YARP/in-process adapter).</summary>
    public interface IClusterNodeInvoker
    {
        /// <summary>Forwards an authenticated request to <paramref name="targetNode"/>.</summary>
        Task<GatewayResponse> InvokeAsync(
            ClusterNodeDescriptor targetNode,
            GatewayIdentity identity,
            GatewayRequest request,
            CancellationToken cancellationToken = default);
    }

    /// <summary>Deterministic thread-safe per-key token-bucket rate limiter.</summary>
    public sealed class TokenBucketRateLimiter : IRateLimiter
    {
        private sealed class Bucket
        {
            public double Tokens;
            public DateTimeOffset LastRefillUtc;
        }

        private readonly object sync = new object();
        private readonly Dictionary<string, Bucket> buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);
        private readonly double capacity;
        private readonly double refillTokensPerSecond;

        /// <summary>Initializes a token-bucket limiter with the given burst capacity and sustained refill rate.</summary>
        public TokenBucketRateLimiter(int capacity, double refillTokensPerSecond)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");
            }

            if (refillTokensPerSecond <= 0.0 || double.IsNaN(refillTokensPerSecond) || double.IsInfinity(refillTokensPerSecond))
            {
                throw new ArgumentOutOfRangeException(nameof(refillTokensPerSecond), "Refill rate must be positive.");
            }

            this.capacity = capacity;
            this.refillTokensPerSecond = refillTokensPerSecond;
        }

        /// <inheritdoc />
        public bool TryAcquire(string key, DateTimeOffset utcNow, int cost = 1)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Rate-limit key is required.", nameof(key));
            }

            if (cost < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(cost), "Cost must be at least 1.");
            }

            DateTimeOffset now = utcNow.ToUniversalTime();
            lock (sync)
            {
                if (!buckets.TryGetValue(key, out Bucket bucket))
                {
                    bucket = new Bucket
                    {
                        Tokens = capacity,
                        LastRefillUtc = now
                    };
                    buckets.Add(key, bucket);
                }

                double elapsedSeconds = (now - bucket.LastRefillUtc).TotalSeconds;
                if (elapsedSeconds > 0.0)
                {
                    bucket.Tokens = Math.Min(capacity, bucket.Tokens + (elapsedSeconds * refillTokensPerSecond));
                    bucket.LastRefillUtc = now;
                }

                if (bucket.Tokens + 1e-9 < cost)
                {
                    return false;
                }

                bucket.Tokens = Math.Max(0.0, bucket.Tokens - cost);
                return true;
            }
        }
    }

    /// <summary>
    /// Edge gateway router enforcing authentication, per-player/client rate limiting,
    /// prefix-based role resolution, and least-loaded healthy node dispatch.
    /// </summary>
    public sealed class GatewayRouter
    {
        private readonly object routeSync = new object();
        private readonly List<KeyValuePair<string, ClusterNodeRole>> routes = new List<KeyValuePair<string, ClusterNodeRole>>();
        private readonly IClusterRegistry registry;
        private readonly IGatewayAuthenticator authenticator;
        private readonly IRateLimiter rateLimiter;
        private readonly IClusterNodeInvoker invoker;

        /// <summary>Initializes a new gateway router with its cluster registry, authenticator, rate limiter, and invoker.</summary>
        public GatewayRouter(
            IClusterRegistry registry,
            IGatewayAuthenticator authenticator,
            IRateLimiter rateLimiter,
            IClusterNodeInvoker invoker)
        {
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
            this.rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
            this.invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
        }

        /// <summary>Maps a route prefix (for example, <c>/logic/</c>) to a target <see cref="ClusterNodeRole"/>.</summary>
        public void RegisterRoute(string routePrefix, ClusterNodeRole targetRole)
        {
            if (string.IsNullOrWhiteSpace(routePrefix))
            {
                throw new ArgumentException("Route prefix is required.", nameof(routePrefix));
            }

            lock (routeSync)
            {
                routes.RemoveAll(entry => string.Equals(entry.Key, routePrefix, StringComparison.Ordinal));
                routes.Add(new KeyValuePair<string, ClusterNodeRole>(routePrefix, targetRole));
                routes.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
            }
        }

        /// <summary>Authenticates, rate-limits, and forwards <paramref name="request"/> to a healthy downstream node.</summary>
        public async Task<GatewayResponse> HandleAsync(
            GatewayRequest request,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
            {
                return new GatewayResponse(GatewayStatusCode.BadRequest, errorMessage: "Request is required.");
            }

            if (!TryResolveRole(request.Route, out ClusterNodeRole targetRole))
            {
                return new GatewayResponse(GatewayStatusCode.NotFound, errorMessage: $"No route registered for '{request.Route}'.");
            }

            GatewayIdentity identity = await authenticator.AuthenticateAsync(request.AuthToken, cancellationToken).ConfigureAwait(false);
            if (identity == null)
            {
                return new GatewayResponse(GatewayStatusCode.Unauthorized, errorMessage: "Authentication failed.");
            }

            if (!rateLimiter.TryAcquire("player:" + identity.PlayerId, utcNow))
            {
                return new GatewayResponse(GatewayStatusCode.TooManyRequests, errorMessage: "Player rate limit exceeded.");
            }

            if (!string.IsNullOrWhiteSpace(request.ClientKey) &&
                !rateLimiter.TryAcquire("client:" + request.ClientKey, utcNow))
            {
                return new GatewayResponse(GatewayStatusCode.TooManyRequests, errorMessage: "Client rate limit exceeded.");
            }

            ClusterNodeDescriptor targetNode = await registry.SelectLeastLoadedAsync(targetRole, utcNow, cancellationToken).ConfigureAwait(false);
            if (targetNode == null)
            {
                return new GatewayResponse(GatewayStatusCode.ServiceUnavailable, errorMessage: $"No healthy node available for role {targetRole}.");
            }

            return await invoker.InvokeAsync(targetNode, identity, request, cancellationToken).ConfigureAwait(false);
        }

        private bool TryResolveRole(string route, out ClusterNodeRole role)
        {
            lock (routeSync)
            {
                for (int i = 0; i < routes.Count; i++)
                {
                    if (route.StartsWith(routes[i].Key, StringComparison.Ordinal))
                    {
                        role = routes[i].Value;
                        return true;
                    }
                }
            }

            role = default;
            return false;
        }
    }
}
