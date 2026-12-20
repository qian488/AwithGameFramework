using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private static readonly long FormationAdviceBudget = System.Math.Max(1, Stopwatch.Frequency / 500);
        private IEnumerator<TrunkDuelFormationMove> formationSearch;
        private DuelPiece[] searchedFormation;
        private TrunkDuelFormationMove suggestedFormationMove;

        private bool CanSuggestFormation =>
            campaignBattle?.IsRetryAfterDefeat == true && CanPrepare && !ProgressionOpen;

        private void CheckOrApplyFormationMove()
        {
            if (!CanSuggestFormation || pointer.HasValue || formationSearch != null) return;
            InvalidateFormationAdvice();
            if (suggestedFormationMove != null)
            {
                TrunkDuelFormationMove move = suggestedFormationMove;
                string name = TrunkDuelExtendedCatalog.GetHero(Match.Player.Cells[move.Source].HeroId).Name;
                if (campaignBattle.TryReposition(move.Source, move.Target))
                {
                    ResetCampaignBoardInput();
                    feedback = $"{name} moved to {FormatFormationTile(move.Target)}. Choose Ready to try this formation.";
                    uiSound?.PlayOneShot(SfxUiConfirm, 0.65f);
                    Render();
                    FocusControl(board.ReadyButton.gameObject);
                }
                return;
            }

            if (searchedFormation != null) return;
            searchedFormation = Match.Player.Cells.ToArray();
            formationSearch = campaignBattle.EvaluateFormationMoves().GetEnumerator();
            feedback = "";
            Render();
        }

        private void TickFormationAdvice()
        {
            if (formationSearch == null) return;
            InvalidateFormationAdvice();
            if (formationSearch == null) return;

            long started = Stopwatch.GetTimestamp();
            while (formationSearch.MoveNext())
            {
                TrunkDuelFormationMove candidate = formationSearch.Current;
                if (candidate.IsBetterThan(suggestedFormationMove)) suggestedFormationMove = candidate;
                if (Stopwatch.GetTimestamp() - started >= FormationAdviceBudget) return;
            }

            formationSearch.Dispose();
            formationSearch = null;
            Render();
        }

        private void InvalidateFormationAdvice()
        {
            if (searchedFormation != null &&
                (!CanSuggestFormation || !searchedFormation.SequenceEqual(Match.Player.Cells))) ClearFormationAdvice();
        }

        private void ClearFormationAdvice()
        {
            formationSearch?.Dispose();
            formationSearch = null;
            searchedFormation = null;
            suggestedFormationMove = null;
        }

        private string FormationAdviceText()
        {
            if (!CanSuggestFormation) return null;
            if (formationSearch != null) return "Checking single moves against this enemy. You can keep preparing.";
            if (searchedFormation == null) return "Choose Suggest Move to compare this formation with one change.";
            if (suggestedFormationMove == null)
                return "No single move improved this formation. Try a summon, merge or roster change.";

            TrunkDuelFormationMove move = suggestedFormationMove;
            string name = TrunkDuelExtendedCatalog.GetHero(searchedFormation[move.Source].HeroId).Name;
            DuelPiece destination = searchedFormation[move.Target];
            string instruction = destination == null
                ? $"{name}: {FormatFormationTile(move.Source)} → {FormatFormationTile(move.Target)}"
                : $"Swap {name} and {TrunkDuelExtendedCatalog.GetHero(destination.HeroId).Name}";
            string effect = move.After.Victory
                ? $"Projected victory · {move.After.AllyHealthPercent}% squad HP"
                : $"Projected defeat · {move.After.AllyHealthPercent}% squad HP · enemy HP {move.Before.EnemyHealth:n0} → {move.After.EnemyHealth:n0}";
            return $"{instruction} · {effect}";
        }

        private string FormatFormationTile(int slot) =>
            $"row {slot / Match.Rules.Columns + 1}, column {slot % Match.Rules.Columns + 1}";
    }
}
