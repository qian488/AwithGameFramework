using System;
using System.Collections.Generic;
using AwithGameFrame.Gameplay.Stats;

namespace AwithGameFrame.Gameplay.Effects
{
    /// <summary>Defines how re-applying an already active status effect behaves.</summary>
    public enum StatusStackPolicy
    {
        /// <summary>Keeps current stacks and resets remaining duration to the spec duration.</summary>
        RefreshDuration = 0,
        /// <summary>Increments stacks up to MaxStacks and resets remaining duration.</summary>
        AddStackAndRefresh = 1,
        /// <summary>Extends remaining duration by the spec duration without adding stacks.</summary>
        ExtendDuration = 2,
        /// <summary>Ignores the re-application while the effect is already active.</summary>
        IgnoreIfPresent = 3
    }

    /// <summary>Immutable descriptor of a status effect (buff, debuff, aura, or stance).</summary>
    public sealed class StatusEffectSpec
    {
        /// <summary>Initializes a status effect specification.</summary>
        public StatusEffectSpec(
            string id,
            double durationSeconds,
            int maxStacks = 1,
            StatusStackPolicy stackPolicy = StatusStackPolicy.RefreshDuration,
            IReadOnlyList<string> tags = null,
            IReadOnlyList<StatModifier> modifiersPerStack = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Status effect ID cannot be empty.", nameof(id));
            if (double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            if (maxStacks <= 0) throw new ArgumentOutOfRangeException(nameof(maxStacks));
            if (!Enum.IsDefined(typeof(StatusStackPolicy), stackPolicy))
                throw new ArgumentOutOfRangeException(nameof(stackPolicy));

            Id = id;
            DurationSeconds = durationSeconds;
            MaxStacks = maxStacks;
            StackPolicy = stackPolicy;
            Tags = tags == null ? Array.Empty<string>() : new List<string>(tags).AsReadOnly();
            ModifiersPerStack = modifiersPerStack == null
                ? Array.Empty<StatModifier>()
                : new List<StatModifier>(modifiersPerStack).AsReadOnly();
        }

        /// <summary>Gets the unique effect identifier.</summary>
        public string Id { get; }

        /// <summary>Gets the duration in seconds; 0 represents a permanent effect until explicitly removed.</summary>
        public double DurationSeconds { get; }

        /// <summary>Gets the maximum stack count.</summary>
        public int MaxStacks { get; }

        /// <summary>Gets the re-application stacking policy.</summary>
        public StatusStackPolicy StackPolicy { get; }

        /// <summary>Gets classification tags (e.g. <c>buff</c>, <c>debuff</c>, <c>poison</c>) used for dispel queries.</summary>
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Gets stat modifiers applied per stack when bound to a <see cref="StatCollection"/>.</summary>
        public IReadOnlyList<StatModifier> ModifiersPerStack { get; }

        /// <summary>Gets a value indicating whether this effect has no automatic expiration.</summary>
        public bool IsPermanent => DurationSeconds <= 0;
    }

    /// <summary>Read-only snapshot of an active status effect instance.</summary>
    public sealed class ActiveStatusEffect
    {
        internal ActiveStatusEffect(StatusEffectSpec spec, int stacks, double remainingSeconds, string sourceId)
        {
            Spec = spec;
            Stacks = stacks;
            RemainingSeconds = remainingSeconds;
            SourceId = sourceId;
        }

        /// <summary>Gets the specification of this effect.</summary>
        public StatusEffectSpec Spec { get; }

        /// <summary>Gets the current stack count.</summary>
        public int Stacks { get; }

        /// <summary>Gets the remaining duration in seconds (0 for permanent effects).</summary>
        public double RemainingSeconds { get; }

        /// <summary>Gets the optional source identifier of the latest application.</summary>
        public string SourceId { get; }
    }

