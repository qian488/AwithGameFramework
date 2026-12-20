using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using Test.Domain.TrunkDuel;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private TrunkDuelCampaignBattle campaignBattle;
        private DuelSession suspendedPractice;
        private double suspendedElapsed;
        private int scoutedEnemySlot = -1;
        private int hoveredEnemySlot = -1;

        internal string CampaignDataDirectory { get; set; }

        private int ActiveScoutedEnemySlot =>
            campaignBattle != null &&
            hoveredEnemySlot >= 0 &&
            hoveredEnemySlot < Match.Opponent.Cells.Count &&
            Match.Opponent.Cells[hoveredEnemySlot] != null
                ? hoveredEnemySlot
                : scoutedEnemySlot;

        private string GetCampaignSaveDirectory()
        {
            string path = CampaignDataDirectory ?? RainPassCamp.Argument("-trunk-duel-campaign-data");
            return string.IsNullOrEmpty(path)
                ? Path.Combine(UnityEngine.Application.persistentDataPath, "TrunkDuelCampaign")
                : path;
        }

        private void StartCampaignBattle(int stageNumber)
        {
            DuelSession practice = suspendedPractice ?? Match;
            TrunkDuelCampaignBattle next = campaignOverlay.CreateBattle(stageNumber, practice.Rules);
            EnterCampaignBattle(next, keepScout: false);
        }

        private void EnterCampaignBattle(TrunkDuelCampaignBattle next, bool keepScout)
        {
            if (campaignBattle == null)
            {
                suspendedPractice = Match;
                suspendedElapsed = elapsed;
            }

            campaignOverlay.SetOpen(false);
            campaignBattle = next;
            Match = next.Match;
            elapsed = 0;
            board.SetTitle($"{next.Stage.StageCode} · {next.Stage.Name}");
            ResetCampaignBoardInput();
            if (!keepScout) scoutedEnemySlot = -1;
            hoveredEnemySlot = -1;
            Render();
            FocusControl(next.IsRetryAfterDefeat ? board.FormationAdviceButton.gameObject : board.ReadyButton.gameObject);
        }

        private void ReturnToCampaign()
        {
            Match = suspendedPractice;
            elapsed = suspendedElapsed;
            campaignBattle = null;
            suspendedPractice = null;
            scoutedEnemySlot = -1;
            hoveredEnemySlot = -1;
            ResetCampaignBoardInput();
            board.SetTitle("M001 Duel");
            campaignOverlay.SetOpen(true);
            Render();
        }

        private void ResetCampaignBoardInput()
        {
            ClearFormationAdvice();
            ClearSquadComparison();
            ResetDrag();
            selectedCell = -1;
            hoveredEnemySlot = -1;
            ClearSellConfirm();
            feedback = "";
        }

        private void ApplyCampaignPlacement(int source, int target)
        {
            IReadOnlyList<int> buffedAllies = DuelBoard.PreviewMerge(Match.Rules, Match.Player.Cells, source, target);
            int nextStars = (Match.Player.Cells[target]?.Stars ?? 1) + 1;
            if (Match.TryMerge(source, target))
            {
                board.TriggerMergeFx(target, nextStars, buffedAllies);
                uiSound?.PlayOneShot(SfxSynergyUnlock, 0.78f);
                return;
            }
            if (campaignBattle.TryReposition(source, target))
                uiSound?.PlayOneShot(SfxUiConfirm, 0.50f);
        }

        private void ScoutEnemy(int slot)
        {
            if (campaignBattle == null || !CanPrepare || pointer.HasValue || Match.Opponent.Cells[slot] == null)
                return;
            scoutedEnemySlot = slot;
            uiSound?.PlayOneShot(SfxUiConfirm, 0.50f);
            Render();
        }

        private void HoverEnemy(int slot)
        {
            if (campaignBattle == null || !CanPrepare || pointer.HasValue)
            {
                if (hoveredEnemySlot != -1)
                {
                    hoveredEnemySlot = -1;
                    Render();
                }

                return;
            }

            int nextHover = slot >= 0 && slot < Match.Opponent.Cells.Count && Match.Opponent.Cells[slot] != null
                ? slot
                : -1;
            if (nextHover == hoveredEnemySlot)
            {
                return;
            }

            hoveredEnemySlot = nextHover;
            Render();
        }

        private void AdvanceToNextCampaignStage()
        {
            if (campaignBattle == null ||
                campaignBattle.Result == null ||
                !campaignBattle.Result.Victory ||
                ProgressionOpen)
            {
                return;
            }

            if (!campaignBattle.TryGetNextStage(out TrunkDuelStageSpec nextStage))
            {
                return;
            }

            uiSound?.PlayOneShot(SfxUiConfirm, 0.72f);
            StartCampaignBattle(nextStage.StageNumber);
        }

        private void OpenCampaignRelicDraft()
        {
            if (campaignBattle == null ||
                campaignBattle.Result == null ||
                !campaignBattle.Result.Victory ||
                ProgressionOpen ||
                !campaignOverlay.HasPendingRelicDraft)
            {
                return;
            }

            ExitBattleToRelicDraft();
        }

        private void CompareCampaignRelics()
        {
            if (campaignBattle?.Result?.Victory != false || ProgressionOpen || !campaignOverlay.HasPendingRelicDraft)
                return;

            TrunkDuelCampaignBattle lostBattle = campaignBattle;
            ExitBattleToRelicDraft(lostBattle);
        }

        private void ExitBattleToRelicDraft(TrunkDuelCampaignBattle comparison = null)
        {
            uiSound?.PlayOneShot(SfxSynergyUnlock, 0.72f);
            Match = suspendedPractice;
            elapsed = suspendedElapsed;
            campaignBattle = null;
            suspendedPractice = null;
            scoutedEnemySlot = -1;
            hoveredEnemySlot = -1;
            ResetCampaignBoardInput();
            board.SetTitle("M001 Duel");
            campaignOverlay.OpenRelicDraftTab(comparison, ResumeWithDraftedRelic);
            Render();
        }

        private void ResumeWithDraftedRelic(TrunkDuelCampaignBattle retry)
        {
            EnterCampaignBattle(retry, keepScout: false);
            feedback = "Relic equipped. Your formation and food are ready for another attempt.";
            Render();
            FocusControl(board.ReadyButton.gameObject);
        }

        private void AutoArrangeCampaignFormation()
        {
            if (campaignBattle == null || !CanPrepare || ProgressionOpen)
            {
                return;
            }

            ResetDrag();
            selectedCell = -1;
            ClearSellConfirm();
            int moved = campaignBattle.AutoArrangeFormation();
            if (moved > 0)
            {
                uiSound?.PlayOneShot(SfxSynergyUnlock, 0.72f);
                feedback = string.Format(
                    CultureInfo.InvariantCulture,
                    "Auto-arranged {0} units (Frontline / Backline)",
                    moved);
            }
            else
            {
                uiSound?.PlayOneShot(SfxUiConfirm, 0.50f);
                feedback = "Formation already arranged (Frontline / Backline).";
            }

            Render();
        }

        private void RenderCampaignBattle()
        {
            InvalidateFormationAdvice();
            if (Match.Phase == DuelPhase.Finished && campaignBattle.Result == null)
                campaignOverlay.CompleteBattle(campaignBattle);

            board.RenderCampaignControls(
                campaignBattle,
                campaignOverlay.FormatActiveBuild(),
                feedback,
                ActiveScoutedEnemySlot,
                campaignBattle.FormatStarChecklist(),
                FormationAdviceText(),
                formationSearch != null,
                formationSearch == null ? suggestedFormationMove : null,
                searchedFormation != null,
                showingSquadComparison,
                squadSearch != null,
                squadOptions);
        }
    }
}
