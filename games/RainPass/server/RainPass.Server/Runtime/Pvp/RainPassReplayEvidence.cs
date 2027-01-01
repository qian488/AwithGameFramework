using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using Test.Domain.Combat.Pvp;

namespace Test.Server.Pvp
{
    internal sealed class RainPassReplayEvidence : IDisposable
    {
        private const int SchemaVersion = 1;
        private const int MaximumFileBytes = 8 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        private readonly StreamWriter writer;

        private RainPassReplayEvidence(StreamWriter writer) => this.writer = writer;

        internal static RainPassReplayEvidence Create(string directory, string matchId)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, matchId + ".jsonl");
            var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), Utf8)
            {
                NewLine = "\n"
            };
            try
            {
                var evidence = new RainPassReplayEvidence(writer);
                evidence.Write(new Header("header", SchemaVersion, GameProtocol.Version, matchId,
                    new RainPassReplayVerifier().RulesFingerprint, CurrentBuild()));
                Program.Log("info", "pvp_replay_recording", new { MatchId = matchId, Path = path });
                return evidence;
            }
            catch
            {
                writer.Dispose();
                throw;
            }
        }

        internal void Append(PvpSimulationFrame frame) => Write(new Frame("frame", frame));

        internal void Complete(PvpNetworkSnapshot snapshot, int winner, string reason) =>
            Write(new End("end", snapshot.Tick, snapshot.StateHash, snapshot.Result?.Winner, winner, reason));

        private void Write<T>(T row)
        {
            writer.WriteLine(JsonSerializer.Serialize(row, Json));
            writer.Flush();
        }

        public void Dispose() => writer.Dispose();

        internal static int RunVerification(string[] args)
        {
            try
            {
                if (args.Length != 2)
                    throw new ArgumentException("Use --verify-pvp-replay <evidence.jsonl>.");
                return Verify(args[1]);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is InvalidDataException || error is JsonException || error is ArgumentException)
            {
                Program.Log("error", "pvp_replay_invalid", new { Error = error.Message });
                return 1;
            }
        }

        private static int Verify(string path)
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (input.Length > MaximumFileBytes) throw new InvalidDataException("Rain Pass replay exceeds the evidence size limit.");
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            int completeBytes = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            if (completeBytes == 0) throw new InvalidDataException("Rain Pass replay has no complete header.");
            bool hasPartialLine = completeBytes != bytes.Length;
            using var lines = new StringReader(Utf8.GetString(bytes, 0, completeBytes));
            var header = JsonSerializer.Deserialize<Header>(lines.ReadLine(), Json);
            if (header?.Kind != "header" || string.IsNullOrEmpty(header.MatchId) ||
                string.IsNullOrEmpty(header.RulesFingerprint) || header.Build == null)
                throw new InvalidDataException("Rain Pass replay header is incomplete.");

            var verifier = new RainPassReplayVerifier();
            if (header.SchemaVersion != SchemaVersion || header.ProtocolVersion != GameProtocol.Version ||
                header.RulesFingerprint != verifier.RulesFingerprint)
            {
                Program.Log("error", "pvp_replay_incompatible", new
                {
                    header.MatchId,
                    RecordedSchema = header.SchemaVersion,
                    RecordedProtocol = header.ProtocolVersion,
                    RecordedRules = header.RulesFingerprint,
                    VerifierSchema = SchemaVersion,
                    VerifierProtocol = GameProtocol.Version,
                    VerifierRules = verifier.RulesFingerprint
                });
                return 1;
            }

            End end = null;
            string line;
            while ((line = lines.ReadLine()) != null)
            {
                using var document = JsonDocument.Parse(line);
                var row = document.RootElement;
                if (end != null || row.ValueKind != JsonValueKind.Object ||
                    !row.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException($"Invalid Rain Pass replay row after tick {verifier.Snapshot.Tick}.");
                switch (kind.GetString())
                {
                    case "frame":
                        if (verifier.Snapshot.Tick >= PvpRealtimeModule.MaximumMatchTicks)
                            throw new InvalidDataException("Rain Pass replay exceeds the match tick limit.");
                        var result = verifier.CheckNext(row.Deserialize<Frame>(Json).Input);
                        if (result != null)
                        {
                            Program.Log("error", "pvp_replay_diverged", new { header.MatchId, Difference = result });
                            return 1;
                        }
                        break;
                    case "end":
                        end = row.Deserialize<End>(Json);
                        if (end.Tick != verifier.Snapshot.Tick || end.StateHash != verifier.Snapshot.StateHash ||
                            end.SimulationWinner != verifier.Snapshot.Result?.Winner ||
                            end.Winner < -1 || end.Winner > 1 || string.IsNullOrEmpty(end.Reason))
                            throw new InvalidDataException($"Rain Pass replay end disagrees with the simulation at tick {verifier.Snapshot.Tick}.");
                        break;
                    default:
                        throw new InvalidDataException($"Unknown Rain Pass replay row after tick {verifier.Snapshot.Tick}.");
                }
            }

            if (end != null && hasPartialLine) throw new InvalidDataException("Data follows the Rain Pass replay end.");
            Program.Log("info", end == null ? "pvp_replay_prefix_verified" : "pvp_replay_verified", new
            {
                header.MatchId,
                VerifiedThroughTick = verifier.Snapshot.Tick,
                verifier.Snapshot.StateHash,
                HasPartialLine = hasPartialLine,
                EndReason = end?.Reason,
                Winner = end?.Winner,
                RecordedBuild = header.Build,
                VerifierBuild = CurrentBuild()
            });
            return 0;
        }

        private static BuildIdentity CurrentBuild() => new BuildIdentity(
            typeof(Program).Module.ModuleVersionId,
            typeof(RainPassReplayVerifier).Module.ModuleVersionId,
            typeof(PvpCombatSimulation).Module.ModuleVersionId);

        private sealed record BuildIdentity(Guid Server, Guid Application, Guid Domain);
        private sealed record Header(string Kind, int SchemaVersion, int ProtocolVersion, string MatchId,
            string RulesFingerprint, BuildIdentity Build);
        private sealed record Frame(string Kind, PvpSimulationFrame Input);
        private sealed record End(string Kind, int Tick, string StateHash, int? SimulationWinner, int Winner, string Reason);
    }
}