    /// <summary>
    /// Deterministic status effect container supporting stacking policies, tag-based dispel,
    /// expiration ticking, and automatic synchronization with an optional <see cref="StatCollection"/>.
    /// </summary>
    public sealed class StatusEffectContainer
    {
        private sealed class Entry
        {
            internal StatusEffectSpec Spec;
            internal int Stacks;
            internal double RemainingSeconds;
            internal string SourceId;
            internal string StatSourceKey;
        }

        private readonly StatCollection _stats;
        private readonly List<Entry> _ordered = new List<Entry>();
        private readonly Dictionary<string, Entry> _byId = new Dictionary<string, Entry>(StringComparer.Ordinal);

        /// <summary>Initializes a status effect container optionally synchronized with <paramref name="stats"/>.</summary>
        public StatusEffectContainer(StatCollection stats = null)
        {
            _stats = stats;
        }

        /// <summary>Gets the number of active effects.</summary>
        public int Count => _ordered.Count;

        /// <summary>Raised when an effect is newly applied or updated.</summary>
        public event Action<ActiveStatusEffect> Applied;

        /// <summary>Raised when an effect is explicitly removed or dispelled.</summary>
        public event Action<ActiveStatusEffect> Removed;

        /// <summary>Raised when a timed effect expires during <see cref="Tick"/>.</summary>
        public event Action<ActiveStatusEffect> Expired;

        /// <summary>Applies <paramref name="spec"/> according to its stacking policy and returns the updated snapshot.</summary>
        public ActiveStatusEffect Apply(StatusEffectSpec spec, int stacks = 1, string sourceId = null)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (stacks <= 0) throw new ArgumentOutOfRangeException(nameof(stacks));

            string source = sourceId ?? string.Empty;
            if (!_byId.TryGetValue(spec.Id, out var entry))
            {
                entry = new Entry
                {
                    Spec = spec,
                    Stacks = Math.Min(spec.MaxStacks, stacks),
                    RemainingSeconds = spec.DurationSeconds,
                    SourceId = source,
                    StatSourceKey = "status:" + spec.Id
                };
                _ordered.Add(entry);
                _byId.Add(spec.Id, entry);
                SyncStats(entry);
                ActiveStatusEffect snapshot = Snapshot(entry);
                Applied?.Invoke(snapshot);
                return snapshot;
            }

            switch (spec.StackPolicy)
            {
                case StatusStackPolicy.IgnoreIfPresent:
                    return Snapshot(entry);
                case StatusStackPolicy.RefreshDuration:
                    entry.Spec = spec;
                    entry.RemainingSeconds = spec.DurationSeconds;
                    entry.SourceId = source;
                    break;
                case StatusStackPolicy.AddStackAndRefresh:
                    entry.Spec = spec;
                    entry.Stacks = Math.Min(spec.MaxStacks, entry.Stacks + stacks);
                    entry.RemainingSeconds = spec.DurationSeconds;
                    entry.SourceId = source;
                    break;
                case StatusStackPolicy.ExtendDuration:
                    entry.Spec = spec;
                    if (!spec.IsPermanent) entry.RemainingSeconds += spec.DurationSeconds;
                    entry.SourceId = source;
                    break;
            }

            SyncStats(entry);
            ActiveStatusEffect updated = Snapshot(entry);
            Applied?.Invoke(updated);
            return updated;
        }

        /// <summary>Returns whether an effect with <paramref name="effectId"/> is active.</summary>
        public bool Has(string effectId)
        {
            if (string.IsNullOrWhiteSpace(effectId)) throw new ArgumentException("Effect ID cannot be empty.", nameof(effectId));
            return _byId.ContainsKey(effectId);
        }

        /// <summary>Gets the active stack count of <paramref name="effectId"/>, or 0 if inactive.</summary>
        public int GetStacks(string effectId)
        {
            if (string.IsNullOrWhiteSpace(effectId)) throw new ArgumentException("Effect ID cannot be empty.", nameof(effectId));
            return _byId.TryGetValue(effectId, out var entry) ? entry.Stacks : 0;
        }

