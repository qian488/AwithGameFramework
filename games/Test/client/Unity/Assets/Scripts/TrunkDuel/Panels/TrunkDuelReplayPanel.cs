using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using UnityEngine;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelReplayPanel
    {
        private readonly TrunkDuelView host;

        internal TrunkDuelReplayPanel(TrunkDuelView host) => this.host = host;

        internal void Begin(string profileName, DuelMatchHistoryEntry entry, Action back)
        {
            if (host.IsProgressionBusy) return;
            host.OpenProgressionPage("Loading replay");
            _ = ReadAsync(profileName, entry, 0, false, back);
        }

        private Task ReadAsync(string profileName, DuelMatchHistoryEntry entry, int index, bool playing, Action back) =>
            host.RunProgressionOperationAsync(async () =>
            {
                int view = host.ProgressionVersion;
                try
                {
                    var page = await host.OnlineClient.ReplayAsync(profileName, entry.MatchId, index, host.OnlineLifetimeToken);
                    if (host.IsProgressionPage(view))
                        Render(profileName, entry, page, playing, back);
                }
                catch (DuelOnlineException error)
                {
                    if (!host.IsProgressionPage(view)) return;
                    host.OpenProgressionPage("M001 replay");
                    string message = error.StatusCode == HttpStatusCode.NotFound ? "This match has no retained replay." :
                        (int)error.StatusCode == 422 ? "The replay file is damaged or uses an unsupported format." :
                        "The local server could not open the replay.";
                    TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Replay Unavailable", message, 40);
                    TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Replay Back", "Back to history", back);
                }
            });

        private IEnumerator StepNextAfter(string name, DuelMatchHistoryEntry entry, int index, int view, Action back)
        {
            yield return new WaitForSecondsRealtime(.6f);
            if (host.IsProgressionPage(view))
                _ = ReadAsync(name, entry, index, true, back);
        }

        private void Render(string name, DuelMatchHistoryEntry entry, DuelReplayPage page, bool playing, Action back)
        {
            var frame = page.Frame;
            var match = frame.Match;
            host.OpenProgressionPage($"Replay  |  Round {match.Round}  |  Step {page.Index + 1}/{page.Count}");
            string action = frame.Kind == 0 ? match.Phase.ToString() :
                $"{(frame.Seat == page.Seat ? "You" : "Rival")}  |  {FormatAction(frame)}";
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Replay Action", $"{action}  |  Tick {frame.Tick}", 26);
            for (int offset = 0; offset < 2; offset++)
            {
                int seatIndex = offset == 0 ? page.Seat : 1 - page.Seat;
                var seat = match.Seats[seatIndex];
                string blessing = seat.Blessing == null ? "" : $"  |  {seat.Blessing.Name}";
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, $"M001 Replay Seat {offset}",
                    $"{(offset == 0 ? "You" : "Rival")}  |  {seat.Life} life  |  {seat.Food} food{blessing}", 25);
                string cells = string.Join("   ", seat.Cells.Select((piece, slot) => (piece, slot))
                    .Where(item => item.piece != null)
                    .Select(item => $"{item.slot + 1}. {HeroName(item.piece.HeroId)} ★{item.piece.Stars} Lv{item.piece.Level}"));
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, $"M001 Replay Board {offset}", cells.Length == 0 ? "Empty board" : cells, 52);
            }
            if (match.Phase == DuelPhase.Finished)
            {
                string score = page.Competitive == null ? "" :
                    $"  |  Rating {page.Competitive.RatingBefore} to {page.Competitive.RatingAfter}";
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Replay Result", $"{entry.Outcome}{score}", 26);
            }
            var steps = host.CreateProfileButtonRow("M001 Replay Steps");
            TrunkDuelUiWidgets.AddButton(steps, "M001 Replay Previous", "Previous step",
                () => _ = ReadAsync(name, entry, page.Index - 1, false, back)).interactable = page.Index > 0;
            TrunkDuelUiWidgets.AddButton(steps, "M001 Replay Toggle", playing ? "Pause" : "Play", () =>
                Render(name, entry, page, !playing, back)).interactable = page.Index + 1 < page.Count;
            TrunkDuelUiWidgets.AddButton(steps, "M001 Replay Next", "Next step",
                () => _ = ReadAsync(name, entry, page.Index + 1, false, back)).interactable = page.Index + 1 < page.Count;
            var rounds = host.CreateProfileButtonRow("M001 Replay Rounds");
            for (int i = 0; i < page.RoundStarts.Count; ++i)
            {
                int index = page.RoundStarts[i];
                TrunkDuelUiWidgets.AddButton(rounds, $"M001 Replay Round {i + 1}", $"Round {i + 1}",
                    () => _ = ReadAsync(name, entry, index, false, back));
            }
            TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Replay Back", "Back to history", back);
            if (playing && page.Index + 1 < page.Count)
                host.StartCoroutine(StepNextAfter(name, entry, page.Index + 1, host.ProgressionVersion, back));
        }

        private string HeroName(int id) => host.Match.Rules.Heroes.FirstOrDefault(hero => hero.Id == id)?.Name ?? $"Hero {id}";

        private static string FormatAction(DuelReplayFrame frame) => frame.Kind switch
        {
            DuelCommandKind.Merge => $"Merge slot {frame.Source + 1} into {frame.Target + 1}",
            DuelCommandKind.Sell => $"Sell slot {frame.Source + 1}",
            DuelCommandKind.ChooseBlessing => "Choose blessing",
            _ => frame.Kind.ToString()
        };
    }
}
