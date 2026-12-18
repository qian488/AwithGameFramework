using System;
using System.Collections.Generic;

namespace AwithGameFrame.Extensions.Presentation
{
    /// <summary>Indicates the visual emphasis of a player-facing notification or toast.</summary>
    public enum NotificationSeverity
    {
        /// <summary>Informational message.</summary>
        Info = 0,
        /// <summary>Positive milestone, unlock, or reward confirmation.</summary>
        Success = 1,
        /// <summary>Non-fatal warning or resource shortage.</summary>
        Warning = 2,
        /// <summary>Failure or blocked operation notice.</summary>
        Error = 3
    }

    /// <summary>Immutable notification payload for toasts and status banners.</summary>
    public sealed class NotificationMessage
    {
        /// <summary>Initializes a notification message.</summary>
        public NotificationMessage(string title, string body = null, NotificationSeverity severity = NotificationSeverity.Info, double durationSeconds = 2.6, string dedupKey = null)
        {
            if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Notification title cannot be empty.", nameof(title));
            if (double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            if (!Enum.IsDefined(typeof(NotificationSeverity), severity))
                throw new ArgumentOutOfRangeException(nameof(severity));

            Title = title;
            Body = body ?? string.Empty;
            Severity = severity;
            DurationSeconds = durationSeconds;
            DedupKey = dedupKey ?? string.Empty;
        }

        /// <summary>Gets the short heading displayed on the toast or banner.</summary>
        public string Title { get; }

        /// <summary>Gets optional secondary details.</summary>
        public string Body { get; }

        /// <summary>Gets the severity level.</summary>
        public NotificationSeverity Severity { get; }

        /// <summary>Gets the display duration in seconds.</summary>
        public double DurationSeconds { get; }

        /// <summary>Gets an optional deduplication key preventing identical notices from stacking.</summary>
        public string DedupKey { get; }
    }

    /// <summary>
    /// Bounded, deterministic queue for sequential toast/banner notifications with optional deduplication.
    /// </summary>
    public sealed class NotificationQueue
    {
        private readonly Queue<NotificationMessage> _pending = new Queue<NotificationMessage>();
        private readonly int _maxPending;
        private double _remaining;

        /// <summary>Initializes a notification queue with a bounded pending capacity.</summary>
        public NotificationQueue(int maxPending = 16)
        {
            if (maxPending <= 0) throw new ArgumentOutOfRangeException(nameof(maxPending));
            _maxPending = maxPending;
        }

        /// <summary>Gets the currently visible notification, or null if idle.</summary>
        public NotificationMessage Active { get; private set; }

        /// <summary>Gets the remaining display time in seconds for <see cref="Active"/>.</summary>
        public double RemainingSeconds => Active == null ? 0 : _remaining;

        /// <summary>Gets the number of queued notifications waiting behind <see cref="Active"/>.</summary>
        public int PendingCount => _pending.Count;

        /// <summary>Raised whenever <see cref="Active"/> changes (including becoming null).</summary>
        public event Action<NotificationMessage> Changed;

        /// <summary>Enqueues a notification, skipping duplicates sharing a non-empty <see cref="NotificationMessage.DedupKey"/>.</summary>
        public bool Enqueue(NotificationMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            if (!string.IsNullOrEmpty(message.DedupKey))
            {
                if (Active != null && string.Equals(Active.DedupKey, message.DedupKey, StringComparison.Ordinal))
                    return false;
                foreach (var item in _pending)
                {
                    if (string.Equals(item.DedupKey, message.DedupKey, StringComparison.Ordinal))
                        return false;
                }
            }

            if (Active == null)
            {
                Show(message);
                return true;
            }

            while (_pending.Count >= _maxPending)
                _pending.Dequeue();
            _pending.Enqueue(message);
            return true;
        }

        /// <summary>Advances the active notification timer and promotes the next pending item when elapsed.</summary>
        public void Tick(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (Active == null || deltaSeconds <= 0) return;

            _remaining -= deltaSeconds;
            if (_remaining <= 0)
                PromoteNext();
        }

