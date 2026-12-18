using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Unity.Hosting;
using Test.Application.Combat;
using Test.Application.Expedition;
using Test.Domain.Combat;
using Test.Domain.Expedition;
using UnityEngine;

namespace Test.Client.Combat
{
    public sealed partial class RainPassRaid
    {
        private readonly CancellationTokenSource expeditionCancellation = new CancellationTokenSource();
        private bool expeditionCancellationDisposed;
        private bool expeditionDisposed;
        private DownloadableContracts downloads;
        private ExpeditionOnline online;
        private CoopExpeditionRecording recording;
        private ResourceStore arenaAssets;
        private IReadOnlyList<DownloadableContractOffer> offers = Array.Empty<DownloadableContractOffer>();
        private ContractReplay replay;
        private int routeIndex, gearIndex, replayFrame;
        private bool finalReplay;
        private float nextSync, replayTime;
        private string playerId, syncIssue;
        [SerializeField] private string expeditionContractFeed;
        [SerializeField] private string expeditionScoreUrl;

        internal CoopExpeditionSession Expedition => expedition;
        internal bool ExpeditionReplayOpen => replay != null;

        private async Task OpenExpeditionAsync(string profile)
        {
            expedition = new CoopExpeditionSession(Path.Combine(profile, "RainPassCoopExpedition"),
                Path.Combine(profile, "RainPassCoopExpeditionReplays"));
            var feed = RainPassCamp.Argument("-contract-feed") ?? expeditionContractFeed;
            downloads = new DownloadableContracts(string.IsNullOrWhiteSpace(feed) ? null : new Uri(feed),
                Path.Combine(profile, "ContractDownloads"));
            var scores = RainPassCamp.Argument("-contract-scores") ?? expeditionScoreUrl;
            if (!string.IsNullOrWhiteSpace(scores))
            {
                online = new ExpeditionOnline(new Uri(scores));
                playerId = ContractSession.LoadOrCreatePlayerId(Path.Combine(profile, "RainPassProfile"));
            }
            await expedition.OpenAsync();
            if (closing || ShutdownToken.IsCancellationRequested) return;
            offers = await downloads.ReadCachedOffersAsync();
            if (closing || ShutdownToken.IsCancellationRequested) return;
            if (downloads.HasFeed)
            {
                try { offers = await downloads.ReadOffersAsync(expeditionCancellation.Token); }
                catch (Exception error) when (!closing && !ShutdownToken.IsCancellationRequested && !expeditionCancellation.IsCancellationRequested)
                { Debug.LogWarning($"Co-op expedition catalog: {error.Message}", this); }
            }
        }

