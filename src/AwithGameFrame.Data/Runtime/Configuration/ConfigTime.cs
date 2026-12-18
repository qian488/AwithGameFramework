using System;
using System.Globalization;

namespace AwithGameFrame.Data.Configuration
{
    /// <summary>
    /// Canonical UTC timestamp parsed from configuration data without relying on the local machine timezone.
    /// Naive date-time strings are accepted only when the caller supplies an explicit design/server UTC offset.
    /// </summary>
    public readonly struct ConfigTimestamp : IEquatable<ConfigTimestamp>, IComparable<ConfigTimestamp>
    {
        private static readonly TimeSpan MinOffset = TimeSpan.FromHours(-14);
        private static readonly TimeSpan MaxOffset = TimeSpan.FromHours(14);
        private static readonly string[] NaiveFormats =
        {
            "yyyy-MM-ddTHH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd"
        };

        /// <summary>Gets the canonical UTC timestamp (<see cref="DateTimeOffset.Offset"/> is always zero).</summary>
        public DateTimeOffset Utc { get; }

        /// <summary>Gets the UTC <see cref="DateTime"/> with <see cref="DateTimeKind.Utc"/>.</summary>
        public DateTime UtcDateTime => Utc.UtcDateTime;

        /// <summary>Gets the whole Unix timestamp in seconds since 1970-01-01T00:00:00Z.</summary>
        public long UnixTimeSeconds => Utc.ToUnixTimeSeconds();

        /// <summary>Initializes a new <see cref="ConfigTimestamp"/> normalized to UTC.</summary>
        public ConfigTimestamp(DateTimeOffset value)
        {
            Utc = value.ToUniversalTime();
        }

        /// <summary>Creates a <see cref="ConfigTimestamp"/> from whole Unix epoch seconds.</summary>
        public static ConfigTimestamp FromUnixTimeSeconds(long seconds)
        {
            return new ConfigTimestamp(DateTimeOffset.FromUnixTimeSeconds(seconds));
        }

        /// <summary>Creates a <see cref="ConfigTimestamp"/> from an explicit <see cref="DateTimeOffset"/>.</summary>
        public static ConfigTimestamp FromDateTimeOffset(DateTimeOffset value)
        {
            return new ConfigTimestamp(value);
        }

        /// <summary>
        /// Parses a configuration timestamp string into UTC.
        /// Strings without an explicit offset (<c>Z</c> or <c>+HH:mm</c>/<c>-HH:mm</c>) require <paramref name="defaultOffset"/>.
        /// </summary>
        public static ConfigTimestamp Parse(string text, TimeSpan? defaultOffset = null)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            ValidateOffset(defaultOffset);
            if (!TryParseCore(text, defaultOffset, out ConfigTimestamp result))
            {
                throw new FormatException(
                    $"Invalid configuration timestamp '{text}'. Provide an explicit UTC/offset suffix (e.g. 'Z' or '+08:00') or pass defaultOffset.");
            }

            return result;
        }

        /// <summary>
        /// Attempts to parse a configuration timestamp string into UTC without consulting the local timezone.
        /// </summary>
        public static bool TryParse(string text, out ConfigTimestamp timestamp, TimeSpan? defaultOffset = null)
        {
            ValidateOffset(defaultOffset);
            return TryParseCore(text, defaultOffset, out timestamp);
        }

        /// <summary>
        /// Evaluates whether <paramref name="utcNow"/> falls within the half-open window [<paramref name="startInclusive"/>, <paramref name="endExclusive"/>).
        /// </summary>
        public static bool IsWithinWindow(ConfigTimestamp utcNow, ConfigTimestamp startInclusive, ConfigTimestamp endExclusive)
        {
            if (endExclusive < startInclusive)
            {
                throw new ArgumentException("Window end cannot precede window start.", nameof(endExclusive));
            }

            return utcNow >= startInclusive && utcNow < endExclusive;
        }

        /// <summary>Formats the timestamp as a canonical ISO-8601 UTC string.</summary>
        public string ToIso8601Utc()
        {
            return Utc.Ticks % TimeSpan.TicksPerSecond == 0
                ? Utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                : Utc.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
        }

        /// <inheritdoc />
        public bool Equals(ConfigTimestamp other) => Utc.EqualsExact(other.Utc);

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is ConfigTimestamp other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => Utc.GetHashCode();

        /// <inheritdoc />
        public int CompareTo(ConfigTimestamp other) => Utc.CompareTo(other.Utc);

        /// <inheritdoc />
        public override string ToString() => ToIso8601Utc();

        /// <summary>Determines whether two timestamps represent the same UTC instant.</summary>
        public static bool operator ==(ConfigTimestamp left, ConfigTimestamp right) => left.Equals(right);

        /// <summary>Determines whether two timestamps represent different UTC instants.</summary>
        public static bool operator !=(ConfigTimestamp left, ConfigTimestamp right) => !left.Equals(right);

        /// <summary>Determines whether <paramref name="left"/> precedes <paramref name="right"/>.</summary>
        public static bool operator <(ConfigTimestamp left, ConfigTimestamp right) => left.CompareTo(right) < 0;

        /// <summary>Determines whether <paramref name="left"/> precedes or equals <paramref name="right"/>.</summary>
        public static bool operator <=(ConfigTimestamp left, ConfigTimestamp right) => left.CompareTo(right) <= 0;

        /// <summary>Determines whether <paramref name="left"/> follows <paramref name="right"/>.</summary>
        public static bool operator >(ConfigTimestamp left, ConfigTimestamp right) => left.CompareTo(right) > 0;

        /// <summary>Determines whether <paramref name="left"/> follows or equals <paramref name="right"/>.</summary>
        public static bool operator >=(ConfigTimestamp left, ConfigTimestamp right) => left.CompareTo(right) >= 0;

        private static void ValidateOffset(TimeSpan? offset)
        {
            if (offset.HasValue && (offset.Value < MinOffset || offset.Value > MaxOffset))
            {
                throw new ArgumentOutOfRangeException(nameof(offset), "UTC offset must be between -14:00 and +14:00.");
            }
        }

        private static bool TryParseCore(string text, TimeSpan? defaultOffset, out ConfigTimestamp timestamp)
        {
            timestamp = default;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string trimmed = text.Trim();
            if (HasExplicitOffset(trimmed))
            {
                if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces,
                    out DateTimeOffset parsedExplicit))
                {
                    timestamp = new ConfigTimestamp(parsedExplicit);
                    return true;
                }

                return false;
            }

            if (!defaultOffset.HasValue)
            {
                return false;
            }

            if (DateTime.TryParseExact(
                trimmed,
                NaiveFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime naive))
            {
                var explicitValue = new DateTimeOffset(DateTime.SpecifyKind(naive, DateTimeKind.Unspecified), defaultOffset.Value);
                timestamp = new ConfigTimestamp(explicitValue);
                return true;
            }

            return false;
        }

        private static bool HasExplicitOffset(string text)
        {
            if (text.Length == 0)
            {
                return false;
            }

            char last = text[text.Length - 1];
            if (last == 'Z' || last == 'z')
            {
                return true;
            }

            // Detect trailing +HH:mm, -HH:mm, +HHmm, or -HHmm after a time component (index >= 11).
            int plusIndex = text.LastIndexOf('+');
            int minusIndex = text.LastIndexOf('-');
            int signIndex = Math.Max(plusIndex, minusIndex);
            return signIndex >= 11;
        }
    }
}
