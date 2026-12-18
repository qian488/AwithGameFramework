using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;

namespace AwithGameFrame.Gameplay.Audio
{
    /// <summary>Represents the current playback state of an audio voice.</summary>
    public enum AudioPlaybackState
    {
        /// <summary>The voice is actively playing.</summary>
        Playing,
        /// <summary>The voice is paused by the user or host.</summary>
        Paused,
        /// <summary>The voice has stopped or been released.</summary>
        Stopped
    }

    /// <summary>Engine-independent 3D position for spatial audio playback.</summary>
    public readonly struct AudioPosition : IEquatable<AudioPosition>
    {
        /// <summary>Gets the world origin position (0, 0, 0).</summary>
        public static AudioPosition Zero { get; } = new AudioPosition(0f, 0f, 0f);

        /// <summary>Initializes a 3D audio position.</summary>
        public AudioPosition(float x, float y, float z)
        {
            if (float.IsNaN(x) || float.IsInfinity(x)) throw new ArgumentOutOfRangeException(nameof(x));
            if (float.IsNaN(y) || float.IsInfinity(y)) throw new ArgumentOutOfRangeException(nameof(y));
            if (float.IsNaN(z) || float.IsInfinity(z)) throw new ArgumentOutOfRangeException(nameof(z));
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Gets the X coordinate.</summary>
        public float X { get; }

        /// <summary>Gets the Y coordinate.</summary>
        public float Y { get; }

        /// <summary>Gets the Z coordinate.</summary>
        public float Z { get; }

        /// <inheritdoc />
        public bool Equals(AudioPosition other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is AudioPosition other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                hash = (hash * 397) ^ Z.GetHashCode();
                return hash;
            }
        }

        /// <summary>Compares two positions for equality.</summary>
        public static bool operator ==(AudioPosition left, AudioPosition right) => left.Equals(right);

        /// <summary>Compares two positions for inequality.</summary>
        public static bool operator !=(AudioPosition left, AudioPosition right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => $"({X:0.##}, {Y:0.##}, {Z:0.##})";
    }

    /// <summary>Describes 3D spatialization parameters for an audio voice.</summary>
    public sealed class SpatialAudioSettings
    {
        /// <summary>Initializes 3D spatial audio parameters.</summary>
        public SpatialAudioSettings(AudioPosition position, float spatialBlend = 1f, float minDistance = 1f, float maxDistance = 30f)
        {
            if (float.IsNaN(spatialBlend) || spatialBlend < 0f || spatialBlend > 1f)
                throw new ArgumentOutOfRangeException(nameof(spatialBlend));
            if (float.IsNaN(minDistance) || float.IsInfinity(minDistance) || minDistance <= 0f)
                throw new ArgumentOutOfRangeException(nameof(minDistance));
            if (float.IsNaN(maxDistance) || float.IsInfinity(maxDistance) || maxDistance < minDistance)
                throw new ArgumentOutOfRangeException(nameof(maxDistance));
            Position = position;
            SpatialBlend = spatialBlend;
            MinDistance = minDistance;
            MaxDistance = maxDistance;
        }

        /// <summary>Gets the world position of the sound emitter.</summary>
        public AudioPosition Position { get; }

        /// <summary>Gets the 2D-to-3D blend factor in [0, 1], where 1 is fully 3D.</summary>
        public float SpatialBlend { get; }

        /// <summary>Gets the distance within which volume remains unattenuated.</summary>
        public float MinDistance { get; }

        /// <summary>Gets the maximum attenuation distance.</summary>
        public float MaxDistance { get; }
    }

    /// <summary>Describes a request to play an audio asset on a named bus.</summary>
    public sealed class AudioRequest
    {
        /// <summary>Creates an audio playback request.</summary>
        public AudioRequest(string key, string bus = "sfx", float volume = 1, bool loop = false, bool pauseWithHost = true)
            : this(key, bus, volume, loop, pauseWithHost, null)
        {
        }

        private AudioRequest(string key, string bus, float volume, bool loop, bool pauseWithHost, SpatialAudioSettings spatial)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Audio key cannot be empty.", nameof(key));
            if (string.IsNullOrWhiteSpace(bus)) throw new ArgumentException("Audio bus cannot be empty.", nameof(bus));
            AudioService.ValidateVolume(volume, nameof(volume));
            Key = key; Bus = bus; Volume = volume; Loop = loop; PauseWithHost = pauseWithHost; Spatial = spatial;
        }

        /// <summary>Returns a copy of this request configured with 3D spatialization settings.</summary>
        public AudioRequest WithSpatial(SpatialAudioSettings spatial)
            => new AudioRequest(Key, Bus, Volume, Loop, PauseWithHost, spatial);
        /// <summary>Gets the audio asset key.</summary>
        public string Key { get; }
        /// <summary>Gets the target audio bus name.</summary>
        public string Bus { get; }
        /// <summary>Gets the initial track volume in the range [0, 1].</summary>
        public float Volume { get; }
        /// <summary>Gets a value indicating whether playback should loop.</summary>
        public bool Loop { get; }
        /// <summary>Gets a value indicating whether host pauses also pause this playback.</summary>
        public bool PauseWithHost { get; }
        /// <summary>Gets optional 3D spatialization settings, or null for 2D playback.</summary>
        public SpatialAudioSettings Spatial { get; }
    }