        private bool UpdateExpeditionMenu(bool focused)
        {
            var phase = expedition.Phase;
            if (phase is CoopExpeditionPhase.FirstLeg or CoopExpeditionPhase.FinalLeg) return false;
            bool busy = !saving.IsCompleted;
            bool wasReady = BothReady;
            bool claimedFirst = focused && devices.Poll(startWhenReady: false);
            view.ActivateMenu(devices.PlayerOne == null ? UnityEngine.InputSystem.Mouse.current : devices.PlayerOneMouse, mounted);
            bool submit = focused && !claimedFirst && RaidDevices.Confirm(devices.PlayerOne);
            if (focused && RaidDevices.Pause(devices.PlayerOne)) { Leave(); return true; }
            if (replay != null)
            {
                replayTime += Time.unscaledDeltaTime;
                replayFrame = Math.Min(replay.Frames.Count - 1, (int)(replayTime * RaidRules.StepsPerSecond));
                arena.PresentReplay(replay.Frames[replayFrame]);
                view.ShowExpedition("Expedition Replay", $"{(finalReplay ? "Cedar Grove" : expedition.Latest.Checkpoint.Route)}\n" +
                    $"{replayFrame / 60f:0.0} / {(replay.Frames.Count - 1) / 60f:0.0} s", "Close Replay", "Play Again", busy);
            }
            else if (phase == CoopExpeditionPhase.Rest)
            {
                var checkpoint = expedition.Checkpoint;
                string supply = checkpoint.Supply == ExpeditionRules.ArrowsSupply ? "Restock arrows" : "Recover posture";
                view.ShowExpedition("Expedition Rest", $"{checkpoint.Route} {checkpoint.Version} cleared\n" +
                    $"Supply: {supply}\n{ReadyText()}\n{saveIssue}", "Continue to Cedar Grove", "Change Supply", busy);
            }
            else if (phase == CoopExpeditionPhase.Result)
            {
                var result = expedition.Latest;
                int rescues = (result.Checkpoint.CoopFirstLeg.RescueUsed ? 1 : 0) + (result.CoopFinalLeg.RescueUsed ? 1 : 0);
                view.ShowExpedition("Expedition Complete",
                    $"{result.Checkpoint.Route} {result.Checkpoint.Version} · {result.Checkpoint.Gear}\n" +
                    $"First leg {result.Checkpoint.FirstTicks / 60f:0.0}s · Cedar Grove {result.SecondTicks / 60f:0.0}s\n" +
                    $"Rescues {rescues} · Total {((long)result.Checkpoint.FirstTicks + result.SecondTicks) / 60f:0.0}s\n" +
                    $"{saveIssue ?? (result.Pending ? syncIssue ?? "Score pending" : "Score synced")}\nPress G / Y for a new expedition.",
                    "Watch First Leg", "Watch Cedar Grove", busy);
            }
            else
            {
                var route = expedition.Catalog.Routes[routeIndex];
                var gear = expedition.Catalog.Equipment[gearIndex];
                view.ShowExpedition("Co-op Expedition", $"{route.Id} · {gear.Id} equipment\n{ReadyText()}\n" +
                    (saveIssue ?? "Press G / Y to change equipment."),
                    "Start / Install Route", "Change Route", busy);
            }
            if (focused)
            {
                int navigation = RaidDevices.MenuMove(devices.PlayerOne);
                view.Navigate(navigation, phase == CoopExpeditionPhase.Result && submit);
                if (phase == CoopExpeditionPhase.Lobby && RaidDevices.ChangeOption(devices.PlayerOne))
                {
                    gearIndex = (gearIndex + 1) % expedition.Catalog.Equipment.Count;
                    session.ResetLobby();
                }
                if (phase == CoopExpeditionPhase.Result && replay == null && !busy && RaidDevices.ChangeOption(devices.PlayerOne))
                {
                    expedition.Reset();
                    saveIssue = null;
                    session.ResetLobby();
                }
                if (!wasReady && BothReady && phase is CoopExpeditionPhase.Lobby or CoopExpeditionPhase.Rest)
                    ConfirmMenu();
            }
            if (saving.IsCompleted && online != null && expedition.NextPending != null && Time.unscaledTime >= nextSync)
            {
                nextSync = Time.unscaledTime + 5f;
                saving = SyncExpeditionAsync();
            }
            return true;
        }

        private bool BothReady => session.Ready(0) && session.Ready(1);
        private string ReadyText() => $"P1 {Seat(0)} · P2 {Seat(1)}\nPress Enter / A to join, then again to ready.";
        private string Seat(int seat) => session.Device(seat) == 0 ? "open" : session.Ready(seat) ? "ready" : "joined";

        private bool HandleExpeditionConfirm()
        {
            switch (expedition.Phase)
            {
                case CoopExpeditionPhase.Lobby:
                    if (BothReady) saving = RunExpeditionActionAsync(StartExpeditionAsync);
                    return true;
                case CoopExpeditionPhase.Rest:
                    if (BothReady) saving = RunExpeditionActionAsync(StartFinalLegAsync);
                    return true;
                case CoopExpeditionPhase.Result:
                    if (replay != null) replay = null;
                    else saving = RunExpeditionActionAsync(() => OpenReplayAsync(false));
                    return true;
                default:
                    if (session.Phase != RaidPhase.Result || session.State.Outcome != RaidOutcome.Victory) return false;
                    saving = RunExpeditionActionAsync(FinishExpeditionLegAsync);
                    return true;
            }
        }

