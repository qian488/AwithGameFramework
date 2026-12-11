using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

namespace AwithGameFrame.Networking.Realtime
{
    /// <summary>
    /// Coordinates periodic durable submission attempts over a <see cref="RealtimeClient"/> with sequenced push recovery
    /// and clean session restart/disposal lifecycle management.
    /// </summary>
    public sealed class DurableSubmissionSync : IAsyncDisposable
    {
        private readonly RealtimeClient client;
        private readonly Func<long> getCursor;
        private readonly Func<CancellationToken, Task<byte[]>> tryBuildNextSubmissionAsync;
        private readonly Func<RealtimePush, CancellationToken, Task> applyReceiptAsync;
        private readonly IReadOnlyDictionary<string, string> headers;
        private readonly bool ownsClient;
        private readonly IDisposable ownedResource;
        private readonly SemaphoreSlim exchangeGate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private Task session;
        private int disposed;

        /// <summary>
        /// Initializes a new coordinator that drives <paramref name="client"/> sessions and submits pending payloads.
        /// </summary>
        /// <param name="client">The realtime client used to maintain the session and send submissions.</param>
        /// <param name="getCursor">Returns the latest durable sequence cursor used when starting a session.</param>
        /// <param name="tryBuildNextSubmissionAsync">Builds the next pending payload bytes, or returns null when nothing is pending.</param>
        /// <param name="applyReceiptAsync">Applies an ordered receipt push returned by the server.</param>
        /// <param name="headers">Optional session headers forwarded to <see cref="RealtimeClient.RunSessionAsync"/>.</param>
        /// <param name="ownsClient">True to dispose <paramref name="client"/> when this coordinator is disposed.</param>
        /// <param name="ownedResource">Optional auxiliary resource (such as an <see cref="System.Net.Http.HttpClient"/>) disposed on shutdown.</param>
        public DurableSubmissionSync(
            RealtimeClient client,
            Func<long> getCursor,
            Func<CancellationToken, Task<byte[]>> tryBuildNextSubmissionAsync,
            Func<RealtimePush, CancellationToken, Task> applyReceiptAsync,
            IReadOnlyDictionary<string, string> headers = null,
            bool ownsClient = true,
            IDisposable ownedResource = null)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            this.getCursor = getCursor ?? throw new ArgumentNullException(nameof(getCursor));
            this.tryBuildNextSubmissionAsync = tryBuildNextSubmissionAsync ?? throw new ArgumentNullException(nameof(tryBuildNextSubmissionAsync));
            this.applyReceiptAsync = applyReceiptAsync ?? throw new ArgumentNullException(nameof(applyReceiptAsync));
            this.headers = headers;
            this.ownsClient = ownsClient;
            this.ownedResource = ownedResource;
        }

        /// <summary>Gets whether the underlying realtime connection is currently active and ready to send.</summary>
        public bool IsConnected => Volatile.Read(ref disposed) == 0 && client.IsConnected;

        /// <summary>Gets the latest applied push sequence observed by the underlying realtime client.</summary>
        public long LastAppliedSequence => client.LastAppliedSequence;

        /// <summary>
        /// Ensures a realtime session is active (surfacing any prior session failure once) and sends the next pending payload if connected.
        /// </summary>
        /// <param name="cancellationToken">Cancels waiting on the current exchange attempt without disposing the coordinator.</param>
        public async Task ExchangeAsync(CancellationToken cancellationToken = default)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken))
            {
                await exchangeGate.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(DurableSubmissionSync));
                    if (session == null || session.IsCompleted)
                    {
                        if (session != null)
                        {
                            var completed = session;
                            session = null;
                            await completed.ConfigureAwait(false);
                        }

                        long cursor = getCursor();
                        if (cursor < 0) throw new InvalidOperationException("Durable submission cursor cannot be negative.");
                        session = client.RunSessionAsync(cursor, applyReceiptAsync, headers, lifetime.Token);
                    }

                    if (!client.IsConnected) return;
                    byte[] payload = await tryBuildNextSubmissionAsync(linked.Token).ConfigureAwait(false);
                    if (payload == null) return;
                    await client.SendAsync(payload, linked.Token).ConfigureAwait(false);
                }
                finally
                {
                    exchangeGate.Release();
                }
            }
        }

        /// <summary>
        /// Marshals an asynchronous receipt commit onto <paramref name="dispatcher"/> when provided, or executes it directly otherwise.
        /// </summary>
        /// <param name="dispatcher">Optional host main-thread dispatcher; pass null to invoke directly.</param>
        /// <param name="operation">The asynchronous commit operation to run on the host thread.</param>
        /// <param name="cancellationToken">Cancellation token observed before and during marshaling.</param>
        public static async Task InvokeOnDispatcherAsync(
            MainThreadDispatcher dispatcher,
            Func<Task> operation,
            CancellationToken cancellationToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (dispatcher == null || dispatcher.CheckAccess)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Task direct = operation();
                if (direct != null) await direct.ConfigureAwait(false);
                return;
            }

            Task commit = null;
            await dispatcher.InvokeAsync(() => commit = operation(), cancellationToken).ConfigureAwait(false);
            if (commit != null) await commit.ConfigureAwait(false);
        }

        /// <summary>Cancels active sync operations, awaits session teardown, and disposes owned resources.</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            lifetime.Cancel();
            try
            {
                if (ownsClient)
                {
                    await client.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    await client.StopAsync().ConfigureAwait(false);
                }

                if (session != null)
                {
                    try { await session.ConfigureAwait(false); }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                    catch (RealtimeDisconnectedException) { }
                }
            }
            finally
            {
                ownedResource?.Dispose();
                exchangeGate.Dispose();
                lifetime.Dispose();
                GC.SuppressFinalize(this);
            }
        }
    }
}
