using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>Represents a single server push item fetched over HTTP with a monotonic server-assigned identifier.</summary>
    public sealed class HttpPushMessage
    {
        private readonly byte[] payload;

        /// <summary>Gets the strictly positive monotonic message identifier assigned by the server.</summary>
        public long Id { get; }

        /// <summary>Gets the application-defined push message type identifier.</summary>
        public string Type { get; }

        /// <summary>Gets a defensive copy of the raw payload bytes.</summary>
        public byte[] GetPayloadCopy() => payload.Length == 0 ? Array.Empty<byte>() : (byte[])payload.Clone();

        /// <summary>Gets the byte length of the push payload.</summary>
        public int PayloadLength => payload.Length;

        /// <summary>Initializes a new <see cref="HttpPushMessage"/>.</summary>
        public HttpPushMessage(long id, string type, byte[] payload = null)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id), "Push message ID must be positive.");
            }

            if (string.IsNullOrWhiteSpace(type))
            {
                throw new ArgumentException("Push message type cannot be empty.", nameof(type));
            }

            Id = id;
            Type = type;
            this.payload = payload == null || payload.Length == 0 ? Array.Empty<byte>() : (byte[])payload.Clone();
        }
    }

    /// <summary>Represents a single page returned by an HTTP push-pull feed.</summary>
    public sealed class HttpPushBatch
    {
        /// <summary>Gets the messages returned in this pull response.</summary>
        public IReadOnlyList<HttpPushMessage> Messages { get; }

        /// <summary>Gets the server-reported number of additional queued messages still waiting to be pulled.</summary>
        public int RemainingCount { get; }

        /// <summary>Initializes a new <see cref="HttpPushBatch"/>.</summary>
        public HttpPushBatch(IReadOnlyList<HttpPushMessage> messages, int remainingCount = 0)
        {
            if (remainingCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(remainingCount), "Remaining count cannot be negative.");
            }

            var copy = new List<HttpPushMessage>();
            if (messages != null)
            {
                for (int i = 0; i < messages.Count; i++)
                {
                    if (messages[i] == null)
                    {
                        throw new ArgumentException("Push batch cannot contain null messages.", nameof(messages));
                    }

                    copy.Add(messages[i]);
                }
            }

            Messages = new ReadOnlyCollection<HttpPushMessage>(copy);
            RemainingCount = remainingCount;
        }
    }

    /// <summary>Result summary returned by <see cref="HttpPushPullCoordinator"/> pull and drain operations.</summary>
    public sealed class HttpPushPullResult
    {
        /// <summary>Gets the number of new messages delivered and committed during this operation.</summary>
        public int AppliedCount { get; }

        /// <summary>Gets the number of stale or duplicate messages skipped because their ID was at or below the cursor.</summary>
        public int DuplicateCount { get; }

        /// <summary>Gets the server-reported remaining message count from the last pulled batch.</summary>
        public int RemainingCount { get; }

        /// <summary>Gets the highest committed message ID after this operation.</summary>
        public long LastProcessedId { get; }

        /// <summary>Gets a value indicating whether an acknowledgement was sent for newly committed progress.</summary>
        public bool Acknowledged { get; }

        /// <summary>Initializes a new <see cref="HttpPushPullResult"/>.</summary>
        public HttpPushPullResult(int appliedCount, int duplicateCount, int remainingCount, long lastProcessedId, bool acknowledged)
        {
            AppliedCount = appliedCount;
            DuplicateCount = duplicateCount;
            RemainingCount = remainingCount;
            LastProcessedId = lastProcessedId;
            Acknowledged = acknowledged;
        }
    }

    /// <summary>Backend transport contract for HTTP pull-based push delivery and acknowledgement.</summary>
    public interface IHttpPushFeed
    {
        /// <summary>Fetches server push messages with IDs greater than <paramref name="lastProcessedId"/>.</summary>
        Task<HttpPushBatch> PullAsync(long lastProcessedId, CancellationToken cancellationToken);

        /// <summary>Acknowledges that the client has processed all messages up to and including <paramref name="processedId"/>.</summary>
        Task AcknowledgeAsync(long processedId, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Serialized, cursor-deduplicated HTTP push-pull coordinator for HTTP-only or weak-network games.
    /// Sorts messages by monotonic ID, skips duplicates, advances the cursor only after delivery succeeds,
    /// and reports an explicit ACK when progress advances.
    /// </summary>
    public sealed class HttpPushPullCoordinator : IDisposable
    {
        private readonly IHttpPushFeed feed;
        private readonly Func<HttpPushMessage, CancellationToken, Task> handleMessageAsync;
        private readonly SemaphoreSlim pullGate = new SemaphoreSlim(1, 1);
        private readonly object stateSync = new object();
        private long lastProcessedId;
        private bool disposed;

        /// <summary>Gets the highest push message ID committed by this coordinator.</summary>
        public long LastProcessedId
        {
            get
            {
                lock (stateSync)
                {
                    return lastProcessedId;
                }
            }
        }

        /// <summary>Initializes a new <see cref="HttpPushPullCoordinator"/> starting from <paramref name="initialProcessedId"/>.</summary>
        public HttpPushPullCoordinator(
            IHttpPushFeed feed,
            Func<HttpPushMessage, CancellationToken, Task> handleMessageAsync,
            long initialProcessedId = 0)
        {
            this.feed = feed ?? throw new ArgumentNullException(nameof(feed));
            this.handleMessageAsync = handleMessageAsync ?? throw new ArgumentNullException(nameof(handleMessageAsync));
            if (initialProcessedId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(initialProcessedId), "Initial processed ID cannot be negative.");
            }

            lastProcessedId = initialProcessedId;
        }

        /// <summary>Pulls a single batch, applies unseen messages in ascending ID order, and acknowledges committed progress.</summary>
        public Task<HttpPushPullResult> PullOnceAsync(CancellationToken cancellationToken = default)
        {
            return DrainAsync(maxPages: 1, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// Convenience entry point invoked when the application returns to the foreground to catch up missed server pushes.
        /// </summary>
        public Task<HttpPushPullResult> NotifyForegroundResumedAsync(int maxPages = 16, CancellationToken cancellationToken = default)
        {
            return DrainAsync(maxPages, cancellationToken);
        }

        /// <summary>
        /// Pulls up to <paramref name="maxPages"/> consecutive batches while the server reports <c>RemainingCount &gt; 0</c>.
        /// Stops immediately if a message handler fails so the next pull resumes from the exact uncommitted ID.
        /// </summary>
        public async Task<HttpPushPullResult> DrainAsync(int maxPages = 16, CancellationToken cancellationToken = default)
        {
            if (maxPages < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPages), "Max pages must be at least 1.");
            }

            ThrowIfDisposed();
            await pullGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                int totalApplied = 0;
                int totalDuplicates = 0;
                int lastRemaining = 0;
                bool anyAcknowledged = false;

                for (int page = 0; page < maxPages; page++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    long cursorBefore = LastProcessedId;
                    HttpPushBatch batch = await feed.PullAsync(cursorBefore, cancellationToken).ConfigureAwait(false);
                    if (batch == null)
                    {
                        throw new InvalidOperationException("HTTP push feed returned a null batch.");
                    }

                    lastRemaining = batch.RemainingCount;
                    var ordered = new List<HttpPushMessage>(batch.Messages);
                    ordered.Sort((left, right) => left.Id.CompareTo(right.Id));

                    long cursorAfter = cursorBefore;
                    int pageApplied = 0;
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        HttpPushMessage message = ordered[i];
                        if (message.Id <= cursorAfter)
                        {
                            totalDuplicates++;
                            continue;
                        }

                        await handleMessageAsync(message, cancellationToken).ConfigureAwait(false);
                        cursorAfter = message.Id;
                        SetLastProcessedId(cursorAfter);
                        pageApplied++;
                        totalApplied++;
                    }

                    if (cursorAfter > cursorBefore)
                    {
                        await feed.AcknowledgeAsync(cursorAfter, cancellationToken).ConfigureAwait(false);
                        anyAcknowledged = true;
                    }

                    if (lastRemaining == 0 || pageApplied == 0)
                    {
                        break;
                    }
                }

                return new HttpPushPullResult(totalApplied, totalDuplicates, lastRemaining, LastProcessedId, anyAcknowledged);
            }
            finally
            {
                try
                {
                    pullGate.Release();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        /// <summary>Resets the local cursor to a new non-negative value, for example after switching player accounts.</summary>
        public void ResetCursor(long processedId = 0)
        {
            if (processedId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(processedId), "Processed ID cannot be negative.");
            }

            lock (stateSync)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(HttpPushPullCoordinator));
                }

                lastProcessedId = processedId;
            }
        }

        /// <summary>Releases internal synchronization resources.</summary>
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

            pullGate.Dispose();
        }

        private void SetLastProcessedId(long value)
        {
            lock (stateSync)
            {
                if (value > lastProcessedId)
                {
                    lastProcessedId = value;
                }
            }
        }

        private void ThrowIfDisposed()
        {
            lock (stateSync)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(HttpPushPullCoordinator));
                }
            }
        }
    }
}