        private void ChangeExpeditionOption()
        {
            if (!expeditionMode || !saving.IsCompleted || closing) return;
            switch (expedition.Phase)
            {
                case CoopExpeditionPhase.Lobby:
                    routeIndex = (routeIndex + 1) % expedition.Catalog.Routes.Count;
                    session.ResetLobby();
                    saveIssue = null;
                    break;
                case CoopExpeditionPhase.Rest:
                    session.ResetLobby();
                    saving = RunExpeditionActionAsync(() => expedition.SelectSupplyAsync(
                        expedition.Supply == ExpeditionRules.ArrowsSupply ? ExpeditionRules.PostureSupply : ExpeditionRules.ArrowsSupply));
                    break;
                case CoopExpeditionPhase.Result:
                    if (replay != null) replayTime = 0;
                    else saving = RunExpeditionActionAsync(() => OpenReplayAsync(true));
                    break;
            }
        }

        private async Task StartExpeditionAsync()
        {
            var route = expedition.Catalog.Routes[routeIndex];
            var snapshot = await downloads.OpenAsync(route.Id);
            var offer = offers.FirstOrDefault(item => item.Id == route.Id);
            if (snapshot == null || (downloads.HasFeed && offer != null && snapshot.Manifest.Version != offer.Version))
            {
                if (offer == null) throw new IOException("Install this route from the contract feed before starting.");
                snapshot = (await downloads.InstallAsync(offer, expeditionCancellation.Token)).Snapshot;
            }
            if (!BothReady) return;
            var installed = await downloads.ResolveAsync(route.Id, snapshot);
            if (installed.Boss.Route.Id != route.Map) throw new InvalidDataException("Installed expedition route map does not match the catalog.");
            var gear = expedition.Catalog.Equipment[gearIndex];
            var loaded = await RaidContent.LoadAsync(installed, gear.Posture);
            if (!BothReady || closing) return;
            await ReplaceArenaAsync(loaded, installed, requireReady: true, async () =>
            {
                await expedition.StartAsync(route.Id, snapshot.Manifest.Version, snapshot.Fingerprint, gear.Id);
                PrepareLeg(loaded, RaidRules.Start(loaded.Balance, new Vitality(loaded.Balance.Health),
                    new Vitality(loaded.Balance.Health), gear.Arrows));
            });
        }

        private async Task StartFinalLegAsync()
        {
            var checkpoint = expedition.Checkpoint;
            var installed = await downloads.OpenInstalledAsync(checkpoint.Route, checkpoint.Fingerprint);
            if (installed == null) throw new IOException($"Reinstall {checkpoint.Route} {checkpoint.Version} to resume.");
            var loaded = await RaidContent.LoadAsync(playerPosture: checkpoint.PostureLimit);
            if (!BothReady || closing) return;
            await ReplaceArenaAsync(loaded, null, requireReady: true, () =>
            {
                var battle = expedition.ResumeFinalLeg(installed.Snapshot.Fingerprint);
                var initial = expedition.FinalStart(loaded.Balance, battle.Arrows);
                PrepareLeg(loaded, initial);
                return Task.CompletedTask;
            });
        }

        private void PrepareLeg(RaidContent loaded, RaidState initial)
        {
            session.Prepare(loaded.Balance, initial, preserveReadiness: true);
            session.StartReadyRound();
            StartRecording(loaded.ConfigurationHash);
        }

        private async Task ReplaceArenaAsync(RaidContent loaded, InstalledContract installed, bool requireReady, Func<Task> commit)
        {
            ResourceStore candidateAssets = null;
            ResourceScope scope = null;
            RaidArena candidate = null;
            try
            {
                Material banner = null;
                if (installed != null)
                {
                    var snapshot = installed.Snapshot;
                    var catalog = UnityBundleCatalog.FromJson(File.ReadAllText(snapshot.GetPath("bundle-catalog.json")));
                    candidateAssets = new ResourceStore(new UnityAssetBundleLoader(catalog, snapshot.GetPath), Host.Dispatcher);
                    scope = new ResourceScope(candidateAssets);
                    banner = (await scope.LoadAsync<Material>("contract-banner")).Value;
                }
                if (closing || requireReady && !BothReady) return;
                candidate = new RaidArena(transform, loaded, surfaceShader, effectsShader, banner);
                await commit();
                session.Stepped -= arena.PlayCues;
                arena.Dispose();
                var releasedAssets = arenaAssets;
                var releasedScope = arenaScope;
                arena = candidate;
                candidate = null;
                content = loaded;
                arenaAssets = candidateAssets;
                candidateAssets = null;
                arenaScope = scope;
                scope = null;
                session.Stepped += arena.PlayCues;
                if (releasedScope != null) await releasedScope.DisposeAsync();
                if (releasedAssets != null) await releasedAssets.DisposeAsync();
            }
            finally
            {
                candidate?.Dispose();
                if (scope != null) await scope.DisposeAsync();
                if (candidateAssets != null) await candidateAssets.DisposeAsync();
            }
        }

