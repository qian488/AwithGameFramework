using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

namespace __GAME__.Server
{
    /// <summary>
    /// Sharded single-threaded worker pool for authoritative room/match <see cref="GameHost"/> instances.
    /// Each room ID maps deterministically to one shard worker thread that owns creation, fixed-step ticking,
    /// queued commands, fault isolation, and teardown without per-tick locks inside simulation logic.
    /// </summary>
    internal sealed class ShardedGameHostPool : IAsyncDisposable
    {
        private sealed class RoomSlot
        {
            public RoomSlot(string roomId, GameHost host, double createdAtSeconds)
            {
                RoomId = roomId;
                Host = host;
                CreatedAtSeconds = createdAtSeconds;
            }

            public string RoomId { get; }
            public GameHost Host { get; }
            public double CreatedAtSeconds { get; }
            public int ConsecutiveFaults { get; set; }
            public bool Stopping { get; set; }
        }

        private sealed class ShardWorker
        {
            private readonly ShardedGameHostPool owner;
            private readonly int shardIndex;
            private readonly double stepSeconds;
            private readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();
            private readonly Dictionary<string, RoomSlot> rooms = new Dictionary<string, RoomSlot>(StringComparer.Ordinal);
            private readonly ManualResetEventSlim stopped = new ManualResetEventSlim(false);
            private readonly Thread thread;
            private volatile bool stopRequested;

            public ShardWorker(ShardedGameHostPool owner, int shardIndex)
            {
                this.owner = owner;
                this.shardIndex = shardIndex;
                stepSeconds = 1d / owner.tickRate;
                thread = new Thread(RunLoop)
                {
                    IsBackground = true,
                    Name = "__GAME__-HostShard-" + shardIndex
                };
                thread.Start();
            }

            public int RoomCount => Volatile.Read(ref roomCount);
            private int roomCount;

            public void Post(Action action)
            {
                commands.Enqueue(action);
            }

            public Task StopAsync()
            {
                stopRequested = true;
                return Task.Run(() => stopped.Wait());
            }

            private void RunLoop()
            {
                SynchronizationContext previousContext = SynchronizationContext.Current;
                var syncContext = new HostSynchronizationContext();
                SynchronizationContext.SetSynchronizationContext(syncContext);
                var clock = Stopwatch.StartNew();
                double nextTick = clock.Elapsed.TotalSeconds + stepSeconds;

                try
                {
                    while (!stopRequested)
                    {
                        DrainCommandsAndContext(syncContext);

                        double now = clock.Elapsed.TotalSeconds;
                        int ticks = 0;
                        while (now >= nextTick && ticks < 4 && !stopRequested)
                        {
                            TickRooms(now);
                            nextTick += stepSeconds;
                            ticks++;
                        }

                        if (ticks == 4 && now >= nextTick)
                        {
                            nextTick = now + stepSeconds;
                        }

                        DrainCommandsAndContext(syncContext);
                        Thread.Sleep(1);
                    }
                }
                finally
                {
                    DrainCommandsAndContext(syncContext);
                    StopAllRoomsBlocking(syncContext);
                    SynchronizationContext.SetSynchronizationContext(previousContext);
                    stopped.Set();
                }
            }

