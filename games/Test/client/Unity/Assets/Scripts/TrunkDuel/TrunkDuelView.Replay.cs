using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private void BeginReplay(string profileName, DuelMatchHistoryEntry entry, Action back)
        {
            if (progressionBusy) return;
            OpenProgression("Loading replay");
            _ = ReadReplayAsync(profileName, entry, 0, false, back);
        }

        private Task ReadReplayAsync(string profileName, DuelMatchHistoryEntry entry, int index, bool playing, Action back) =>
            RunProgressionAsync(async () =>
            {
                int view = progressionVersion;
                try
                {
                    var page = await OnlineClient.ReplayAsync(profileName, entry.MatchId, index, OnlineLifetimeToken);
                    if (mounted && ProgressionOpen && progressionVersion == view)
                        RenderReplay(profileName, entry, page, playing, back);
                }
                catch (DuelOnlineException error)
                {
                    if (!mounted || !ProgressionOpen || progressionVersion != view) return;
                    OpenProgression("M001 replay");
                    string message = error.StatusCode == HttpStatusCode.NotFound ? "This match has no retained replay." :
                        (int)error.StatusCode == 422 ? "The replay file is damaged or uses an unsupported format." :
                        "The local server could not open the replay.";
                    AddText(progressionRows, "M001 Replay Unavailable", message, 40);
                    AddButton(progressionRows, "M001 Replay Back", "Back to history", back);
                }
            });

        private IEnumerator ReplayNextAfter(string name, DuelMatchHistoryEntry entry, int index, int view, Action back)
        {
            yield return new WaitForSecondsRealtime(.6f);
            if (mounted && ProgressionOpen && progressionVersion == view)
                _ = ReadReplayAsync(name, entry, index, true, back);
        }

        private void RenderReplay(string name, DuelMatchHistoryEntry entry, DuelReplayPage page, bool playing, Action back)
        {
            var frame = page.Frame;
            var match = frame.Match;
            OpenProgression($"Replay  |  Round {match.Round}  |  Step {page.Index + 1}/{page.Count}");
            string action = frame.Kind == 0 ? match.Phase.ToString() :
                $"{(frame.Seat == page.Seat ? "You" : "Rival")}  |  {ReplayAction(frame)}";
            AddText(progressionRows, "M001 Replay Action", $"{action}  |  Tick {frame.Tick}", 26);
            for (int offset = 0; offset < 2; offset++)
            {
                int seatIndex = offset == 0 ? page.Seat : 1 - page.Seat;
                var seat = match.Seats[seatIndex];
                string blessing = seat.Blessing == null ? "" : $"  |  {seat.Blessing.Name}";
                AddText(progressionRows, $"M001 Replay Seat {offset}",
                    $"{(offset == 0 ? "You" : "Rival")}  |  {seat.Life} life  |  {seat.Food} food{blessing}", 25);
                string cells = string.Join("   ", seat.Cells.Select((piece, slot) => (piece, slot))
                    .Where(item => item.piece != null)
                    .Select(item => $"{item.slot + 1}. {ReplayHero(item.piece.HeroId)} ★{item.piece.Stars} Lv{item.piece.Level}"));
                AddText(progressionRows, $"M001 Replay Board {offset}", cells.Length == 0 ? "Empty board" : cells, 52);
            }
            if (match.Phase == DuelPhase.Finished)
            {
                string score = page.Competitive == null ? "" :
                    $"  |  Rating {page.Competitive.RatingBefore} to {page.Competitive.RatingAfter}";
                AddText(progressionRows, "M001 Replay Result", $"{entry.Outcome}{score}", 26);
            }
            var steps = AddProfileButtonRow("M001 Replay Steps");
            AddButton(steps, "M001 Replay Previous", "Previous step",
                () => _ = ReadReplayAsync(name, entry, page.Index - 1, false, back)).interactable = page.Index > 0;
            AddButton(steps, "M001 Replay Toggle", playing ? "Pause" : "Play", () =>
                RenderReplay(name, entry, page, !playing, back)).interactable = page.Index + 1 < page.Count;
            AddButton(steps, "M001 Replay Next", "Next step",
                () => _ = ReadReplayAsync(name, entry, page.Index + 1, false, back)).interactable = page.Index + 1 < page.Count;
            var rounds = AddProfileButtonRow("M001 Replay Rounds");
            for (int i = 0; i < page.RoundStarts.Count; ++i)
            {
                int index = page.RoundStarts[i];
                AddButton(rounds, $"M001 Replay Round {i + 1}", $"Round {i + 1}",
                    () => _ = ReadReplayAsync(name, entry, index, false, back));
            }
            AddButton(progressionRows, "M001 Replay Back", "Back to history", back);
            if (playing && page.Index + 1 < page.Count)
                StartCoroutine(ReplayNextAfter(name, entry, page.Index + 1, progressionVersion, back));
        }

        private string ReplayHero(int id) => Match.Rules.Heroes.FirstOrDefault(hero => hero.Id == id)?.Name ?? $"Hero {id}";

        private static string ReplayAction(DuelReplayFrame frame) => frame.Kind switch
        {
            DuelCommandKind.Merge => $"Merge slot {frame.Source + 1} into {frame.Target + 1}",
            DuelCommandKind.Sell => $"Sell slot {frame.Source + 1}",
            DuelCommandKind.ChooseBlessing => "Choose blessing",
            _ => frame.Kind.ToString()
        };
    }
}