        private ResourceScope arenaScope;

        private void StartRecording(string configurationHash = null)
        {
            recording?.Dispose();
            var battle = expedition.Battle;
            recording = new CoopExpeditionRecording(session, battle.ContractId, battle.ContentVersion,
                battle.IsFinalLeg ? null : expedition.Fingerprint, configurationHash ?? content.ConfigurationHash);
        }

        private async Task FinishExpeditionLegAsync()
        {
            var state = session.State;
            var report = CoopLegReport.From(state);
            if (expedition.Phase == CoopExpeditionPhase.FirstLeg)
                await expedition.SaveFirstLegAsync(state.Tick, report.Arrows, report.SwordPosture, report, recording.Finish);
            else await expedition.CompleteAsync(state.Tick, report, recording.Finish);
            recording.Dispose();
            recording = null;
            session.ResetLobby();
        }

        private async Task OpenReplayAsync(bool final)
        {
            var result = expedition.Latest;
            var checkpoint = result.Checkpoint;
            string route = final ? expedition.Catalog.FinalRoute.Id : checkpoint.Route;
            var recorded = await expedition.ReplaysFor(result).LoadAsync(route, checkpoint.Version);
            if (recorded == null) throw new IOException("This leg's replay is unavailable.");
            var installed = final ? null : await downloads.OpenInstalledAsync(route, checkpoint.Fingerprint);
            if (!final && installed == null) throw new IOException($"Reinstall {route} {checkpoint.Version} to watch the replay.");
            var loaded = await RaidContent.LoadAsync(installed, checkpoint.PostureLimit);
            if (recorded.ConfigurationHash != loaded.ConfigurationHash || recorded.Fingerprint != installed?.Snapshot.Fingerprint ||
                recorded.Frames.Any(frame => frame.Actors.Length != 3))
                throw new IOException("The recorded boss configuration is unavailable.");
            if (closing) return;
            await ReplaceArenaAsync(loaded, installed, requireReady: false, () =>
            {
                replay = recorded;
                replayTime = 0;
                finalReplay = final;
                return Task.CompletedTask;
            });
        }

        private async Task RunExpeditionActionAsync(Func<Task> action)
        {
            saveIssue = null;
            try { await action(); }
            catch (OperationCanceledException) when (expeditionCancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                saveIssue = error.Message;
                Debug.LogWarning($"Co-op expedition {expedition.Phase}: {error}", this);
            }
        }

        private async Task SyncExpeditionAsync()
        {
            var result = expedition.NextPending;
            try
            {
                await online.SubmitAsync(playerId, result);
                await expedition.ConfirmAsync(result.Checkpoint.Id);
                syncIssue = null;
            }
            catch (Exception error)
            {
                syncIssue = "Score pending · service unavailable";
                Debug.LogWarning($"Co-op expedition score {result.Checkpoint.Id}: {error.Message}", this);
            }
        }

        private void CancelExpeditionOperations()
        {
            if (expeditionCancellationDisposed) return;
            try { expeditionCancellation.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        private async Task DisposeExpeditionAsync()
        {
            if (expeditionDisposed) return;
            expeditionDisposed = true;
            recording?.Dispose();
            recording = null;
            expedition?.Dispose();
            downloads?.Dispose();
            online?.Dispose();
            if (!expeditionCancellationDisposed)
            {
                expeditionCancellationDisposed = true;
                expeditionCancellation.Dispose();
            }
            if (arenaScope != null) { await arenaScope.DisposeAsync(); arenaScope = null; }
            if (arenaAssets != null) { await arenaAssets.DisposeAsync(); arenaAssets = null; }
        }
    }
}