            internal void ExecuteCreateRoom(
                string roomId,
                Action<GameHost> configureHost,
                TaskCompletionSource<int> completion,
                CancellationToken cancellationToken)
            {
                if (stopRequested)
                {
                    completion.TrySetException(new ObjectDisposedException(nameof(ShardedGameHostPool)));
                    return;
                }

                if (rooms.ContainsKey(roomId))
                {
                    completion.TrySetException(new InvalidOperationException($"Room '{roomId}' already exists on shard {shardIndex}."));
                    return;
                }

                var host = new GameHost(dispatchBudgetPerTick: owner.dispatchBudgetPerTick);
                try
                {
                    configureHost(host);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                    return;
                }

                var slot = new RoomSlot(roomId, host, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
                rooms.Add(roomId, slot);
                Interlocked.Exchange(ref roomCount, rooms.Count);
                _ = StartRoomAsync(slot, completion, cancellationToken);
            }

            internal void ExecuteCommand(
                string roomId,
                Action<GameHost> action,
                TaskCompletionSource<bool> completion,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                if (!rooms.TryGetValue(roomId, out RoomSlot slot) || slot.Stopping)
                {
                    completion.TrySetException(new KeyNotFoundException($"Room '{roomId}' is not active on shard {shardIndex}."));
                    return;
                }

                try
                {
                    action(slot.Host);
                    completion.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            }

            internal void ExecuteRemoveRoom(string roomId, TaskCompletionSource<bool> completion)
            {
                if (!rooms.TryGetValue(roomId, out RoomSlot slot))
                {
                    completion.TrySetResult(false);
                    return;
                }

                _ = EvictRoomAsync(slot, "removed", null, completion);
            }

            private async Task StartRoomAsync(RoomSlot slot, TaskCompletionSource<int> completion, CancellationToken cancellationToken)
            {
                try
                {
                    await slot.Host.StartAsync(cancellationToken);
                    completion.TrySetResult(shardIndex);
                }
                catch (Exception ex)
                {
                    rooms.Remove(slot.RoomId);
                    Interlocked.Exchange(ref roomCount, rooms.Count);
                    completion.TrySetException(ex);
                }
            }

            private void TickRooms(double nowSeconds)
            {
                if (rooms.Count == 0)
                {
                    return;
                }

                var snapshot = new List<RoomSlot>(rooms.Values);
                double wallNow = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    RoomSlot slot = snapshot[i];
                    if (slot.Stopping)
                    {
                        continue;
                    }

                    if (owner.maxRoomDuration.HasValue && (wallNow - slot.CreatedAtSeconds) >= owner.maxRoomDuration.Value.TotalSeconds)
                    {
                        _ = EvictRoomAsync(slot, "max_duration_exceeded", null, null);
                        continue;
                    }

                    try
                    {
                        slot.Host.Tick(stepSeconds);
                        slot.ConsecutiveFaults = 0;
                    }
                    catch (Exception error)
                    {
                        slot.ConsecutiveFaults++;
                        if (slot.ConsecutiveFaults >= owner.maxConsecutiveFaults)
                        {
                            _ = EvictRoomAsync(slot, "consecutive_tick_faults", error, null);
                        }
                    }
                }
            }

            private async Task EvictRoomAsync(RoomSlot slot, string reason, Exception fault, TaskCompletionSource<bool> completion)
            {
                if (slot.Stopping)
                {
                    completion?.TrySetResult(false);
                    return;
                }

                slot.Stopping = true;
                try
                {
                    await slot.Host.StopAsync();
                }
                catch (Exception stopError)
                {
                    fault = fault == null ? stopError : new AggregateException(fault, stopError);
                }
                finally
                {
                    rooms.Remove(slot.RoomId);
                    Interlocked.Exchange(ref roomCount, rooms.Count);
                }

                try
                {
                    owner.RoomEvicted?.Invoke(slot.RoomId, reason, fault);
                }
                catch
                {
                }

                completion?.TrySetResult(true);
            }

            private void DrainCommandsAndContext(HostSynchronizationContext syncContext)
            {
                for (int i = 0; i < 256 && commands.TryDequeue(out Action action); i++)
                {
                    action();
                }

                syncContext.Drain(256);
            }

            private void StopAllRoomsBlocking(HostSynchronizationContext syncContext)
            {
                var stopTasks = new List<Task>();
                foreach (RoomSlot slot in new List<RoomSlot>(rooms.Values))
                {
                    slot.Stopping = true;
                    stopTasks.Add(slot.Host.StopAsync());
                }

                Task all = Task.WhenAll(stopTasks);
                while (!all.IsCompleted)
                {
                    syncContext.Drain(256);
                    foreach (RoomSlot slot in new List<RoomSlot>(rooms.Values))
                    {
                        try
                        {
                            slot.Host.Tick(0);
                        }
                        catch
                        {
                        }
                    }

                    if (!all.IsCompleted)
                    {
                        Thread.Sleep(1);
                    }
                }

                rooms.Clear();
                Interlocked.Exchange(ref roomCount, 0);
            }
        }

