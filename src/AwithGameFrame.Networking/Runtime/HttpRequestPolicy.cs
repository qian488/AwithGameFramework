using System;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>Categorizes how the client UI and scheduling layer treat an HTTP protocol call.</summary>
    public enum HttpRequestPriority
    {
        /// <summary>User-facing call that toggles foreground busy state while in flight.</summary>
        Foreground,
        /// <summary>Call whose loading indicators and error presentation are managed directly by the caller.</summary>
        CallerHandled,
        /// <summary>Silent background sync call that should not block user interaction.</summary>
        Background,
        /// <summary>Lightweight health or availability probe.</summary>
        Probe
    }

    /// <summary>Controls whether protocol calls execute concurrently or in strict FIFO order.</summary>
    public enum HttpDispatchMode
    {
        /// <summary>Allow the request to execute concurrently with other in-flight requests.</summary>
        Concurrent,
        /// <summary>Serialize the request through the dispatcher's FIFO queue.</summary>
        Sequential
    }

    /// <summary>Immutable per-call options combining priority, dispatch ordering, and optional timeout override.</summary>
    public sealed class HttpCallOptions
    {
        /// <summary>Gets a default concurrent foreground request option.</summary>
        public static HttpCallOptions Foreground { get; } = new HttpCallOptions(HttpRequestPriority.Foreground, HttpDispatchMode.Concurrent);

        /// <summary>Gets a sequential FIFO foreground request option.</summary>
        public static HttpCallOptions SequentialForeground { get; } = new HttpCallOptions(HttpRequestPriority.Foreground, HttpDispatchMode.Sequential);

        /// <summary>Gets a default concurrent caller-handled request option.</summary>
        public static HttpCallOptions CallerHandled { get; } = new HttpCallOptions(HttpRequestPriority.CallerHandled, HttpDispatchMode.Concurrent);

        /// <summary>Gets a default concurrent background request option.</summary>
        public static HttpCallOptions Background { get; } = new HttpCallOptions(HttpRequestPriority.Background, HttpDispatchMode.Concurrent);

        /// <summary>Gets a default concurrent probe request option.</summary>
        public static HttpCallOptions Probe { get; } = new HttpCallOptions(HttpRequestPriority.Probe, HttpDispatchMode.Concurrent);

        /// <summary>Gets the logical priority category for this call.</summary>
        public HttpRequestPriority Priority { get; }

        /// <summary>Gets the dispatch ordering mode for this call.</summary>
        public HttpDispatchMode DispatchMode { get; }

        /// <summary>Gets the optional per-call timeout override, or <c>null</c> to use the client default.</summary>
        public TimeSpan? Timeout { get; }

        /// <summary>Initializes a new <see cref="HttpCallOptions"/> instance.</summary>
        public HttpCallOptions(
            HttpRequestPriority priority = HttpRequestPriority.CallerHandled,
            HttpDispatchMode dispatchMode = HttpDispatchMode.Concurrent,
            TimeSpan? timeout = null)
        {
            if (timeout.HasValue && timeout.Value != System.Threading.Timeout.InfiniteTimeSpan && timeout.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive or Timeout.InfiniteTimeSpan.");
            }

            Priority = priority;
            DispatchMode = dispatchMode;
            Timeout = timeout;
        }
    }

    /// <summary>
    /// Coordinates policy-classified HTTP protocol calls on top of <see cref="IProtocolClient"/>,
    /// providing optional FIFO serialization and reference-counted foreground busy notifications.
    /// </summary>
    public sealed class HttpRequestDispatcher : IDisposable
    {
        private readonly IProtocolClient client;
        private readonly SemaphoreSlim sequentialGate = new SemaphoreSlim(1, 1);
        private readonly object stateSync = new object();
        private int activeForegroundCount;
        private bool disposed;

        /// <summary>Raised when <see cref="IsForegroundBusy"/> transitions between <c>false</c> and <c>true</c>.</summary>
        public event Action<bool> ForegroundBusyChanged;

        /// <summary>Gets the number of foreground calls currently in flight.</summary>
        public int ActiveForegroundCount
        {
            get
            {
                lock (stateSync)
                {
                    return activeForegroundCount;
                }
            }
        }

        /// <summary>Gets a value indicating whether at least one foreground request is currently in flight.</summary>
        public bool IsForegroundBusy => ActiveForegroundCount > 0;

        /// <summary>Initializes a new dispatcher around the specified <see cref="IProtocolClient"/>.</summary>
        public HttpRequestDispatcher(IProtocolClient client)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
        }

        /// <summary>
        /// Dispatches a single-attempt protocol call according to <paramref name="options"/>.
        /// Never retries implicitly; sequential calls wait for the FIFO gate before sending.
        /// </summary>
        public async Task<NetworkResult<TResponse>> SendAsync<TRequest, TResponse>(
            ProtocolEndpoint<TRequest, TResponse> endpoint,
            TRequest request,
            HttpCallOptions options = null,
            CancellationToken cancellationToken = default)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            HttpCallOptions effective = options ?? HttpCallOptions.CallerHandled;
            bool isForeground = effective.Priority == HttpRequestPriority.Foreground;
            bool enteredGate = false;
            bool enteredForeground = false;

            if (IsDisposed())
            {
                return new NetworkResult<TResponse>(NetworkFailure.ClientDisposed, client.SessionEpoch);
            }

            if (isForeground)
            {
                EnterForeground();
                enteredForeground = true;
            }

            try
            {
                if (effective.DispatchMode == HttpDispatchMode.Sequential)
                {
                    try
                    {
                        await sequentialGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                        enteredGate = true;
                    }
                    catch (OperationCanceledException)
                    {
                        return new NetworkResult<TResponse>(NetworkFailure.CallerCancelled, client.SessionEpoch);
                    }
                    catch (ObjectDisposedException)
                    {
                        return new NetworkResult<TResponse>(NetworkFailure.ClientDisposed, client.SessionEpoch);
                    }
                }

                if (IsDisposed())
                {
                    return new NetworkResult<TResponse>(NetworkFailure.ClientDisposed, client.SessionEpoch);
                }

                return await client.SendAsync(endpoint, request, effective.Timeout, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (enteredGate)
                {
                    try
                    {
                        sequentialGate.Release();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }

                if (enteredForeground)
                {
                    ExitForeground();
                }
            }
        }

        /// <summary>Marks this dispatcher disposed and releases its internal FIFO semaphore.</summary>
        public void Dispose()
        {
            lock (stateSync)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
            }

            sequentialGate.Dispose();
        }

        private bool IsDisposed()
        {
            lock (stateSync)
            {
                return disposed;
            }
        }

        private void EnterForeground()
        {
            bool becameBusy;
            lock (stateSync)
            {
                activeForegroundCount++;
                becameBusy = activeForegroundCount == 1;
            }

            if (becameBusy)
            {
                NotifyForegroundBusy(true);
            }
        }

        private void ExitForeground()
        {
            bool becameIdle;
            lock (stateSync)
            {
                if (activeForegroundCount > 0)
                {
                    activeForegroundCount--;
                }

                becameIdle = activeForegroundCount == 0;
            }

            if (becameIdle)
            {
                NotifyForegroundBusy(false);
            }
        }

        private void NotifyForegroundBusy(bool busy)
        {
            Action<bool> listeners = ForegroundBusyChanged;
            if (listeners == null)
            {
                return;
            }

            foreach (Action<bool> listener in listeners.GetInvocationList())
            {
                listener(busy);
            }
        }
    }
}