        /// <summary>Immediately dismisses the current notification and promotes the next pending one, if any.</summary>
        public void DismissCurrent()
        {
            if (Active == null) return;
            PromoteNext();
        }

        /// <summary>Clears the active and all pending notifications.</summary>
        public void Clear()
        {
            _pending.Clear();
            if (Active == null) return;
            Active = null;
            _remaining = 0;
            Changed?.Invoke(null);
        }

        private void Show(NotificationMessage message)
        {
            Active = message;
            _remaining = message.DurationSeconds;
            Changed?.Invoke(Active);
        }

        private void PromoteNext()
        {
            if (_pending.Count > 0) Show(_pending.Dequeue());
            else
            {
                Active = null;
                _remaining = 0;
                Changed?.Invoke(null);
            }
        }
    }

    /// <summary>Normalized [0, 1] viewport anchor rectangle computed from a device safe area.</summary>
    public readonly struct SafeAreaBounds : IEquatable<SafeAreaBounds>
    {
        /// <summary>Gets full-screen normalized bounds (0, 0) to (1, 1).</summary>
        public static SafeAreaBounds Full { get; } = new SafeAreaBounds(0f, 0f, 1f, 1f);

        /// <summary>Initializes normalized safe-area bounds.</summary>
        public SafeAreaBounds(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        /// <summary>Gets the normalized left anchor in [0, 1].</summary>
        public float MinX { get; }

        /// <summary>Gets the normalized bottom anchor in [0, 1].</summary>
        public float MinY { get; }

        /// <summary>Gets the normalized right anchor in [0, 1].</summary>
        public float MaxX { get; }

        /// <summary>Gets the normalized top anchor in [0, 1].</summary>
        public float MaxY { get; }

        /// <inheritdoc />
        public bool Equals(SafeAreaBounds other)
            => MinX.Equals(other.MinX) && MinY.Equals(other.MinY) && MaxX.Equals(other.MaxX) && MaxY.Equals(other.MaxY);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is SafeAreaBounds other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MinX.GetHashCode();
                hash = (hash * 397) ^ MinY.GetHashCode();
                hash = (hash * 397) ^ MaxX.GetHashCode();
                hash = (hash * 397) ^ MaxY.GetHashCode();
                return hash;
            }
        }

        /// <summary>Compares two <see cref="SafeAreaBounds"/> values for equality.</summary>
        public static bool operator ==(SafeAreaBounds left, SafeAreaBounds right) => left.Equals(right);

        /// <summary>Compares two <see cref="SafeAreaBounds"/> values for inequality.</summary>
        public static bool operator !=(SafeAreaBounds left, SafeAreaBounds right) => !left.Equals(right);
    }

    /// <summary>Pure calculation rules for converting pixel screen safe areas into normalized UI anchor rectangles.</summary>
    public static class SafeAreaRules
    {
        /// <summary>Computes clamped normalized UI anchors from screen dimensions and a safe-area pixel rectangle.</summary>
        public static SafeAreaBounds ComputeNormalizedBounds(int screenWidth, int screenHeight, float safeX, float safeY, float safeWidth, float safeHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0 || safeWidth <= 0f || safeHeight <= 0f)
                return SafeAreaBounds.Full;
            if (float.IsNaN(safeX) || float.IsNaN(safeY) || float.IsNaN(safeWidth) || float.IsNaN(safeHeight))
                return SafeAreaBounds.Full;

            float minX = Clamp01(safeX / screenWidth);
            float minY = Clamp01(safeY / screenHeight);
            float maxX = Clamp01((safeX + safeWidth) / screenWidth);
            float maxY = Clamp01((safeY + safeHeight) / screenHeight);
            if (maxX <= minX || maxY <= minY) return SafeAreaBounds.Full;
            return new SafeAreaBounds(minX, minY, maxX, maxY);
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