        private readonly ShardWorker[] shards;
        private readonly int tickRate;
        private readonly int dispatchBudgetPerTick;
        private readonly int maxConsecutiveFaults;
        private readonly TimeSpan? maxRoomDuration;
        private int disposed;

        /// <summary>Raised when a room host is evicted due to removal, duration limit, or repeated tick faults.</summary>
        public event Action<string, string, Exception> RoomEvicted;

        /// <summary>Gets the number of dedicated worker shards in this pool.</summary>
        public int ShardCount => shards.Length;

        /// <summary>Gets the total number of active rooms across all shards.</summary>
        public int ActiveRoomCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < shards.Length; i++)
                {
                    total += shards[i].RoomCount;
                }

                return total;
            }
        }

        public ShardedGameHostPool(
            int shardCount,
            int tickRate = 30,
            int dispatchBudgetPerTick = 64,
            int maxConsecutiveFaults = 3,
            TimeSpan? maxRoomDuration = null)
        {
            if (shardCount < 1 || shardCount > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(shardCount), "Shard count must be in the range 1..64.");
            }

            if (tickRate < 1 || tickRate > 240)
            {
                throw new ArgumentOutOfRangeException(nameof(tickRate), "Tick rate must be in the range 1..240.");
            }

            if (dispatchBudgetPerTick < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(dispatchBudgetPerTick));
            }

            if (maxConsecutiveFaults < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxConsecutiveFaults));
            }

            if (maxRoomDuration.HasValue && maxRoomDuration.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRoomDuration));
            }

            this.tickRate = tickRate;
            this.dispatchBudgetPerTick = dispatchBudgetPerTick;
            this.maxConsecutiveFaults = maxConsecutiveFaults;
            this.maxRoomDuration = maxRoomDuration;

            shards = new ShardWorker[shardCount];
            for (int i = 0; i < shardCount; i++)
            {
                shards[i] = new ShardWorker(this, i);
            }
        }

        /// <summary>Computes the deterministic shard index for <paramref name="roomId"/>.</summary>
        public int GetShardIndex(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                throw new ArgumentException("Room ID is required.", nameof(roomId));
            }

            // Deterministic FNV-1a 32-bit hash so room-to-shard routing is stable across processes.
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < roomId.Length; i++)
                {
                    hash ^= roomId[i];
                    hash *= 16777619u;
                }

                return (int)(hash % (uint)shards.Length);
            }
        }

        /// <summary>Creates and starts a room <see cref="GameHost"/> on its owning shard thread and returns the shard index.</summary>
        public Task<int> CreateRoomAsync(string roomId, Action<GameHost> configureHost, CancellationToken cancellationToken = default)
        {
            if (configureHost == null)
            {
                throw new ArgumentNullException(nameof(configureHost));
            }

            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteCreateRoom(roomId, configureHost, completion, cancellationToken));
            return completion.Task;
        }

        /// <summary>Queues a callback to run lock-free on the owning shard thread of <paramref name="roomId"/>.</summary>
        public Task EnqueueAsync(string roomId, Action<GameHost> action, CancellationToken cancellationToken = default)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteCommand(roomId, action, completion, cancellationToken));
            return completion.Task;
        }

        /// <summary>Stops and removes <paramref name="roomId"/> from its owning shard.</summary>
        public Task<bool> RemoveRoomAsync(string roomId)
        {
            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteRemoveRoom(roomId, completion));
            return completion.Task;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            var stops = new Task[shards.Length];
            for (int i = 0; i < shards.Length; i++)
            {
                stops[i] = shards[i].StopAsync();
            }

            await Task.WhenAll(stops).ConfigureAwait(false);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(ShardedGameHostPool));
            }
        }
    }
}
