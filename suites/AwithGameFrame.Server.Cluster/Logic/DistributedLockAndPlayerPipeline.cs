using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Server.Cluster.Logic
{
    /// <summary>Active distributed lock lease carrying a monotonic fencing token to prevent split-brain writes.</summary>
    public interface IDistributedLockLease : IAsyncDisposable
    {
        /// <summary>Gets the locked logical resource key.</summary>
        string ResourceKey { get; }

        /// <summary>Gets the strictly increasing fencing token issued when this lease was acquired.</summary>
        long FencingToken { get; }

        /// <summary>Gets the UTC expiration timestamp of this lease.</summary>
        DateTimeOffset ExpiresUtc { get; }
    }

    /// <summary>Distributed mutual-exclusion lock contract (Redis Redlock/Lua/etcd replaceable).</summary>
    public interface IDistributedLockProvider
    {
        /// <summary>Attempts to acquire a lease on <paramref name="resourceKey"/> at <paramref name="utcNow"/>.</summary>
        Task<IDistributedLockLease> TryAcquireAsync(
            string resourceKey,
            TimeSpan leaseDuration,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default);
    }

    /// <summary>Thread-safe in-memory distributed lock provider with monotonic fencing tokens and lease expiry.</summary>
    public sealed class InMemoryDistributedLockProvider : IDistributedLockProvider
    {
        private sealed class LockEntry
        {
            public long FencingToken;
            public DateTimeOffset ExpiresUtc;
        }

        private sealed class Lease : IDistributedLockLease
        {
            private readonly InMemoryDistributedLockProvider owner;
            private int released;

            public Lease(InMemoryDistributedLockProvider owner, string resourceKey, long fencingToken, DateTimeOffset expiresUtc)
            {
                this.owner = owner;
                ResourceKey = resourceKey;
                FencingToken = fencingToken;
                ExpiresUtc = expiresUtc;
            }

            public string ResourceKey { get; }
            public long FencingToken { get; }
            public DateTimeOffset ExpiresUtc { get; }

            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref released, 1) == 0)
                {
                    owner.Release(ResourceKey, FencingToken);
                }

                return ValueTask.CompletedTask;
            }
        }

        private readonly object sync = new object();
        private readonly Dictionary<string, LockEntry> entries = new Dictionary<string, LockEntry>(StringComparer.Ordinal);
        private long nextFencingToken;

        /// <inheritdoc />
        public Task<IDistributedLockLease> TryAcquireAsync(
            string resourceKey,
            TimeSpan leaseDuration,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(resourceKey))
            {
                throw new ArgumentException("Resource key is required.", nameof(resourceKey));
            }

            if (leaseDuration <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Lease duration must be positive.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            DateTimeOffset now = utcNow.ToUniversalTime();
            lock (sync)
            {
                if (entries.TryGetValue(resourceKey, out LockEntry existing) && existing.ExpiresUtc > now)
                {
                    return Task.FromResult<IDistributedLockLease>(null);
                }

                long token = Interlocked.Increment(ref nextFencingToken);
                DateTimeOffset expiresUtc = now + leaseDuration;
                entries[resourceKey] = new LockEntry
                {
                    FencingToken = token,
                    ExpiresUtc = expiresUtc
                };

                return Task.FromResult<IDistributedLockLease>(new Lease(this, resourceKey, token, expiresUtc));
            }
        }

        private void Release(string resourceKey, long fencingToken)
        {
            lock (sync)
            {
                if (entries.TryGetValue(resourceKey, out LockEntry existing) && existing.FencingToken == fencingToken)
                {
                    entries.Remove(resourceKey);
                }
            }
        }
    }

    /// <summary>
    /// Hot/cold tiered player state store enforcing fencing-token monotonicity on authoritative writes
    /// (hot cache e.g. Redis + cold durable store e.g. SQL/Document DB).
    /// </summary>
    /// <typeparam name="TState">Player state type.</typeparam>
    public interface IHotColdPlayerStore<TState> where TState : class
    {
        /// <summary>Loads player state from the hot cache or falls back to the cold authoritative store.</summary>
        Task<TState> LoadAsync(string playerId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Persists player state to the cold store and refreshes the hot cache only if
        /// <paramref name="fencingToken"/> is strictly greater than the last committed token for <paramref name="playerId"/>.
        /// </summary>
        Task SaveAsync(string playerId, TState state, long fencingToken, CancellationToken cancellationToken = default);
    }

    /// <summary>In-memory reference implementation of <see cref="IHotColdPlayerStore{TState}"/> with hit/miss counters.</summary>
    /// <typeparam name="TState">Player state type.</typeparam>
    public sealed class InMemoryHotColdPlayerStore<TState> : IHotColdPlayerStore<TState> where TState : class
    {
        private readonly object sync = new object();
        private readonly Dictionary<string, TState> hotCache = new Dictionary<string, TState>(StringComparer.Ordinal);
        private readonly Dictionary<string, TState> coldStore = new Dictionary<string, TState>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> lastCommittedToken = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Func<string, TState> initialFactory;
        private readonly Func<TState, TState> cloner;

        /// <summary>Initializes an in-memory hot/cold store with an initial state factory and optional defensive cloner.</summary>
        public InMemoryHotColdPlayerStore(Func<string, TState> initialFactory, Func<TState, TState> cloner = null)
        {
            this.initialFactory = initialFactory ?? throw new ArgumentNullException(nameof(initialFactory));
            this.cloner = cloner ?? (state => state);
        }

        /// <summary>Gets the number of reads served directly from the hot cache.</summary>
        public int HotCacheHits { get; private set; }

        /// <summary>Gets the number of reads that fell back to the cold store.</summary>
        public int ColdStoreReads { get; private set; }

        /// <summary>Gets the number of authoritative writes committed to the cold store.</summary>
        public int ColdStoreWrites { get; private set; }

        /// <summary>Evicts <paramref name="playerId"/> from the hot cache without touching the cold store.</summary>
        public bool EvictHot(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return false;
            }

            lock (sync)
            {
                return hotCache.Remove(playerId);
            }
        }

        /// <inheritdoc />
        public Task<TState> LoadAsync(string playerId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (hotCache.TryGetValue(playerId, out TState hot))
                {
                    HotCacheHits++;
                    return Task.FromResult(cloner(hot));
                }

                ColdStoreReads++;
                if (!coldStore.TryGetValue(playerId, out TState cold))
                {
                    cold = initialFactory(playerId);
                    coldStore[playerId] = cloner(cold);
                }

                hotCache[playerId] = cloner(cold);
                return Task.FromResult(cloner(cold));
            }
        }

        /// <inheritdoc />
        public Task SaveAsync(string playerId, TState state, long fencingToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            ArgumentNullException.ThrowIfNull(state);

            if (fencingToken <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fencingToken), "Fencing token must be positive.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (lastCommittedToken.TryGetValue(playerId, out long committed) && fencingToken <= committed)
                {
                    throw new InvalidOperationException(
                        $"Stale fencing token {fencingToken} rejected for player '{playerId}' (last committed: {committed}).");
                }

                lastCommittedToken[playerId] = fencingToken;
                TState copy = cloner(state);
                coldStore[playerId] = copy;
                hotCache[playerId] = cloner(copy);
                ColdStoreWrites++;
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Serializes mutations on a player's state behind a distributed lock lease and fencing-token-guarded
    /// hot/cold store so concurrent logic nodes cannot interleave or overwrite newer state.
    /// </summary>
    /// <typeparam name="TState">Player state type.</typeparam>
    public sealed class PlayerCommandPipeline<TState> where TState : class
    {
        private readonly IDistributedLockProvider lockProvider;
        private readonly IHotColdPlayerStore<TState> store;
        private readonly TimeSpan leaseDuration;
        private readonly int maxAcquireAttempts;
        private readonly TimeSpan retryDelay;

        /// <summary>Initializes a player command pipeline.</summary>
        public PlayerCommandPipeline(
            IDistributedLockProvider lockProvider,
            IHotColdPlayerStore<TState> store,
            TimeSpan? leaseDuration = null,
            int maxAcquireAttempts = 10,
            TimeSpan? retryDelay = null)
        {
            this.lockProvider = lockProvider ?? throw new ArgumentNullException(nameof(lockProvider));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.leaseDuration = leaseDuration ?? TimeSpan.FromSeconds(5);
            if (this.leaseDuration <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Lease duration must be positive.");
            }

            if (maxAcquireAttempts < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxAcquireAttempts), "Max acquire attempts must be at least 1.");
            }

            this.maxAcquireAttempts = maxAcquireAttempts;
            this.retryDelay = retryDelay ?? TimeSpan.FromMilliseconds(5);
        }

        /// <summary>Acquires the player lock, loads state, runs <paramref name="mutator"/>, persists with fencing token, and releases the lock.</summary>
        public async Task<TResult> ExecuteAsync<TResult>(
            string playerId,
            Func<TState, long, Task<TResult>> mutator,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            ArgumentNullException.ThrowIfNull(mutator);

            string lockKey = "player:" + playerId;
            IDistributedLockLease lease = null;
            for (int attempt = 0; attempt < maxAcquireAttempts; attempt++)
            {
                lease = await lockProvider.TryAcquireAsync(lockKey, leaseDuration, utcNow, cancellationToken).ConfigureAwait(false);
                if (lease != null)
                {
                    break;
                }

                if (attempt + 1 < maxAcquireAttempts && retryDelay > TimeSpan.Zero)
                {
                    await Task.Delay(retryDelay, cancellationToken).ConfigureAwait(false);
                }
            }

            if (lease == null)
            {
                throw new TimeoutException($"Failed to acquire distributed lock for player '{playerId}' after {maxAcquireAttempts} attempt(s).");
            }

            await using (lease.ConfigureAwait(false))
            {
                TState state = await store.LoadAsync(playerId, cancellationToken).ConfigureAwait(false);
                TResult result = await mutator(state, lease.FencingToken).ConfigureAwait(false);
                await store.SaveAsync(playerId, state, lease.FencingToken, cancellationToken).ConfigureAwait(false);
                return result;
            }
        }
    }

    /// <summary>Authoritative settlement summary emitted by a battle node upon match completion.</summary>
    public sealed class MatchSettlementRecord
    {
        /// <summary>Initializes a match settlement record.</summary>
        public MatchSettlementRecord(
            string matchId,
            string roomId,
            string battleNodeId,
            string winnerPlayerId,
            string finalStateHash,
            DateTimeOffset settledUtc,
            IReadOnlyDictionary<string, int> playerRewards)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("Match ID is required.", nameof(matchId));
            }

            if (string.IsNullOrWhiteSpace(roomId))
            {
                throw new ArgumentException("Room ID is required.", nameof(roomId));
            }

            if (string.IsNullOrWhiteSpace(battleNodeId))
            {
                throw new ArgumentException("Battle node ID is required.", nameof(battleNodeId));
            }

            if (string.IsNullOrWhiteSpace(finalStateHash))
            {
                throw new ArgumentException("Final state hash is required.", nameof(finalStateHash));
            }

            MatchId = matchId;
            RoomId = roomId;
            BattleNodeId = battleNodeId;
            WinnerPlayerId = winnerPlayerId ?? string.Empty;
            FinalStateHash = finalStateHash;
            SettledUtc = settledUtc.ToUniversalTime();
            PlayerRewards = playerRewards == null
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : new Dictionary<string, int>(playerRewards, StringComparer.Ordinal);
        }

        /// <summary>Gets the globally unique idempotency key for this match settlement.</summary>
        public string MatchId { get; }

        /// <summary>Gets the battle room identifier.</summary>
        public string RoomId { get; }

        /// <summary>Gets the battle node identifier that ran the authoritative simulation.</summary>
        public string BattleNodeId { get; }

        /// <summary>Gets the winning player identifier, if any.</summary>
        public string WinnerPlayerId { get; }

        /// <summary>Gets the canonical final simulation state hash.</summary>
        public string FinalStateHash { get; }

        /// <summary>Gets the UTC timestamp when the match settled.</summary>
        public DateTimeOffset SettledUtc { get; }

        /// <summary>Gets the per-player reward delta map.</summary>
        public IReadOnlyDictionary<string, int> PlayerRewards { get; }
    }

    /// <summary>Idempotent match settlement ledger preventing double rewards on battle-node retries.</summary>
    public interface ISettlementLedger
    {
        /// <summary>
        /// Commits <paramref name="record"/> once per <see cref="MatchSettlementRecord.MatchId"/>.
        /// Returns <c>true</c> if newly committed, <c>false</c> if already committed with the same hash,
        /// and throws <see cref="InvalidOperationException"/> if the same MatchId carries a conflicting hash.
        /// </summary>
        Task<bool> TryCommitAsync(MatchSettlementRecord record, CancellationToken cancellationToken = default);

        /// <summary>Retrieves a previously committed settlement record by <paramref name="matchId"/>, or <c>null</c>.</summary>
        Task<MatchSettlementRecord> GetAsync(string matchId, CancellationToken cancellationToken = default);
    }

    /// <summary>Thread-safe in-memory <see cref="ISettlementLedger"/> reference implementation.</summary>
    public sealed class InMemorySettlementLedger : ISettlementLedger
    {
        private readonly object sync = new object();
        private readonly Dictionary<string, MatchSettlementRecord> records = new Dictionary<string, MatchSettlementRecord>(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task<bool> TryCommitAsync(MatchSettlementRecord record, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(record);

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (records.TryGetValue(record.MatchId, out MatchSettlementRecord existing))
                {
                    if (!string.Equals(existing.FinalStateHash, record.FinalStateHash, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"Conflicting settlement hash for match '{record.MatchId}': existing={existing.FinalStateHash}, incoming={record.FinalStateHash}.");
                    }

                    return Task.FromResult(false);
                }

                records.Add(record.MatchId, record);
                return Task.FromResult(true);
            }
        }

        /// <inheritdoc />
        public Task<MatchSettlementRecord> GetAsync(string matchId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                return Task.FromResult<MatchSettlementRecord>(null);
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                records.TryGetValue(matchId, out MatchSettlementRecord record);
                return Task.FromResult(record);
            }
        }
    }
}