    /// <summary>Represents a backend-managed audio voice instance.</summary>
    public interface IAudioVoice : IDisposable
    {
        /// <summary>Gets a value indicating whether the voice is currently playing.</summary>
        bool IsPlaying { get; }
        /// <summary>Sets the effective playback volume in the range [0, 1].</summary>
        void SetVolume(float volume);
        /// <summary>Starts playback of the voice.</summary>
        void Play();
        /// <summary>Pauses playback of the voice.</summary>
        void Pause();
        /// <summary>Resumes playback of a paused voice.</summary>
        void Resume();
        /// <summary>Stops playback of the voice.</summary>
        void Stop();
    }

    /// <summary>Optional interface implemented by backend voices that support 3D spatial positioning and attenuation.</summary>
    public interface ISpatialAudioVoice : IAudioVoice
    {
        /// <summary>Applies 3D spatial position and attenuation settings, or switches back to 2D when null.</summary>
        void SetSpatial(SpatialAudioSettings settings);
    }

    /// <summary>Creates backend-specific audio voices using a borrowed resource scope.</summary>
    public interface IAudioBackend
    {
        /// <summary>Load assets through scope. Clean up partial native objects before throwing.</summary>
        Task<IAudioVoice> CreateAsync(string key, ResourceScope scope, bool loop, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Owns native voices and per-play ResourceScopes. Calls and await continuations belong to the
    /// creating thread; an engine or headless synchronization context must keep asynchronous work there.
    /// </summary>
    public sealed class AudioService : IAsyncDisposable
    {
        private sealed class Bus
        {
            internal float Volume = 1;
            internal bool Muted;
            internal int Capacity;
        }

        internal sealed class Playback
        {
            internal AudioRequest Request;
            internal ResourceScope Scope;
            internal CancellationTokenSource Cancellation;
            internal Task<IAudioVoice> Creation;
            internal IAudioVoice Voice;
            internal AudioHandle Handle;
            internal Task Cleanup;
            internal float Volume;
            internal SpatialAudioSettings Spatial;
            internal bool HasFade;
            internal float FadeStartVolume;
            internal float FadeTargetVolume;
            internal double FadeElapsed;
            internal double FadeDuration;
            internal bool FadeStopOnComplete;
            internal bool UserPaused, HostPaused, ReportBackgroundFailure;
            internal bool IsPaused => UserPaused || HostPaused;
        }

        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly ResourceStore _resources;
        private readonly IAudioBackend _backend;
        private readonly int _capacity;
        private readonly Dictionary<string, Bus> _buses = new Dictionary<string, Bus>(StringComparer.Ordinal);
        private readonly HashSet<Playback> _playbacks = new HashSet<Playback>();
        private readonly List<Exception> _backgroundErrors = new List<Exception>();
        private float _masterVolume = 1;
        private bool _masterMuted, _hostPaused, _closing, _inBackend;
        private Task _disposeTask;

        /// <summary>Initializes an audio service with default <c>sfx</c> and <c>music</c> buses.</summary>
        public AudioService(ResourceStore resources, IAudioBackend backend, int maxConcurrent = 32)
        {
            _resources = resources ?? throw new ArgumentNullException(nameof(resources));
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            if (maxConcurrent <= 0) throw new ArgumentOutOfRangeException(nameof(maxConcurrent));
            _capacity = maxConcurrent;
            _buses.Add("sfx", new Bus { Capacity = maxConcurrent });
            _buses.Add("music", new Bus { Capacity = 1 });
        }

        /// <summary>Gets the number of active playbacks, including pending loads and cleanups.</summary>
        public int ActiveCount { get { VerifyThread(); return _playbacks.Count; } }
        /// <summary>Gets a value indicating whether the host pause state is active.</summary>
        public bool IsPaused { get { VerifyThread(); return _hostPaused; } }

        /// <summary>Returns whether a bus with the specified name is configured.</summary>
        public bool HasBus(string name)
        {
            VerifyOpen();
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Bus name cannot be empty.", nameof(name));
            return _buses.ContainsKey(name);
        }

        /// <summary>Creates or updates an audio bus configuration and reapplies active voice volumes.</summary>
        public void ConfigureBus(string name, int maxConcurrent, float volume = 1, bool muted = false)
        {
            VerifyOpen();
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Bus name cannot be empty.", nameof(name));
            if (maxConcurrent <= 0) throw new ArgumentOutOfRangeException(nameof(maxConcurrent));
            ValidateVolume(volume, nameof(volume));
            if (!_buses.TryGetValue(name, out var bus)) _buses.Add(name, bus = new Bus());
            if (CountBus(name) > maxConcurrent) throw new InvalidOperationException("Existing playbacks exceed the new bus capacity.");
            bus.Capacity = maxConcurrent; bus.Volume = volume; bus.Muted = muted;
            ApplyVolumes(name);
        }

        /// <summary>Sets the master volume in the range [0, 1] and updates active voices.</summary>
        public void SetMasterVolume(float volume)
        { VerifyOpen(); ValidateVolume(volume, nameof(volume)); _masterVolume = volume; ApplyVolumes(null); }
        /// <summary>Sets the master mute state and updates active voices.</summary>
        public void SetMasterMuted(bool muted)
        { VerifyOpen(); _masterMuted = muted; ApplyVolumes(null); }
        /// <summary>Sets the volume of a configured bus in the range [0, 1] and updates its active voices.</summary>
        public void SetBusVolume(string name, float volume)
        { VerifyOpen(); ValidateVolume(volume, nameof(volume)); GetBus(name).Volume = volume; ApplyVolumes(name); }
        /// <summary>Sets the mute state of a configured bus and updates its active voices.</summary>
        public void SetBusMuted(string name, bool muted)
        { VerifyOpen(); GetBus(name).Muted = muted; ApplyVolumes(name); }

        /// <summary>Loads and starts playback for the specified audio request.</summary>
        public Task<AudioHandle> PlayAsync(AudioRequest request, CancellationToken cancellationToken = default)
            => PlayInternalAsync(request, request?.Volume ?? 0f, false, cancellationToken);

        /// <summary>
        /// Loads <paramref name="next"/> and smoothly crossfades it in over <paramref name="fadeDurationSeconds"/>
        /// while fading <paramref name="current"/> out and releasing it on completion.
        /// If loading <paramref name="next"/> fails or is cancelled, <paramref name="current"/> remains playing.
        /// </summary>
        public async Task<AudioHandle> CrossfadeAsync(
            AudioHandle current,
            AudioRequest next,
            float fadeDurationSeconds,
            CancellationToken cancellationToken = default)
        {
            VerifyOpen();
            if (next == null) throw new ArgumentNullException(nameof(next));
            if (float.IsNaN(fadeDurationSeconds) || float.IsInfinity(fadeDurationSeconds) || fadeDurationSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(fadeDurationSeconds));
            cancellationToken.ThrowIfCancellationRequested();

            bool hasActiveCurrent = current != null && current.TryGetPlayback(this, out var currentPlayback)
                && currentPlayback.Cleanup == null && _playbacks.Contains(currentPlayback);

            if (!hasActiveCurrent)
                return await PlayAsync(next, cancellationToken);

            if (fadeDurationSeconds <= 0f)
            {
                await current.StopAsync();
                VerifyOpen();
                return await PlayAsync(next, cancellationToken);
            }

            bool overlapOnSameBus = string.Equals(current.Bus, next.Bus, StringComparison.Ordinal);
            var incoming = await PlayInternalAsync(next, 0f, overlapOnSameBus, cancellationToken);
            VerifyOpen();
            incoming.FadeVolume(next.Volume, fadeDurationSeconds, stopOnComplete: false);
            if (current.State != AudioPlaybackState.Stopped)
                current.FadeVolume(0f, fadeDurationSeconds, stopOnComplete: true);
            return incoming;
        }

        private Task<AudioHandle> PlayInternalAsync(
            AudioRequest request,
            float initialVolume,
            bool allowCrossfadeBusOverlap,
            CancellationToken cancellationToken)
        {
            VerifyOpen();
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();
            var bus = GetBus(request.Bus);
            int effectiveBusCapacity = allowCrossfadeBusOverlap ? bus.Capacity + 1 : bus.Capacity;
            if (_playbacks.Count >= _capacity || CountBus(request.Bus) >= effectiveBusCapacity)
                throw new InvalidOperationException("Audio concurrency limit reached, including pending loads and cleanup.");
            var playback = new Playback
            {
                Request = request,
                Volume = initialVolume,
                Spatial = request.Spatial,
                Scope = new ResourceScope(_resources),
                Cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            };
            _playbacks.Add(playback); // Reserve before invoking a backend, including a synchronous backend.
            try
            {
                _inBackend = true;
                playback.Creation = _backend.CreateAsync(request.Key, playback.Scope, request.Loop, playback.Cancellation.Token)
                    ?? Task.FromException<IAudioVoice>(new InvalidOperationException("Audio backend returned a null Task."));
            }
            catch (Exception error) { playback.Creation = Task.FromException<IAudioVoice>(error); }
            finally { _inBackend = false; }
            return CompletePlayAsync(playback);
        }

        private async Task<AudioHandle> CompletePlayAsync(Playback playback)
        {
            try
            {
                playback.Voice = await WaitForCallerAsync(playback.Creation, playback.Cancellation.Token);
                VerifyThread();
                if (playback.Voice == null) throw new InvalidOperationException("Audio backend returned a null voice.");
                playback.Cancellation.Token.ThrowIfCancellationRequested();
                if (_closing) throw new ObjectDisposedException(nameof(AudioService));
                if (playback.Spatial != null && playback.Voice is ISpatialAudioVoice spatialVoice)
                    Invoke(() => spatialVoice.SetSpatial(playback.Spatial));
                Invoke(() => playback.Voice.SetVolume(EffectiveVolume(playback)));
                Invoke(playback.Voice.Play);
                playback.HostPaused = _hostPaused && playback.Request.PauseWithHost;
                if (playback.IsPaused) Invoke(playback.Voice.Pause);
                playback.Cancellation.Dispose();
                playback.Cancellation = null; // Caller cancellation controls startup only.
                playback.Handle = new AudioHandle(this, playback, playback.Request);
                return playback.Handle;
            }
            catch (Exception failure)
            {
                bool lateCreation = !playback.Creation.IsCompleted;
                var cleanup = StartCleanup(playback, lateCreation);
                // Cancellation remains prompt even when the backend ignores it. The reserved slot and
                // service still own the late voice until its observed cleanup finishes.
                if (lateCreation)
                {
                    _ = ObserveBackgroundAsync(cleanup);
                    throw;
                }
                try { await cleanup; }
                catch (Exception cleanupFailure)
                { throw new AggregateException("Audio startup failed and cleanup reported errors.", failure, cleanupFailure); }
                throw;
            }
        }

        /// <summary>Pauses all active playbacks configured to pause with the host.</summary>
        public void Pause()
        {
            VerifyOpen();
            _hostPaused = true;
            ChangeHostPause(true);
        }

        /// <summary>Resumes active playbacks paused by the host.</summary>
        public void Resume()
        {
            VerifyOpen();
            _hostPaused = false;
            ChangeHostPause(false);
        }

        /// <summary>Releases naturally completed voices and reports completed background cleanup failures.</summary>
        public void Tick() => Tick(0);

        /// <summary>
        /// Advances active volume fades by <paramref name="deltaSeconds"/>, releases completed voices,
        /// and reports completed background cleanup failures.
        /// </summary>
        public void Tick(double deltaSeconds)
        {
            VerifyOpen();
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            var errors = DrainErrors();
            foreach (var playback in new List<Playback>(_playbacks))
            {
                if (playback.Voice == null || playback.Cleanup != null || playback.IsPaused) continue;
                try
                {
                    if (playback.HasFade && deltaSeconds > 0)
                    {
                        playback.FadeElapsed += deltaSeconds;
                        double t = playback.FadeDuration <= 0 ? 1.0 : Math.Min(1.0, playback.FadeElapsed / playback.FadeDuration);
                        playback.Volume = playback.FadeStartVolume + (float)((playback.FadeTargetVolume - playback.FadeStartVolume) * t);
                        Invoke(() => playback.Voice.SetVolume(EffectiveVolume(playback)));
                        if (t >= 1.0)
                        {
                            playback.HasFade = false;
                            if (playback.FadeStopOnComplete)
                            {
                                _ = ObserveBackgroundAsync(StartCleanup(playback, true));
                                continue;
                            }
                        }
                    }

                    bool playing = false;
                    Invoke(() => playing = playback.Voice.IsPlaying);
                    if (!playing) _ = ObserveBackgroundAsync(StartCleanup(playback, true));
                }
                catch (Exception error)
                {
                    errors.Add(error);
                    _ = ObserveBackgroundAsync(StartCleanup(playback, true));
                }
            }
            foreach (var error in DrainErrors()) if (!errors.Contains(error)) errors.Add(error);
            if (errors.Count != 0) throw new AggregateException("Audio background operations reported errors.", errors);
        }

        /// <summary>Drains and returns background cleanup errors recorded since the last check.</summary>
        public IReadOnlyList<Exception> TakeErrors()
        { VerifyThread(); return DrainErrors().AsReadOnly(); }

        /// <summary>Cancels pending loads, stops all active voices, and releases owned resource scopes.</summary>
        public ValueTask DisposeAsync()
        {
            VerifyThread();
            if (_inBackend) throw new InvalidOperationException("Audio backend callbacks cannot reenter the service.");
            if (_disposeTask != null) return new ValueTask(_disposeTask);
            _closing = true;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _disposeTask = completion.Task;
            _ = CompleteDisposeAsync(completion);
            return new ValueTask(_disposeTask);
        }

        private async Task CompleteDisposeAsync(TaskCompletionSource<bool> completion)
        {
            var errors = DrainErrors();
            var pending = new List<Task>();
            foreach (var playback in new List<Playback>(_playbacks))
            {
                try { playback.Cancellation?.Cancel(); }
                catch (Exception error) { errors.Add(error); }
                pending.Add(StartCleanup(playback));
            }
            foreach (var task in pending)
            {
                try { await task; }
                catch (Exception error) { errors.Add(error); }
            }
            foreach (var error in DrainErrors()) if (!errors.Contains(error)) errors.Add(error);
            if (errors.Count == 0) completion.TrySetResult(true);
            else completion.TrySetException(new AggregateException("Audio shutdown reported errors.", errors));
        }

        internal AudioPlaybackState GetState(Playback playback)
        {
            VerifyThread();
            if (playback.Cleanup != null || !_playbacks.Contains(playback)) return AudioPlaybackState.Stopped;
            return playback.IsPaused ? AudioPlaybackState.Paused : AudioPlaybackState.Playing;
        }

        internal void SetTrackVolume(Playback playback, float volume)
        {
            VerifyPlayback(playback);
            ValidateVolume(volume, nameof(volume));
            playback.HasFade = false;
            playback.Volume = volume;
            Invoke(() => playback.Voice.SetVolume(EffectiveVolume(playback)));
        }

        internal void FadeTrackVolume(Playback playback, float targetVolume, float durationSeconds, bool stopOnComplete)
        {
            VerifyPlayback(playback);
            ValidateVolume(targetVolume, nameof(targetVolume));
            if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));

            if (durationSeconds <= 0f)
            {
                playback.HasFade = false;
                playback.Volume = targetVolume;
                Invoke(() => playback.Voice.SetVolume(EffectiveVolume(playback)));
                if (stopOnComplete) _ = ObserveBackgroundAsync(StartCleanup(playback, true));
                return;
            }

            playback.HasFade = true;
            playback.FadeStartVolume = playback.Volume;
            playback.FadeTargetVolume = targetVolume;
            playback.FadeElapsed = 0;
            playback.FadeDuration = durationSeconds;
            playback.FadeStopOnComplete = stopOnComplete;
        }

