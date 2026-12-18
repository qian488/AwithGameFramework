using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace AwithGameFrame.Core.Replay
{
    /// <summary>Deterministic hashing and rule-fingerprint helpers built on BCL cryptography.</summary>
    public static class DeterministicDigest
    {
        /// <summary>Combines a rules version tag and initial state hash into a canonical fingerprint.</summary>
        public static string CombineFingerprint(string rulesVersion, string stateHash)
        {
            if (string.IsNullOrWhiteSpace(rulesVersion))
                throw new ArgumentException("A non-empty rules version is required.", nameof(rulesVersion));
            if (string.IsNullOrWhiteSpace(stateHash))
                throw new ArgumentException("A non-empty state hash is required.", nameof(stateHash));
            return rulesVersion + ":" + stateHash;
        }

        /// <summary>Computes a lowercase hexadecimal SHA-256 digest of the UTF-8 encoding of <paramref name="utf8Text"/>.</summary>
        public static string Sha256Hex(string utf8Text)
        {
            if (utf8Text == null) throw new ArgumentNullException(nameof(utf8Text));
            return Sha256Hex(Encoding.UTF8.GetBytes(utf8Text));
        }

        /// <summary>Computes a Base64-encoded SHA-256 digest of the UTF-8 encoding of <paramref name="utf8Text"/>.</summary>
        public static string Sha256Base64(string utf8Text)
        {
            if (utf8Text == null) throw new ArgumentNullException(nameof(utf8Text));
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(utf8Text)));
        }

        /// <summary>Computes a lowercase hexadecimal SHA-256 digest of <paramref name="bytes"/>.</summary>
        public static string Sha256Hex(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
        }
    }

    /// <summary>Describes the first detected divergence when replaying a deterministic simulation log.</summary>
    public sealed class ReplayDivergence
    {
        /// <summary>Initializes a new divergence report.</summary>
        public ReplayDivergence(
            string reason,
            int expectedTick,
            int? recordedTick,
            int simulatedTick,
            string expectedHash,
            string actualHash,
            string detail = null)
        {
            Reason = string.IsNullOrWhiteSpace(reason) ? throw new ArgumentException("A divergence reason is required.", nameof(reason)) : reason;
            ExpectedTick = expectedTick;
            RecordedTick = recordedTick;
            SimulatedTick = simulatedTick;
            ExpectedHash = expectedHash;
            ActualHash = actualHash;
            Detail = detail;
        }

        /// <summary>Gets the machine-readable divergence category (for example, NonContinuousTick or StateMismatch).</summary>
        public string Reason { get; }

        /// <summary>Gets the tick index expected by the verifier when the mismatch occurred.</summary>
        public int ExpectedTick { get; }

        /// <summary>Gets the tick recorded in the input frame, if present.</summary>
        public int? RecordedTick { get; }

        /// <summary>Gets the simulation's actual tick at the time of divergence.</summary>
        public int SimulatedTick { get; }

        /// <summary>Gets the hash recorded in the replay log.</summary>
        public string ExpectedHash { get; }

        /// <summary>Gets the hash produced by the local simulation.</summary>
        public string ActualHash { get; }

        /// <summary>Gets optional diagnostic detail for logging or inspection.</summary>
        public string Detail { get; }

        /// <summary>Returns a concise single-line diagnostic summary of this divergence.</summary>
        public override string ToString()
        {
            string recorded = RecordedTick.HasValue ? RecordedTick.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
            string summary = $"[{Reason}] expectedTick={ExpectedTick} recordedTick={recorded} simulatedTick={SimulatedTick} expectedHash={ExpectedHash ?? "<null>"} actualHash={ActualHash ?? "<null>"}";
            return string.IsNullOrWhiteSpace(Detail) ? summary : summary + " detail=" + Detail;
        }
    }

    /// <summary>Bounded append-only frame log paired with format version and rules fingerprint metadata.</summary>
    public sealed class ReplayLog<TFrame> where TFrame : class
    {
        private readonly List<TFrame> frames;

        /// <summary>Initializes a bounded replay log with the specified metadata and capacity.</summary>
        public ReplayLog(int formatVersion, string rulesFingerprint, int maxFrames)
        {
            if (formatVersion <= 0) throw new ArgumentOutOfRangeException(nameof(formatVersion));
            if (string.IsNullOrWhiteSpace(rulesFingerprint))
                throw new ArgumentException("A rules fingerprint is required.", nameof(rulesFingerprint));
            if (maxFrames <= 0) throw new ArgumentOutOfRangeException(nameof(maxFrames));
            FormatVersion = formatVersion;
            RulesFingerprint = rulesFingerprint;
            MaxFrames = maxFrames;
            frames = new List<TFrame>();
            Frames = frames.AsReadOnly();
        }

        /// <summary>Gets the schema version of the replay format.</summary>
        public int FormatVersion { get; }

        /// <summary>Gets the rules fingerprint against which frames were recorded.</summary>
        public string RulesFingerprint { get; }

        /// <summary>Gets the maximum frame capacity before appends are rejected.</summary>
        public int MaxFrames { get; }

        /// <summary>Gets a read-only view of the recorded frames in append order.</summary>
        public IReadOnlyList<TFrame> Frames { get; }

        /// <summary>Gets the current number of recorded frames.</summary>
        public int Count => frames.Count;

        /// <summary>Gets whether the log has reached <see cref="MaxFrames"/>.</summary>
        public bool IsFull => frames.Count >= MaxFrames;

        /// <summary>Gets the number of frames rejected by <see cref="TryAppend"/> after reaching <see cref="MaxFrames"/>.</summary>
        public int DroppedCount { get; private set; }

        /// <summary>Gets whether one or more frames were dropped due to capacity limits.</summary>
        public bool IsTruncated => DroppedCount > 0;

        /// <summary>Appends <paramref name="frame"/> if capacity remains; returns false and increments <see cref="DroppedCount"/> when full.</summary>
        public bool TryAppend(TFrame frame)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (frames.Count >= MaxFrames)
            {
                DroppedCount++;
                return false;
            }
            frames.Add(frame);
            return true;
        }

        /// <summary>Returns an immutable array copy of the currently recorded frames.</summary>
        public IReadOnlyList<TFrame> Snapshot() => Array.AsReadOnly(frames.ToArray());
    }

    /// <summary>
    /// Tracks monotonic simulation ticks and state digests across deterministic replay verification,
    /// supporting both continuous per-tick logs and sparse command-tick logs.
    /// </summary>
    public sealed class DeterministicTickVerifier
    {
        /// <summary>Initializes a verifier at <paramref name="initialTick"/> with <paramref name="initialStateHash"/>.</summary>
        public DeterministicTickVerifier(int initialTick, string initialStateHash)
        {
            if (initialTick < 0) throw new ArgumentOutOfRangeException(nameof(initialTick));
            CurrentTick = initialTick;
            CurrentStateHash = initialStateHash;
        }

        /// <summary>Gets the latest verified simulation tick.</summary>
        public int CurrentTick { get; private set; }

        /// <summary>Gets the state hash after the latest verified step.</summary>
        public string CurrentStateHash { get; private set; }

        /// <summary>Gets the first divergence recorded by this verifier, or null if all verified steps matched.</summary>
        public ReplayDivergence FirstDivergence { get; private set; }

        /// <summary>
        /// Verifies one continuous tick step against <paramref name="recordedTick"/> and <paramref name="expectedHash"/>.
        /// Returns null on match, or a <see cref="ReplayDivergence"/> describing the first error.
        /// </summary>
        public ReplayDivergence VerifyNextTick(
            int? recordedTick,
            string expectedHash,
            Func<int, (bool Valid, string StateHash, string InvalidReason)> stepAndHash)
        {
            if (stepAndHash == null) throw new ArgumentNullException(nameof(stepAndHash));
            int nextTick = CurrentTick + 1;
            if (!recordedTick.HasValue || recordedTick.Value != nextTick)
            {
                return Record(new ReplayDivergence("NonContinuousTick", nextTick, recordedTick, CurrentTick, expectedHash, CurrentStateHash));
            }

            var step = stepAndHash(nextTick);
            if (!step.Valid)
            {
                string reason = string.IsNullOrWhiteSpace(step.InvalidReason) ? "InvalidInput" : step.InvalidReason;
                return Record(new ReplayDivergence(reason, nextTick, recordedTick, CurrentTick, expectedHash, CurrentStateHash));
            }

            CurrentTick = nextTick;
            CurrentStateHash = step.StateHash;
            if (!string.Equals(step.StateHash, expectedHash, StringComparison.Ordinal))
            {
                return Record(new ReplayDivergence("StateMismatch", nextTick, recordedTick, CurrentTick, expectedHash, step.StateHash));
            }

            return null;
        }

        /// <summary>
        /// Advances a sparse-tick simulation to <paramref name="recordedTick"/> (bounded by <paramref name="maxTick"/>),
        /// applies an optional command hook at that tick, and checks the resulting digest against <paramref name="expectedHash"/>.
        /// </summary>
        public ReplayDivergence VerifySparseTick(
            int recordedTick,
            int maxTick,
            string expectedHash,
            Action stepOneTick,
            Func<(bool Valid, string StateHash, string InvalidReason)> applyAndHash)
        {
            if (stepOneTick == null) throw new ArgumentNullException(nameof(stepOneTick));
            if (applyAndHash == null) throw new ArgumentNullException(nameof(applyAndHash));
            if (recordedTick < CurrentTick || recordedTick > maxTick)
            {
                return Record(new ReplayDivergence("TickOutOfRange", CurrentTick, recordedTick, CurrentTick, expectedHash, CurrentStateHash));
            }

            while (CurrentTick < recordedTick)
            {
                stepOneTick();
                CurrentTick++;
            }

            var applied = applyAndHash();
            if (!applied.Valid)
            {
                string reason = string.IsNullOrWhiteSpace(applied.InvalidReason) ? "CommandRejected" : applied.InvalidReason;
                return Record(new ReplayDivergence(reason, recordedTick, recordedTick, CurrentTick, expectedHash, CurrentStateHash));
            }

            CurrentStateHash = applied.StateHash;
            if (!string.Equals(applied.StateHash, expectedHash, StringComparison.Ordinal))
            {
                return Record(new ReplayDivergence("StateMismatch", recordedTick, recordedTick, CurrentTick, expectedHash, applied.StateHash));
            }

            return null;
        }

        private ReplayDivergence Record(ReplayDivergence divergence)
        {
            if (FirstDivergence == null) FirstDivergence = divergence;
            return divergence;
        }
    }
}
