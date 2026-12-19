using System;
using System.IO;
using System.Threading;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using Test.Domain.TrunkDuel;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private DuelTutorialSession tutorial;
        private DuelRules practiceRules;
        private Button tutorialPractice;
        private DuelTutorialStep? tutorialFocusStep;
        private Task tutorialWrite = Task.CompletedTask;
        private bool tutorialSaving;
        private string tutorialSaveError;

        internal string TutorialDataDirectory { get; set; }
        internal DuelTutorialStep? TutorialStep => tutorial?.Step;

        private void InstallTutorialControls()
        {
            practiceRules = Match.Rules;
            tutorialPractice = board.AddTutorialPracticeButton(StartTutorialPractice);
            tutorialPractice.gameObject.SetActive(false);
        }

        internal async Task OpenTutorialAsync()
        {
            if (!mounted || OnlineActive || ProgressionOpen || trialActive) return;
            OpenProgression("Loading First Match…");
            int version = progressionVersion;
            try
            {
                var loaded = await LoadTutorialAsync();
                if (!mounted || progressionVersion != version) return;
                tutorial = loaded;
                board.SetTitle("M098 First Match");
                SetTutorialBoard();
                CloseProgression();
            }
            catch (OperationCanceledException) when (!mounted) { }
            catch (Exception error)
            {
                if (mounted && progressionVersion == version)
                    progressionStatus.text = $"Could not load First Match. {error.Message}";
            }
        }

        private Task<DuelTutorialSession> LoadTutorialAsync()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return DuelTutorialSession.LoadAsync(practiceRules, new BrowserProgressStore(), OnlineLifetimeToken);
#else
            string custom = TutorialDataDirectory ?? RainPassCamp.Argument("-trunk-duel-tutorial-data");
            string directory = string.IsNullOrEmpty(custom)
                ? Path.Combine(UnityEngine.Application.persistentDataPath, "M098Tutorial") : custom;
            return DuelTutorialSession.LoadAsync(practiceRules, directory, OnlineLifetimeToken);