        internal void SetTrackSpatial(Playback playback, SpatialAudioSettings spatial)
        {
            VerifyPlayback(playback);
            playback.Spatial = spatial;
            if (playback.Voice is ISpatialAudioVoice spatialVoice)
                Invoke(() => spatialVoice.SetSpatial(spatial));
        }

        internal void SetUserPause(Playback playback, bool paused)
        {
            VerifyPlayback(playback);
            bool wasPaused = playback.IsPaused;
            playback.UserPaused = paused;
            ApplyPause(playback, wasPaused);
        }

        internal Task StopAsync(Playback playback)
        { VerifyThread(); if (_inBackend) throw new InvalidOperationException("Audio backend callbacks cannot reenter the service."); return StartCleanup(playback); }

        private Task StartCleanup(Playback playback, bool reportBackgroundFailure = false)
        {
            if (reportBackgroundFailure) playback.ReportBackgroundFailure = true;
            if (playback.Cleanup != null) return playback.Cleanup;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            playback.Cleanup = completion.Task;
            playback.Handle?.Detach(completion.Task);
            _ = CleanupAsync(playback, completion);
            return completion.Task;
        }

        private async Task CleanupAsync(Playback playback, TaskCompletionSource<bool> completion)
        {
            var errors = new List<Exception>();
            try
            {
                if (playback.Voice == null)
                {
                    try { playback.Voice = await playback.Creation; }
                    catch { /* The PlayAsync task reports the creation failure. */ }
                }
                VerifyThread();
                if (playback.Voice != null)
                {
                    try { Invoke(playback.Voice.Stop); }
                    catch (Exception error) { errors.Add(error); }
                    try
                    {
                        if (playback.Voice is IAsyncDisposable asyncVoice)
                        {
                            Task disposal = null;
                            Invoke(() => disposal = asyncVoice.DisposeAsync().AsTask());
                            await disposal;
                            VerifyThread();
                        }
                        else Invoke(playback.Voice.Dispose);
                    }
                    catch (Exception error) { errors.Add(error); }
                    playback.Voice = null;
                }
                try { await playback.Scope.DisposeAsync(); }
                catch (Exception error) { errors.Add(error); }
            }
            catch (Exception error) { errors.Add(error); }
            finally
            {
                playback.Cancellation?.Dispose();
                playback.Cancellation = null;
                _playbacks.Remove(playback);
                if (errors.Count == 0) completion.TrySetResult(true);
                else
                {
                    var failure = new AggregateException("Audio playback cleanup reported errors.", errors);
                    // Record before completing the Task/removing ownership is externally visible;
                    // shutdown cannot race a deferred observer and lose this cleanup failure.
                    if (playback.ReportBackgroundFailure) _backgroundErrors.Add(failure);
                    completion.TrySetException(failure);
                }
            }
        }