        /// <summary>Gets a snapshot of all currently active status effects in application order.</summary>
        public IReadOnlyList<ActiveStatusEffect> GetAll()
        {
            var list = new List<ActiveStatusEffect>(_ordered.Count);
            for (int i = 0; i < _ordered.Count; i++)
                list.Add(Snapshot(_ordered[i]));
            return list.AsReadOnly();
        }

        /// <summary>Explicitly removes an active status effect by identifier.</summary>
        public bool Remove(string effectId)
        {
            if (string.IsNullOrWhiteSpace(effectId)) throw new ArgumentException("Effect ID cannot be empty.", nameof(effectId));
            if (!_byId.TryGetValue(effectId, out var entry)) return false;

            RemoveInternal(entry, expired: false);
            return true;
        }

        /// <summary>Removes all active effects carrying <paramref name="tag"/> and returns the count removed.</summary>
        public int DispelByTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) throw new ArgumentException("Tag cannot be empty.", nameof(tag));
            var matches = new List<Entry>();
            for (int i = 0; i < _ordered.Count; i++)
            {
                Entry candidate = _ordered[i];
                for (int t = 0; t < candidate.Spec.Tags.Count; t++)
                {
                    if (string.Equals(candidate.Spec.Tags[t], tag, StringComparison.Ordinal))
                    {
                        matches.Add(candidate);
                        break;
                    }
                }
            }
            for (int i = 0; i < matches.Count; i++)
                RemoveInternal(matches[i], expired: false);
            return matches.Count;
        }

        /// <summary>Removes all active effects and clears their synchronized stat modifiers.</summary>
        public void Clear()
        {
            if (_ordered.Count == 0) return;
            var all = new List<Entry>(_ordered);
            for (int i = 0; i < all.Count; i++)
                RemoveInternal(all[i], expired: false);
        }

        /// <summary>Advances timed effects by <paramref name="deltaSeconds"/> and expires any that reach zero.</summary>
        public void Tick(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (deltaSeconds <= 0 || _ordered.Count == 0) return;

            List<Entry> expired = null;
            for (int i = 0; i < _ordered.Count; i++)
            {
                Entry entry = _ordered[i];
                if (entry.Spec.IsPermanent) continue;
                entry.RemainingSeconds -= deltaSeconds;
                if (entry.RemainingSeconds <= 0)
                {
                    entry.RemainingSeconds = 0;
                    if (expired == null) expired = new List<Entry>();
                    expired.Add(entry);
                }
            }

            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++)
                RemoveInternal(expired[i], expired: true);
        }

        private void RemoveInternal(Entry entry, bool expired)
        {
            _byId.Remove(entry.Spec.Id);
            _ordered.Remove(entry);
            _stats?.RemoveModifiersBySource(entry.StatSourceKey);
            ActiveStatusEffect snapshot = Snapshot(entry);
            if (expired) Expired?.Invoke(snapshot);
            else Removed?.Invoke(snapshot);
        }

        private void SyncStats(Entry entry)
        {
            if (_stats == null) return;
            _stats.RemoveModifiersBySource(entry.StatSourceKey);
            IReadOnlyList<StatModifier> mods = entry.Spec.ModifiersPerStack;
            for (int i = 0; i < mods.Count; i++)
            {
                StatModifier template = mods[i];
                float scaledValue = template.Mode == StatModifierMode.Override
                    ? template.Value
                    : template.Value * entry.Stacks;
                string id = entry.StatSourceKey + ":" + template.Id;
                _stats.AddOrReplaceModifier(new StatModifier(
                    id,
                    template.StatKey,
                    template.Mode,
                    scaledValue,
                    entry.StatSourceKey,
                    template.Priority));
            }
        }

        private static ActiveStatusEffect Snapshot(Entry entry)
            => new ActiveStatusEffect(entry.Spec, entry.Stacks, entry.RemainingSeconds, entry.SourceId);
    }
}
