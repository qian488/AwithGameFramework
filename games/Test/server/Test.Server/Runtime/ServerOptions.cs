using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Test.Server
{
    internal sealed class ServerOptions
    {
        public int TickRate { get; set; } = 30;
        public int DispatchBudgetPerTick { get; set; } = 64;
        public int OnlineProbePort { get; set; }
        public int PvpPort { get; set; }
        public int DuelPort { get; set; }
        public string DuelProfileDirectory { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AwithGameFrame", "Test", "DuelProfiles");
        public string PvpTournamentDirectory { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AwithGameFrame", "Test", "PvpTournaments");
        public string PvpReplayEvidenceDirectory { get; set; }
        public int ScorePort { get; set; }
        public string ScoreDirectory { get; set; }
        public bool DropFirstScoreConfirmation { get; set; }
        public string TlsCertificatePath { get; set; }
        public string TlsCertificatePasswordEnvironmentVariable { get; set; }
        public string AuthTokenEnvironmentVariable { get; set; }
        public int MaxConcurrentWebSockets { get; set; } = 128;

        internal static ServerOptions Load(string[] args, out double? runForSeconds, out string verifyTournament)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "server.json");
            runForSeconds = null;
            verifyTournament = null;
            for (int i = 0; i < args.Length; i++)
            {
                string key = args[i];
                if (i + 1 >= args.Length) throw new ArgumentException($"Missing value for '{key}'.");
                string value = args[++i];
                switch (key)
                {
                    case "--config": path = Path.GetFullPath(value); break;
                    case "--verify-pvp-tournament": verifyTournament = value; break;
                    case "--run-for-seconds":
                        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                            || !double.IsFinite(seconds) || seconds <= 0)
                            throw new ArgumentException("--run-for-seconds must be a finite positive number.");
                        runForSeconds = seconds;
                        break;
                    default: throw new ArgumentException($"Unknown option '{key}'.");
                }
            }

            var options = JsonSerializer.Deserialize<ServerOptions>(File.ReadAllText(path), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
            }) ?? throw new InvalidDataException("Server configuration cannot be null.");
            if (options.TickRate < 1 || options.TickRate > 240)
                throw new InvalidDataException("TickRate must be between 1 and 240.");
            if (options.DispatchBudgetPerTick < 1 || options.DispatchBudgetPerTick > 65536)
                throw new InvalidDataException("DispatchBudgetPerTick must be between 1 and 65536.");
            if (options.OnlineProbePort < 0 || options.OnlineProbePort > 65535)
                throw new InvalidDataException("OnlineProbePort must be zero (disabled) or a valid TCP port.");
            if (options.PvpPort < 0 || options.PvpPort > 65535)
                throw new InvalidDataException("PvpPort must be zero (disabled) or a valid TCP port.");
            if (options.PvpPort != 0 && options.PvpPort == options.OnlineProbePort)
                throw new InvalidDataException("PvpPort must be distinct from OnlineProbePort.");
            if (options.PvpPort != 0 && string.IsNullOrWhiteSpace(options.PvpTournamentDirectory))
                throw new InvalidDataException("PvpTournamentDirectory must be set when PvP is enabled.");
            if (options.PvpReplayEvidenceDirectory != null)
            {
                if (string.IsNullOrWhiteSpace(options.PvpReplayEvidenceDirectory))
                    throw new InvalidDataException("PvpReplayEvidenceDirectory cannot be empty.");
                options.PvpReplayEvidenceDirectory = Path.GetFullPath(options.PvpReplayEvidenceDirectory, Path.GetDirectoryName(path));
            }
            if (options.ScorePort < 0 || options.ScorePort > 65535 ||
                options.ScorePort != 0 && (options.ScorePort == options.OnlineProbePort || options.ScorePort == options.PvpPort || string.IsNullOrWhiteSpace(options.ScoreDirectory)))
                throw new InvalidDataException("ScorePort needs a distinct TCP port and a score directory.");
            if (options.DuelPort < 0 || options.DuelPort > 65535 ||
                options.DuelPort != 0 && (options.DuelPort == options.OnlineProbePort ||
                    options.DuelPort == options.PvpPort || options.DuelPort == options.ScorePort))
                throw new InvalidDataException("DuelPort must be zero (disabled) or a distinct TCP port.");
            if (string.IsNullOrWhiteSpace(options.DuelProfileDirectory))
                throw new InvalidDataException("DuelProfileDirectory cannot be empty.");
            options.DuelProfileDirectory = Path.GetFullPath(options.DuelProfileDirectory, Path.GetDirectoryName(path));
            if (options.MaxConcurrentWebSockets < 1 || options.MaxConcurrentWebSockets > 65535)
                throw new InvalidDataException("MaxConcurrentWebSockets must be between 1 and 65535.");
            if (options.AuthTokenEnvironmentVariable != null && options.TlsCertificatePath == null)
                throw new InvalidDataException("AuthTokenEnvironmentVariable requires TlsCertificatePath.");
            if (options.TlsCertificatePath != null)
                options.TlsCertificatePath = Path.GetFullPath(options.TlsCertificatePath, Path.GetDirectoryName(path));
            else if (options.TlsCertificatePasswordEnvironmentVariable != null)
                throw new InvalidDataException("TlsCertificatePasswordEnvironmentVariable requires TlsCertificatePath.");
            return options;
        }
    }
}
