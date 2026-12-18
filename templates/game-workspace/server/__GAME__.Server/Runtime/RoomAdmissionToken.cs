using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace __GAME__.Server
{
    /// <summary>Verified claims extracted from a signed room admission token.</summary>
    internal sealed class RoomAdmissionClaim
    {
        public RoomAdmissionClaim(string roomId, string playerId, int seat, DateTimeOffset expiresUtc)
        {
            RoomId = roomId;
            PlayerId = playerId;
            Seat = seat;
            ExpiresUtc = expiresUtc;
        }

        public string RoomId { get; }
        public string PlayerId { get; }
        public int Seat { get; }
        public DateTimeOffset ExpiresUtc { get; }
    }

    /// <summary>
    /// Lightweight HMAC-SHA256 admission token issuer and constant-time verifier for authenticating
    /// real-time room join requests before routing them into a <see cref="ShardedGameHostPool"/>.
    /// </summary>
    internal static class RoomAdmissionToken
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static string Issue(string roomId, string playerId, int seat, DateTimeOffset expiresUtc, byte[] secret)
        {
            ValidateField(roomId, nameof(roomId));
            ValidateField(playerId, nameof(playerId));
            if (seat < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(seat), "Seat index cannot be negative.");
            }

            ValidateSecret(secret);
            long expiresUnix = expiresUtc.ToUniversalTime().ToUnixTimeSeconds();
            string payload = string.Join("|", roomId, playerId, seat.ToString(CultureInfo.InvariantCulture), expiresUnix.ToString(CultureInfo.InvariantCulture));
            byte[] payloadBytes = Utf8.GetBytes(payload);
            byte[] signature = ComputeHmac(payloadBytes, secret);
            return ToBase64Url(payloadBytes) + "." + ToBase64Url(signature);
        }

        public static bool TryVerify(string token, byte[] secret, DateTimeOffset utcNow, out RoomAdmissionClaim claim)
        {
            claim = null;
            if (string.IsNullOrWhiteSpace(token) || secret == null || secret.Length < 16)
            {
                return false;
            }

            int dot = token.IndexOf('.');
            if (dot <= 0 || dot != token.LastIndexOf('.') || dot == token.Length - 1)
            {
                return false;
            }

            byte[] payloadBytes;
            byte[] providedSig;
            try
            {
                payloadBytes = FromBase64Url(token.Substring(0, dot));
                providedSig = FromBase64Url(token.Substring(dot + 1));
            }
            catch (FormatException)
            {
                return false;
            }

            byte[] expectedSig = ComputeHmac(payloadBytes, secret);
            if (!CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
            {
                return false;
            }

            string payload;
            try
            {
                payload = Utf8.GetString(payloadBytes);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            string[] parts = payload.Split('|');
            if (parts.Length != 4)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            {
                return false;
            }

            if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int seat) ||
                !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long expiresUnix))
            {
                return false;
            }

            DateTimeOffset expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expiresUnix);
            if (utcNow.ToUniversalTime() >= expiresUtc)
            {
                return false;
            }

            claim = new RoomAdmissionClaim(parts[0], parts[1], seat, expiresUtc);
            return true;
        }

        private static byte[] ComputeHmac(byte[] data, byte[] secret)
        {
            using var hmac = new HMACSHA256(secret);
            return hmac.ComputeHash(data);
        }

        private static void ValidateField(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Contains('|'))
            {
                throw new ArgumentException("Field must be non-empty and cannot contain '|'.", paramName);
            }
        }

        private static void ValidateSecret(byte[] secret)
        {
            if (secret == null || secret.Length < 16)
            {
                throw new ArgumentException("Admission signing secret must be at least 16 bytes.", nameof(secret));
            }
        }

        private static string ToBase64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] FromBase64Url(string text)
        {
            string padded = text.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2:
                    padded += "==";
                    break;
                case 3:
                    padded += "=";
                    break;
                case 1:
                    throw new FormatException("Invalid Base64Url length.");
            }

            return Convert.FromBase64String(padded);
        }
    }
}
