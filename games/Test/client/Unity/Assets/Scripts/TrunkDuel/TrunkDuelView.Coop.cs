using System;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Test.Application.Coop;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private static readonly Color CoopAlly = new Color32(73, 113, 91, 255);
        private static readonly Color CoopEnemy = new Color32(125, 74, 61, 255);
        private static readonly Color CoopEmpty = new Color32(36, 65, 54, 255);
        private CoopGuardOnlineState coopState;
        private CoopGuardPhase coopRenderedPhase;
        private bool coopOpen;
        private bool coopOperation;
        private int coopGeneration;
        private int coopSelected = -1;
        private float coopNextPoll;
        private string coopMessage;
        private InputField coopName, coopRoomCode;
        private Button coopStage;
        private readonly string[] coopStages = { "lantern-watch", "ember-crossing" };
        private readonly string[] coopStageLabels = { "Lantern Watch", "Ember Crossing" };
        private int coopStageIndex;
        private Text[][] coopCells;
        private Text[] coopFood;
        private Button coopSummon, coopSell, coopReady;
        private CoopPendingCommand coopPending;
        internal CoopGuardOnlineState CoopState => coopState;

        private void AddCoopEntry(Transform row)
        {
            var entry = AddButton(row, "M001 Co-op Guard", "Co-op Guard", OpenCoop);
            entry.interactable = !OnlineActive && !MatchmakingActive && tutorial == null && !trialActive;
        }

        private void OpenCoop()
        {
            if (OnlineActive || MatchmakingActive || coopOperation) return;
            string name = profile?.Name ?? profileName?.text ?? "";
            coopOpen = true;
            ++coopGeneration;
            coopMessage = null;
            OpenProgression("Co-op Guard");
            coopName = AddInput(progressionRows, name);
            coopName.gameObject.name = "Co-op Profile";
            coopStage = AddButton(progressionRows, "Co-op Stage", coopStageLabels[coopStageIndex], () =>
            {
                coopStageIndex = (coopStageIndex + 1) % coopStages.Length;
                coopStage.GetComponentInChildren<Text>().text = coopStageLabels[coopStageIndex];
            });
            AddButton(progressionRows, "Co-op Create Room", "Create room", () => _ = JoinCoopAsync(false));
            coopRoomCode = AddInput(progressionRows, "");
            coopRoomCode.gameObject.name = "Co-op Room Code";
            coopRoomCode.characterLimit = 8;
            ((Text)coopRoomCode.placeholder).text = "Room code";
            AddButton(progressionRows, "Co-op Join Room", "Join room", () => _ = JoinCoopAsync(true));
            AddText(progressionRows, "Co-op Instructions", "Share the room code with a second local player.", 45);
            input.SetSelectedGameObject(coopName.gameObject);
        }

        private async Task JoinCoopAsync(bool join)
        {
            if (!coopOpen || coopOperation || coopState != null) return;
            string name = coopName.text.Trim();
            string code = coopRoomCode.text.Trim().ToUpperInvariant();
            if (!DuelProfileStore.IsValidName(name) || (join && code.Length != 8))
            {
                progressionStatus.text = "Enter a local profile name and room code to join.";
                return;
            }

            coopOperation = true;
            int generation = coopGeneration;
            progressionStatus.text = join ? "Joining co-op room…" : "Creating co-op room…";
            try
            {
                var state = join
                    ? await OnlineClient.JoinCoopAsync(name, code, OnlineLifetimeToken)
                    : await OnlineClient.CreateCoopAsync(name, coopStages[coopStageIndex], OnlineLifetimeToken);
                if (!mounted || !coopOpen || generation != coopGeneration)
                {
                    await ReleaseCoopSeatAsync(state);
                    return;
                }
                coopState = state;
                BuildCoopRoom();
            }
            catch (OperationCanceledException) when (OnlineLifetimeToken.IsCancellationRequested) { }
            catch (DuelOnlineException error)
            {
                if (mounted && coopOpen && generation == coopGeneration)
                    progressionStatus.text = error.StatusCode == HttpStatusCode.Conflict ? "Room is full or already uses this name." : error.Message;
            }
            finally { coopOperation = false; }
        }

        private void PollCoop()
        {
            if (!coopOpen || coopState == null || coopOperation || Time.realtimeSinceStartup < coopNextPoll) return;
            _ = ReadCoopAsync();
        }

        private void UseCoopCommand(DuelCommandKind kind, int source = -1, int target = -1)
        {
            if (!CanPrepareCoop() || coopPending != null) return;
            coopPending = new CoopPendingCommand(coopState.Sequence + 1, kind, source, target);
            coopMessage = null;
            if (!coopOperation) _ = ReadCoopAsync();
        }

        private async Task ReadCoopAsync()
        {
            coopOperation = true;
            var state = coopState;
            var command = coopPending;
            int generation = coopGeneration;
            try
            {
                var updated = command == null
                    ? await OnlineClient.CoopStateAsync(state.RoomCode, state.SeatToken, OnlineLifetimeToken)
                    : await OnlineClient.CoopCommandAsync(state.RoomCode, state.SeatToken, command.Sequence,
                        command.Kind, command.Source, command.Target, OnlineLifetimeToken);
                if (!mounted || !coopOpen || generation != coopGeneration) return;
                coopState = updated;
                if (command != null)
                {
                    coopPending = null;
                    coopSelected = -1;
                    coopMessage = updated.Accepted ? null : "That action is unavailable.";
                }
                else if (coopPending == null && coopMessage == "Reconnecting to co-op…") coopMessage = null;
                if (coopRenderedPhase != updated.Match.Phase) BuildCoopRoom();
                else UpdateCoopRoom();
            }
            catch (OperationCanceledException) when (OnlineLifetimeToken.IsCancellationRequested) { }
            catch (DuelOnlineException error)
            {
                if (!mounted || !coopOpen || generation != coopGeneration) return;
                if (error.StatusCode == HttpStatusCode.NotFound)
                {
                    coopState = null;
                    coopPending = null;
                    OpenProgression("Co-op room ended");
                    AddText(progressionRows, "Co-op Room Closed", "Create or join a new room from Profile.", 55);
                }
                else
                {
                    if (error.StatusCode == HttpStatusCode.Conflict) coopPending = null;
                    coopMessage = "Reconnecting to co-op…";
                    UpdateCoopRoom();
                }
            }
            finally
            {
                coopOperation = false;
                coopNextPoll = Time.realtimeSinceStartup + .22f;
            }
        }

        private void SelectCoopCell(int slot)
        {
            if (!CanPrepareCoop() || coopPending != null) return;
            var cells = coopState.Match.Seats[coopState.Seat].Cells;
            var current = cells[slot];
            if (current == null) return;
            bool merge = coopSelected >= 0 && DuelBoard.CanMerge(Match.Rules, cells, coopSelected, slot);
            if (merge) UseCoopCommand(DuelCommandKind.Merge, coopSelected, slot);
            else
            {
                coopSelected = coopSelected == slot ? -1 : slot;
                UpdateCoopRoom();
            }
        }

        private bool CanPrepareCoop() => coopState != null && !coopState.Paused &&
            coopState.Match.Phase == CoopGuardPhase.Preparing && !coopState.Match.Seats[coopState.Seat].Ready;

        private void BuildCoopRoom()
        {
            coopRenderedPhase = coopState.Match.Phase;
            coopSelected = -1;
            coopSummon = coopSell = coopReady = null;
            OpenProgression("Co-op Guard");
            if (coopRenderedPhase == CoopGuardPhase.Waiting)
            {
                AddText(progressionRows, "Co-op Invite", $"Share room code {coopState.RoomCode} with your teammate.", 50);
            }
            else if (coopRenderedPhase == CoopGuardPhase.Preparing)
            {
                var row = AddProfileButtonRow("Co-op Board Row");
                row.GetComponent<LayoutElement>().preferredHeight = 200;
                coopCells = new Text[3][];
                coopFood = new Text[3];
                for (int seat = 0; seat < 3; seat++) AddCoopBoard(row, seat);
                var actions = AddProfileButtonRow("Co-op Commands");
                coopSummon = AddButton(actions, "Co-op Summon", "Summon", () => UseCoopCommand(DuelCommandKind.Summon));
                coopSell = AddButton(actions, "Co-op Sell", "Sell", () =>
                {
                    if (coopSelected >= 0) UseCoopCommand(DuelCommandKind.Sell, coopSelected);
                });
                coopReady = AddButton(actions, "Co-op Ready", "Ready", () => UseCoopCommand(DuelCommandKind.Ready));
                AddText(progressionRows, "Co-op Merge Instructions", "Select two matching heroes to merge. Select a hero to sell.", 42);
                input.SetSelectedGameObject(coopSummon.gameObject);
            }
            else
            {
                AddText(progressionRows, "Co-op Battle Legend", "Your squad and your teammate share the green side.", 42);
                AddCoopField();
            }
            UpdateCoopRoom();
        }

        private void AddCoopBoard(Transform row, int seat)
        {
            var panel = AddRect(row, $"Co-op Seat {seat}");
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childForceExpandHeight = false;
            coopFood[seat] = AddText(panel, $"Co-op Seat {seat} Summary", "", 28);
            coopFood[seat].fontSize = 15;
            var field = AddRect(panel, $"Co-op Seat {seat} Board");
            field.gameObject.AddComponent<LayoutElement>().preferredHeight = 126;
            GridLayoutGroup grid = field.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Match.Rules.Columns;
            grid.cellSize = new Vector2(42, 38);
            grid.spacing = new Vector2(3, 3);
            grid.childAlignment = TextAnchor.MiddleCenter;
            int cells = Match.Rules.Columns * Match.Rules.Rows;
            coopCells[seat] = new Text[cells];
            for (int slot = 0; slot < cells; slot++)
            {
                int index = slot;
                var button = AddButton(field, $"Co-op Board {seat} Cell {slot}", "", () => SelectCoopCell(index));
                button.interactable = seat == coopState.Seat;
                coopCells[seat][slot] = button.GetComponentInChildren<Text>();
                coopCells[seat][slot].fontSize = 13;
            }
        }

        private void AddCoopField()
        {
            int width = Match.Rules.Columns * 3;
            int height = Match.Rules.Rows;
            var field = AddRect(progressionRows, "Co-op Battlefield");
            field.gameObject.AddComponent<LayoutElement>().preferredHeight = height * 51;
            var grid = field.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = width;
            grid.cellSize = new Vector2(43, 48);
            grid.spacing = new Vector2(3, 3);
            grid.childAlignment = TextAnchor.MiddleCenter;
            coopCells = new[] { new Text[width * height] };
            for (int index = 0; index < coopCells[0].Length; index++)
            {
                var tile = AddRect(field, $"Co-op Field Cell {index}");
                tile.gameObject.AddComponent<Image>().color = CoopEmpty;
                var label = AddText(tile, "Unit", "", 48);
                label.fontSize = 12;
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                coopCells[0][index] = label;
            }
        }

        private void UpdateCoopRoom()
        {
            var match = coopState.Match;
            string status = match.Phase switch
            {
                CoopGuardPhase.Waiting => "Waiting for your teammate",
                CoopGuardPhase.Preparing => $"Wave {match.Wave} / 2  |  Prepare",
                CoopGuardPhase.Fighting => $"Wave {match.Wave} / 2  |  Fighting",
                _ when match.Outcome == CoopGuardOutcome.Victory => coopState.ClearSaved ? "Victory  |  First clear saved" : "Victory  |  Saving clear…",
                _ when match.Outcome == CoopGuardOutcome.Defeat => "Defeat  |  Play again from Profile",
                _ => "Room abandoned"
            };
            progressionStatus.text = coopMessage ?? (coopState.Paused ? "Waiting for teammate to reconnect…" : status);
            if (match.Phase == CoopGuardPhase.Waiting) return;
            if (match.Phase == CoopGuardPhase.Preparing) UpdateCoopBoards();
            else
            {
                foreach (var tile in coopCells[0])
                {
                    tile.text = "";
                    tile.transform.parent.GetComponent<Image>().color = CoopEmpty;
                }
                foreach (var fighter in match.Fighters.Where(fighter => fighter.Health > 0))
                {
                    var tile = coopCells[0][fighter.Y * Match.Rules.Columns * 3 + fighter.X];
                    tile.text = $"{CoopHeroName(fighter.HeroId)}\n{fighter.Health}";
                    tile.transform.parent.GetComponent<Image>().color = fighter.Seat == 2 ? CoopEnemy : CoopAlly;
                }
            }
        }

        private void UpdateCoopBoards()
        {
            bool available = CanPrepareCoop() && coopPending == null;
            for (int seat = 0; seat < 3; seat++)
            {
                var snapshot = coopState.Match.Seats[seat];
                bool own = seat == coopState.Seat;
                string title = own ? "You" : seat == 2 ? "Enemy wave" : "Teammate";
                coopFood[seat].text = seat == 2 ? title : $"{title}  |  Food {snapshot.Food}";
                for (int slot = 0; slot < snapshot.Cells.Count; slot++)
                {
                    var label = coopCells[seat][slot];
                    var piece = snapshot.Cells[slot];
                    var button = label.transform.parent.GetComponent<Button>();
                    button.interactable = available && own && piece != null;
                    button.image.color = piece == null ? CoopEmpty : seat == 2 ? CoopEnemy :
                        own && coopSelected == slot ? new Color32(151, 110, 57, 255) : CoopAlly;
                    label.text = piece == null ? "" : $"{CoopHeroName(piece.HeroId)}\n{piece.Stars} star";
                }
            }
            var ownBoard = coopState.Match.Seats[coopState.Seat];
            coopSummon.interactable = available && ownBoard.Food >= Match.Rules.SummonCost && ownBoard.Cells.Any(piece => piece == null);
            var sell = coopSelected >= 0 ? ownBoard.Cells[coopSelected] : null;
            coopSell.interactable = available && sell != null;
            coopSell.GetComponentInChildren<Text>().text = sell == null ? "Sell" : $"Sell  +{DuelBoard.SellFood(sell)} food";
            coopReady.interactable = available;
        }

        private string CoopHeroName(int id)
        {
            var hero = Match.Rules.Heroes.FirstOrDefault(entry => entry.Id == id);
            return hero?.Name ?? id.ToString();
        }

        private void CloseCoopPanel()
        {
            if (!coopOpen) return;
            coopOpen = false;
            ++coopGeneration;
            var state = coopState;
            coopState = null;
            coopPending = null;
            _ = ReleaseCoopSeatAsync(state);
        }

        private async Task ReleaseCoopSeatAsync(CoopGuardOnlineState state)
        {
            if (state == null) return;
            try { await OnlineClient.LeaveCoopAsync(state.RoomCode, state.SeatToken, OnlineLifetimeToken); }
            catch (DuelOnlineException) { }
            catch (OperationCanceledException) when (OnlineLifetimeToken.IsCancellationRequested) { }
        }

        private sealed class CoopPendingCommand
        {
            public CoopPendingCommand(long sequence, DuelCommandKind kind, int source, int target)
            {
                Sequence = sequence;
                Kind = kind;
                Source = source;
                Target = target;
            }

            public long Sequence { get; }
            public DuelCommandKind Kind { get; }
            public int Source { get; }
            public int Target { get; }
        }
    }
}