        private static async Task ObserveBackgroundAsync(Task task)
        {
            try { await task; }
            catch { /* Cleanup records background failures before its Task completes. */ }
        }

        private void ChangeHostPause(bool paused)
        {
            var errors = new List<Exception>();
            foreach (var playback in _playbacks)
            {
                if (playback.Voice == null || playback.Cleanup != null) continue;
                bool wasPaused = playback.IsPaused;
                playback.HostPaused = paused && playback.Request.PauseWithHost;
                try { ApplyPause(playback, wasPaused); }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count != 0) throw new AggregateException("Audio pause operations reported errors.", errors);
        }

        private void ApplyPause(Playback playback, bool wasPaused)
        {
            if (wasPaused == playback.IsPaused) return;
            if (playback.IsPaused) Invoke(playback.Voice.Pause);
            else Invoke(playback.Voice.Resume);
        }

        private void ApplyVolumes(string bus)
        {
            var errors = new List<Exception>();
            foreach (var playback in _playbacks)
            {
                if (playback.Voice == null || playback.Cleanup != null || (bus != null && playback.Request.Bus != bus)) continue;
                try { Invoke(() => playback.Voice.SetVolume(EffectiveVolume(playback))); }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count != 0) throw new AggregateException("Audio volume operations reported errors.", errors);
        }