#endif
        }

        private bool ApplyTutorial(DuelCommand command)
        {
            if (tutorial == null) return false;
            if (tutorialSaving || ProgressionOpen) return true;
            feedback = tutorial.Apply(command) ? "" : "That action does not complete this step.";
            if (feedback.Length == 0)
            {
                ResetDrag();
                selectedCell = -1;
            }
            SaveTutorialWhenNeeded();
            Render();
            return true;
        }

        private bool AdvanceTutorial(double deltaSeconds)
        {
            if (tutorial == null) return false;
            if (!mounted || ProgressionOpen || tutorialSaving ||
                tutorial.Step is not (DuelTutorialStep.FirstBattle or DuelTutorialStep.SecondBattle)) return true;

            elapsed += deltaSeconds * battleSpeedMultiplier;
            if (elapsed < SecondsPerTick) return true;
            var before = Match;
            var step = tutorial.Step;
            while (elapsed >= SecondsPerTick && tutorial.Step == step)
            {
                elapsed -= SecondsPerTick;
                tutorial.Tick();
                if (tutorial.CanSave && tutorialSaveError == null) break;
            }
            if (tutorial.Match != before) SetTutorialBoard();
            SaveTutorialWhenNeeded();
            Render();
            return true;
        }

        private bool RestartTutorial()
        {
            if (tutorial == null) return false;
            if (ProgressionOpen || tutorialSaving) return true;
            if (tutorialSaveError != null)
            {
                tutorialSaveError = null;
                SaveTutorialWhenNeeded();
                Render();
                return true;
            }
            if (tutorial.Step == DuelTutorialStep.Completed) tutorial.Replay();
            else tutorial.RestartRound();
            SetTutorialBoard();
            Render();
            return true;
        }

        private void SetTutorialBoard()
        {
            Match = tutorial.Match;
            selectedCell = -1;
            tutorialFocusStep = null;
            elapsed = 0;
            feedback = "";
            ResetDrag();
        }

        private void StartTutorialPractice()
        {
            if (tutorial?.Step != DuelTutorialStep.Completed || tutorialSaving || tutorialSaveError != null) return;
            tutorial = null;
            Match = new DuelSession(practiceRules, Seed);
            soloMatch = Match;
            board.SetTitle("M001 Duel");
            feedback = "";
            elapsed = 0;
            selectedCell = -1;
            ResetDrag();
            Render();
            input.SetSelectedGameObject(board.SummonButton.gameObject);
        }

        private void SaveTutorialWhenNeeded()
        {
            if (tutorial == null || !tutorial.CanSave || tutorialSaving || tutorialSaveError != null) return;
            tutorialSaving = true;
            tutorialWrite = SaveTutorialAsync(tutorial);
        }

        private async Task SaveTutorialAsync(DuelTutorialSession session)
        {
            try { await session.SaveAsync(); }
            catch (Exception error) { tutorialSaveError = $"Progress could not be saved. Press Retry save. {error.Message}"; }
            finally
            {
                tutorialSaving = false;
                if (mounted) Render();
            }
        }

        private async Task StopTutorialAsync()
        {
            await tutorialWrite;
            if (tutorial?.CanSave == true)
            {
                try { await tutorial.SaveAsync(); }
                catch (Exception error) { UnityEngine.Debug.LogException(error, this); }
            }
            tutorial = null;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private sealed class BrowserProgressStore : IDuelTutorialProgressStore
        {
            [DllImport("__Internal")]
            private static extern int M098LoadProgress(out int version, out int round, out int completed);

            [DllImport("__Internal")]
            private static extern int M098SaveProgress(int version, int round, int completed);

            public Task<DuelTutorialProgress> ReadAsync(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                int status = M098LoadProgress(out int version, out int round, out int completed);
                if (status == 0) return Task.FromResult<DuelTutorialProgress>(null);
                if (status < 0) throw new IOException("Could not read browser tutorial progress.");
                return Task.FromResult(new DuelTutorialProgress { Version = version, CheckpointRound = round, Completed = completed != 0 });
            }

            public Task WriteAsync(DuelTutorialProgress progress, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (M098SaveProgress(progress.Version, progress.CheckpointRound, progress.Completed ? 1 : 0) == 0)
                    throw new IOException("Could not save browser tutorial progress.");
                return Task.CompletedTask;
            }
        }
#endif

        private void RenderTutorialControls()
        {
            if (tutorialPractice == null) return;
            bool completed = tutorial?.Step == DuelTutorialStep.Completed;
            tutorialPractice.gameObject.SetActive(completed && tutorialSaveError == null);
            tutorialPractice.interactable = completed && !ProgressionOpen && !tutorialSaving;
            board.RenderTutorialControls(tutorial, tutorialSaving || ProgressionOpen, tutorialSaveError != null,
                campaignBattle != null);
            if (tutorial == null || ProgressionOpen || tutorialSaving || tutorialFocusStep == tutorial.Step) return;
            tutorialFocusStep = tutorial.Step;
            input.SetSelectedGameObject(completed && tutorialSaveError == null
                ? tutorialPractice.gameObject : board.TutorialFocus(tutorial.Step));
        }

        private string TutorialFeedback()
        {
            if (tutorial == null) return null;
            if (tutorialSaveError != null) return tutorialSaveError;
            if (tutorialSaving) return "Saving tutorial progress…";
            if (feedback.Length != 0) return feedback;
            return tutorial.Step switch
            {
                DuelTutorialStep.FirstSummon => $"Summon duplicate heroes. {tutorial.SummonsRemaining} left.",
                DuelTutorialStep.FirstMerge => "Drag one Guard onto the other. Adjacent allies light up before the merge.",
                DuelTutorialStep.FirstReady => "The highlighted allies gained a level. Press Ready to start the battle.",
                DuelTutorialStep.FirstBattle => "Watch the battle. The losing side drops one life.",
                DuelTutorialStep.SecondSell => "Select a hero and press Sell to free its tile and get food back.",
                DuelTutorialStep.SecondSummon => "Summon a hero to refill the tile.",
                DuelTutorialStep.SecondBlessing => "Choose one blessing for the remaining battle.",
                DuelTutorialStep.SecondReady => "Press Ready to see your blessing in action.",
                DuelTutorialStep.SecondBattle => "Watch the battle with your chosen blessing.",
                DuelTutorialStep.RetrySecond => "Try the second round again.",
                _ => "First Match complete. Practice M001 or replay the tutorial."
            };
        }
    }
}
