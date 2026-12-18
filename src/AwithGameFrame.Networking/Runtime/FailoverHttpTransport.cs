using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>
    /// Decorator over <see cref="IHttpTransport"/> that routes single-attempt requests across ordered primary and backup base URIs
    /// with failure-threshold circuit breaking and cooldown recovery. Never implicitly retries a sent request.
    /// </summary>
    public sealed class FailoverHttpTransport : IHttpTransport
    {
        private sealed class EndpointState
        {
            public EndpointState(Uri baseUri)
            {
                BaseUri = baseUri;
            }

            public Uri BaseUri { get; }
            public int ConsecutiveFailures { get; set; }
            public DateTimeOffset? CooldownUntilUtc { get; set; }
        }

        private readonly IHttpTransport inner;
        private readonly EndpointState[] states;
        private readonly ReadOnlyCollection<Uri> endpoints;
        private readonly int failureThreshold;
        private readonly TimeSpan cooldown;
        private readonly bool failoverOnServerErrors;
        private readonly Func<DateTimeOffset> utcNow;
        private readonly object sync = new object();
        private int activeIndex;

        /// <summary>Gets the ordered base URIs configured for primary and backup routing.</summary>
        public IReadOnlyList<Uri> Endpoints => endpoints;

        /// <summary>Gets the index of the currently active endpoint in <see cref="Endpoints"/>.</summary>
        public int ActiveEndpointIndex
        {
            get
            {
                lock (sync)
                {
                    return activeIndex;
                }
            }
        }

        /// <summary>Gets the currently active base URI.</summary>
        public Uri ActiveBaseUri
        {
            get
            {
                lock (sync)
                {
                    return states[activeIndex].BaseUri;
                }
            }
        }

        /// <summary>Initializes a new <see cref="FailoverHttpTransport"/> wrapping <paramref name="inner"/>.</summary>
        public FailoverHttpTransport(
            IHttpTransport inner,
            IReadOnlyList<Uri> baseUris,
            int failureThreshold = 2,
            TimeSpan? cooldown = null,
            bool failoverOnServerErrors = true,
            Func<DateTimeOffset> utcNow = null)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            if (baseUris == null || baseUris.Count == 0)
            {
                throw new ArgumentException("At least one HTTP(S) base URI is required.", nameof(baseUris));
            }

            if (failureThreshold < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(failureThreshold), "Failure threshold must be at least 1.");
            }

            TimeSpan resolvedCooldown = cooldown ?? TimeSpan.FromSeconds(30);
            if (resolvedCooldown < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(cooldown), "Cooldown cannot be negative.");
            }

            var normalized = new List<Uri>(baseUris.Count);
            states = new EndpointState[baseUris.Count];
            for (int i = 0; i < baseUris.Count; i++)
            {
                Uri normalizedUri = NormalizeBaseUri(baseUris[i], nameof(baseUris));
                normalized.Add(normalizedUri);
                states[i] = new EndpointState(normalizedUri);
            }

            endpoints = new ReadOnlyCollection<Uri>(normalized);
            this.failureThreshold = failureThreshold;
            this.cooldown = resolvedCooldown;
            this.failoverOnServerErrors = failoverOnServerErrors;
            this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        }

        /// <summary>
        /// Routes the request to the currently selected healthy endpoint and executes exactly one transport attempt.
        /// Updates circuit-breaker health state based on the single attempt's outcome.
        /// </summary>
        public async Task<TransportResponse> SendAsync(TransportRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            cancellationToken.ThrowIfCancellationRequested();
            int selectedIndex = SelectEndpointIndex();
            Uri targetBase = states[selectedIndex].BaseUri;
            TransportRequest routed = RewriteRequest(request, states[0].BaseUri, targetBase);

            try
            {
                TransportResponse response = await inner.SendAsync(routed, cancellationToken).ConfigureAwait(false);
                if (response == null)
                {
                    RecordEndpointFailure(selectedIndex);
                    return null;
                }

                if (failoverOnServerErrors && response.StatusCode >= 500)
                {
                    RecordEndpointFailure(selectedIndex);
                }
                else
                {
                    RecordEndpointSuccess(selectedIndex);
                }

                return response;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error) when (error is HttpRequestException || error is IOException || error is TimeoutException)
            {
                RecordEndpointFailure(selectedIndex);
                throw;
            }
        }

        /// <summary>Resets all endpoint failure counters and cooldowns and selects the primary endpoint (index 0).</summary>
        public void ResetToPrimary()
        {
            lock (sync)
            {
                for (int i = 0; i < states.Length; i++)
                {
                    states[i].ConsecutiveFailures = 0;
                    states[i].CooldownUntilUtc = null;
                }

                activeIndex = 0;
            }
        }

        private int SelectEndpointIndex()
        {
            DateTimeOffset now = utcNow();
            lock (sync)
            {
                if (states.Length == 1)
                {
                    return 0;
                }

                // Prefer recovering back to primary once its cooldown window has elapsed.
                if (activeIndex != 0 && !IsInCooldown(states[0], now))
                {
                    return 0;
                }

                if (!IsInCooldown(states[activeIndex], now))
                {
                    return activeIndex;
                }

                for (int offset = 1; offset < states.Length; offset++)
                {
                    int candidate = (activeIndex + offset) % states.Length;
                    if (!IsInCooldown(states[candidate], now))
                    {
                        activeIndex = candidate;
                        return candidate;
                    }
                }

                // All endpoints are in cooldown; keep routing to the active endpoint without dropping calls.
                return activeIndex;
            }
        }

        private void RecordEndpointSuccess(int index)
        {
            lock (sync)
            {
                states[index].ConsecutiveFailures = 0;
                states[index].CooldownUntilUtc = null;
                activeIndex = index;
            }
        }

        private void RecordEndpointFailure(int index)
        {
            DateTimeOffset now = utcNow();
            lock (sync)
            {
                EndpointState state = states[index];
                state.ConsecutiveFailures++;
                if (state.ConsecutiveFailures < failureThreshold)
                {
                    return;
                }

                state.CooldownUntilUtc = now + cooldown;
                if (states.Length <= 1)
                {
                    return;
                }

                for (int offset = 1; offset < states.Length; offset++)
                {
                    int candidate = (index + offset) % states.Length;
                    if (!IsInCooldown(states[candidate], now))
                    {
                        activeIndex = candidate;
                        return;
                    }
                }

                activeIndex = (index + 1) % states.Length;
            }
        }

        private static bool IsInCooldown(EndpointState state, DateTimeOffset now)
        {
            return state.CooldownUntilUtc.HasValue && now < state.CooldownUntilUtc.Value;
        }

        private static TransportRequest RewriteRequest(TransportRequest request, Uri primaryBase, Uri targetBase)
        {
            if (Uri.Compare(primaryBase, targetBase, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0)
            {
                return request;
            }

            string relativeWithQuery = ExtractRelativePathAndQuery(request.Uri, primaryBase);
            var rewrittenUri = new Uri(targetBase, relativeWithQuery);
            return new TransportRequest(rewrittenUri, request.Method, request.Body, request.ContentType, request.Headers);
        }

        private static string ExtractRelativePathAndQuery(Uri requestUri, Uri primaryBase)
        {
            string primaryPath = primaryBase.AbsolutePath;
            string requestPath = requestUri.AbsolutePath;
            string relativePath;

            if (requestPath.StartsWith(primaryPath, StringComparison.OrdinalIgnoreCase))
            {
                relativePath = requestPath.Substring(primaryPath.Length);
            }
            else
            {
                relativePath = requestPath.TrimStart('/');
            }

            return relativePath + requestUri.Query;
        }

        private static Uri NormalizeBaseUri(Uri uri, string paramName)
        {
            if (uri == null || !uri.IsAbsoluteUri || (uri.Scheme != "http" && uri.Scheme != "https") ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new ArgumentException("Each failover endpoint must be an absolute HTTP or HTTPS base URI without query or fragment.", paramName);
            }

            string absolute = uri.AbsoluteUri;
            return absolute.EndsWith('/') ? uri : new Uri(absolute + "/", UriKind.Absolute);
        }
    }
}