        private float EffectiveVolume(Playback playback)
        {
            var bus = _buses[playback.Request.Bus];
            return _masterMuted || bus.Muted ? 0 : _masterVolume * bus.Volume * playback.Volume;
        }
        private int CountBus(string bus)
        { int count = 0; foreach (var playback in _playbacks) if (playback.Request.Bus == bus) count++; return count; }
        private Bus GetBus(string name)
        { if (name == null || !_buses.TryGetValue(name, out var bus)) throw new ArgumentException("Unknown audio bus: " + name, nameof(name)); return bus; }
        private List<Exception> DrainErrors()
        { var errors = new List<Exception>(_backgroundErrors); _backgroundErrors.Clear(); return errors; }
        private void Invoke(Action action)
        { _inBackend = true; try { action(); } finally { _inBackend = false; } }
        private void VerifyPlayback(Playback playback)
        { VerifyOpen(); if (playback.Cleanup != null || !_playbacks.Contains(playback)) throw new ObjectDisposedException(nameof(AudioHandle)); }
        private void VerifyThread()
        { if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Audio calls and continuations must remain on the creating thread."); }
        private void VerifyOpen()
        {
            VerifyThread();
            if (_inBackend) throw new InvalidOperationException("Audio backend callbacks cannot reenter the service.");
            if (_closing) throw new ObjectDisposedException(nameof(AudioService));
        }
        internal static void ValidateVolume(float volume, string parameter)
        { if (float.IsNaN(volume) || volume < 0 || volume > 1) throw new ArgumentOutOfRangeException(parameter); }

        private static async Task<T> WaitForCallerAsync<T>(Task<T> task, CancellationToken token)
        {
            var cancellation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => cancellation.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, cancellation.Task) != task) throw new OperationCanceledException(token);
                token.ThrowIfCancellationRequested();
                return await task;
            }
        }
    }

    /// <summary>Represents a handle for controlling an active audio playback.</summary>
    public sealed class AudioHandle : IAsyncDisposable
    {
        private AudioService _service;
        private AudioService.Playback _playback;
        private Task _stopTask;
        internal AudioHandle(AudioService service, AudioService.Playback playback, AudioRequest request)
        { _service = service; _playback = playback; Key = request.Key; Bus = request.Bus; }
        /// <summary>Gets the unique identifier of this playback handle.</summary>
        public string Id { get; } = Guid.NewGuid().ToString("N");
        /// <summary>Gets the audio asset key associated with this playback.</summary>
        public string Key { get; }
        /// <summary>Gets the audio bus name associated with this playback.</summary>
        public string Bus { get; }
        /// <summary>Gets the current playback state.</summary>
        public AudioPlaybackState State => _service == null ? AudioPlaybackState.Stopped : _service.GetState(_playback);
        /// <summary>Sets the per-track volume in the range [0, 1] and cancels any active fade.</summary>
        public void SetVolume(float volume) { Service.SetTrackVolume(_playback, volume); }
        /// <summary>Smoothly fades the per-track volume toward <paramref name="targetVolume"/> over <paramref name="durationSeconds"/>.</summary>
        public void FadeVolume(float targetVolume, float durationSeconds, bool stopOnComplete = false)
        { Service.FadeTrackVolume(_playback, targetVolume, durationSeconds, stopOnComplete); }
        /// <summary>Updates the 3D spatial position and attenuation settings for this playback when supported by the backend.</summary>
        public void SetSpatial(SpatialAudioSettings spatial) { Service.SetTrackSpatial(_playback, spatial); }
        /// <summary>Pauses this playback.</summary>
        public void Pause() { Service.SetUserPause(_playback, true); }
        /// <summary>Resumes this playback if not paused by the host.</summary>
        public void Resume() { Service.SetUserPause(_playback, false); }
        /// <summary>Stops playback and asynchronously releases its voice and resources.</summary>
        public Task StopAsync() => _stopTask ?? Service.StopAsync(_playback);
        /// <summary>Stops and disposes this playback handle.</summary>
        public ValueTask DisposeAsync() => new ValueTask(StopAsync());
        private AudioService Service => _service ?? throw new ObjectDisposedException(nameof(AudioHandle));
        internal bool TryGetPlayback(AudioService expectedService, out AudioService.Playback playback)
        {
            if (ReferenceEquals(_service, expectedService) && _playback != null)
            {
                playback = _playback;
                return true;
            }
            playback = null;
            return false;
        }
        internal void Detach(Task stopTask) { _stopTask = stopTask; _service = null; _playback = null; }
    }

    /// <summary>Integrates an <see cref="AudioService"/> into a game host lifecycle.</summary>
    public sealed class AudioModule : GameModule, IGameMaintenanceModule
    {
        private readonly AudioService _audio;
        private readonly IReadOnlyCollection<string> _dependencies;
        /// <summary>Initializes an audio module depending on the default <c>resources</c> module.</summary>
        public AudioModule(AudioService audio) : this(audio, new[] { "resources" }) { }
        /// <summary>Pass an explicit empty array for a ResourceStore owned outside this host.</summary>
        public AudioModule(AudioService audio, params string[] dependencies)
        {
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _dependencies = new List<string>(dependencies ?? Array.Empty<string>()).AsReadOnly();
        }
        /// <summary>Gets the module identifier (<c>audio</c>).</summary>
        public override string Id => "audio";
        /// <summary>Gets the module dependency identifiers.</summary>
        public override IReadOnlyCollection<string> Dependencies => _dependencies;
        /// <summary>Registers the audio service in the host context.</summary>
        public override Task StartAsync(GameContext context, CancellationToken cancellationToken)
        { context.Services.Register(_audio); return Task.CompletedTask; }
        /// <summary>Ticks the audio service to advance fades, release finished voices, and report cleanup errors.</summary>
        public override void Tick(GameContext context, double deltaSeconds) { _audio.Tick(deltaSeconds); }
        /// <summary>Maintains the audio service during paused or background maintenance ticks.</summary>
        public void Maintain(GameContext context) { _audio.Tick(); }
        /// <summary>Pauses host-managed audio playbacks.</summary>
        public override Task PauseAsync(GameContext context, CancellationToken cancellationToken)
        { _audio.Pause(); return Task.CompletedTask; }
        /// <summary>Resumes host-managed audio playbacks.</summary>
        public override Task ResumeAsync(GameContext context, CancellationToken cancellationToken)
        { _audio.Resume(); return Task.CompletedTask; }
        /// <summary>Disposes the audio service when the module stops.</summary>
        public override Task StopAsync(GameContext context, CancellationToken cancellationToken) => _audio.DisposeAsync().AsTask();
    }
}
