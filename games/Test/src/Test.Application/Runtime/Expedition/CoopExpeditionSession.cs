using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Combat;
using Test.Domain.Expedition;
using Test.Domain.Combat;

namespace Test.Application.Expedition
{
    public enum CoopExpeditionPhase { Opening, Lobby, FirstLeg, Rest, FinalLeg, Result }

    public sealed class CoopExpeditionSession : IDisposable
    {
        private readonly ExpeditionSession session;
        private ExpeditionCatalog catalog;
        private ExpeditionBattle activeBattle;

        public CoopExpeditionSession(string saveDirectory, string replayDirectory)
        {
            session = new ExpeditionSession(saveDirectory, replayDirectory);
            Phase = CoopExpeditionPhase.Opening;
        }

        public CoopExpeditionPhase Phase { get; private set; }
        public ExpeditionCheckpoint Checkpoint => session.Checkpoint;
        public ExpeditionResult Latest => session.Latest;
        public string Route { get; private set; }
        public string Version { get; private set; }
        public string Fingerprint { get; private set; }
        public string Supply => Checkpoint?.Supply;
        public ExpeditionBattle Battle => activeBattle;
        public ExpeditionResult NextPending => session.NextPending;
        public bool WasMigrated => session.WasMigrated;
        public bool RecoveredFromBackup => session.RecoveredFromBackup;
        public Task ConfirmAsync(string id) => session.ConfirmAsync(id);
        public ContractReplayStore ReplaysFor(ExpeditionResult result) => session.ReplaysFor(result);
        public ExpeditionCatalog Catalog => catalog;

        public async Task OpenAsync()
        {
            if (Phase != CoopExpeditionPhase.Opening) return;
            catalog = await LoadCatalogAsync();
            await session.OpenAsync();
            if (session.Checkpoint != null)
            {
                Route = session.Checkpoint.Route;
                Version = session.Checkpoint.Version;
                Fingerprint = session.Checkpoint.Fingerprint;
                Phase = CoopExpeditionPhase.Rest;
            }
            else if (session.Latest != null) Phase = CoopExpeditionPhase.Result;
            else Phase = CoopExpeditionPhase.Lobby;
        }

        public Task StartAsync(string route, string version, string fingerprint, string equipment = null)
        {
            RequirePhase(CoopExpeditionPhase.Lobby);
            var selected = catalog.Routes.FirstOrDefault(item => item.Id == route)
                ?? throw new ArgumentException("Unknown expedition route.", nameof(route));
            if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(fingerprint))
                throw new ArgumentException("An installed route version and fingerprint are required.");
            Route = selected.Id;
            Version = version;
            Fingerprint = fingerprint;
            activeBattle = session.StartRoute(catalog, Route, Version, Fingerprint, equipment);
            Phase = CoopExpeditionPhase.FirstLeg;
            return Task.CompletedTask;
        }

        public async Task SaveFirstLegAsync(int ticks, int arrows, int posture, CoopLegReport report,
            Func<ContractReplay> recording = null)
        {
            RequirePhase(CoopExpeditionPhase.FirstLeg);
            await session.FinishBattleAsync(ticks, arrows, posture, recording ?? (() => null), report);
            activeBattle = null;
            Phase = CoopExpeditionPhase.Rest;
        }

        public Task SelectSupplyAsync(string supply)
        {
            RequirePhase(CoopExpeditionPhase.Rest);
            return session.SelectSupplyAsync(supply);
        }

        public ExpeditionBattle ResumeFinalLeg(string installedFingerprint)
        {
            RequirePhase(CoopExpeditionPhase.Rest);
            if (!string.Equals(Fingerprint, installedFingerprint, StringComparison.Ordinal))
                throw new IOException("Co-op expedition requires the saved route content version.");
            activeBattle = session.Resume(catalog, installedFingerprint);
            Phase = CoopExpeditionPhase.FinalLeg;
            return activeBattle;
        }

        public RaidState FinalStart(RaidBalance balance, int arrows)
        {
            var checkpoint = Checkpoint ?? throw new InvalidOperationException("No saved expedition rest point.");
            var carry = checkpoint.CoopFirstLeg ?? throw new InvalidDataException("Missing co-op battle state.");
            bool recover = checkpoint.Supply == ExpeditionRules.PostureSupply;
            return RaidRules.Start(balance, new Vitality(carry.SwordHealth, recover ? 0 : carry.SwordPosture),
                new Vitality(carry.BowHealth, recover ? 0 : carry.BowPosture), arrows);
        }

        public async Task CompleteAsync(int ticks, CoopLegReport report, Func<ContractReplay> recording = null)
        {
            RequirePhase(CoopExpeditionPhase.FinalLeg);
            await session.FinishBattleAsync(ticks, 0, 0, recording ?? (() => null), report);
            activeBattle = null;
            Phase = CoopExpeditionPhase.Result;
        }

        public void Reset()
        {
            if (Phase != CoopExpeditionPhase.Result) throw new InvalidOperationException("Finish the expedition before starting another.");
            Phase = CoopExpeditionPhase.Lobby;
            Route = Version = Fingerprint = null;
        }

        public void Dispose() => session.CancelBattle();

        private void RequirePhase(CoopExpeditionPhase expected)
        {
            if (Phase != expected) throw new InvalidOperationException($"Co-op expedition is {Phase}, expected {expected}.");
        }

        private static async Task<ExpeditionCatalog> LoadCatalogAsync()
        {
            using var stream = typeof(CoopExpeditionSession).Assembly.GetManifestResourceStream("Test.RainPass.Expedition.json")
                ?? throw new InvalidDataException("Missing expedition configuration.");
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer).ConfigureAwait(false);
            return await ExpeditionCatalog.LoadAsync(buffer.ToArray()).ConfigureAwait(false);
        }
    }
}
