using System;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Journey;
using Test.Application.TrunkDuel;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private Task LoadJourneyAsync(string name) => JourneyRequestAsync(name,
            () => OnlineClient.JourneyAsync(name, OnlineLifetimeToken),
            overview => ShowJourneyChapters(name, overview), open: true);

        private Task JourneyRequestAsync(string name, Func<Task<JourneyOverview>> request,
            Action<JourneyOverview> render, bool open = false) => RunProgressionAsync(async () =>
        {
            if (open)
            {
                OpenProgression("Loading Main Journey…");
                AddJourneyNavigation(name, "M001 Journey Refresh", "Refresh", () => _ = LoadJourneyAsync(name));
            }

            int view = progressionVersion;
            try
            {
                var overview = await request();
                if (IsJourneyPage(name, view)) render(overview);
            }
            catch (DuelOnlineException)
            {
                if (IsJourneyPage(name, view))
                    progressionStatus.text = "Journey unavailable. Try again or refresh.";
            }
        });

        private bool IsJourneyPage(string name, int view) =>
            mounted && profile?.Name == name && ProgressionOpen && progressionVersion == view;

        private void ShowJourneyChapters(string name, JourneyOverview overview)
        {
            OpenProgression(JourneyStatus("Main Journey", overview));
            foreach (var chapter in overview.Chapters)
            {
                var row = AddProfileButtonRow($"M001 Journey Chapter Row {chapter.Id}");
                row.GetComponent<LayoutElement>().preferredHeight = 65;
                var detail = AddText(row, $"M001 Journey Chapter {chapter.Id}",
                    $"{chapter.Title}  |  {chapter.Progress} / {chapter.Target}\n{chapter.Objective}", 65);
                detail.fontSize = 16;
                detail.GetComponent<LayoutElement>().flexibleWidth = 3;

                bool ready = chapter.Progress >= chapter.Target;
                string state = chapter.Delivered ? "Sent to inbox" : !chapter.Unlocked ? "Locked" :
                    ready ? "Send reward" : "In progress";
                AddButton(row, $"M001 Journey Deliver {chapter.Id}", state, () => _ = JourneyRequestAsync(name,
                    () => OnlineClient.CompleteJourneyChapterAsync(name, chapter.Id, OnlineLifetimeToken),
                    updated => ShowJourneyChapters(name, updated))).interactable =
                    chapter.Unlocked && !chapter.Delivered && ready;
            }

            AddButton(progressionRows, "M001 Journey Inbox", $"Inbox  |  {overview.UnreadCount} unread", () =>
                _ = JourneyRequestAsync(name, () => OnlineClient.JourneyAsync(name, OnlineLifetimeToken),
                    updated => ShowJourneyInbox(name, updated)));
            AddJourneyNavigation(name, "M001 Journey Refresh", "Refresh", () => _ = LoadJourneyAsync(name));
        }

        private void ShowJourneyInbox(string name, JourneyOverview overview)
        {
            OpenProgression(JourneyStatus("Journey Inbox", overview));
            AddText(progressionRows, "M001 Journey Unread", $"{overview.UnreadCount} unread", 26);
            if (overview.Mail.Length == 0)
                AddText(progressionRows, "M001 Journey Empty", "Chapter rewards will arrive here.", 42);
            foreach (var mail in overview.Mail)
            {
                string state = mail.Claimed ? "Claimed" : mail.Read ? "Read" : "Unread";
                AddButton(progressionRows, $"M001 Journey Mail {mail.ChapterId}", $"{mail.Title}  |  {state}", () =>
                    _ = JourneyRequestAsync(name,
                        () => OnlineClient.ReadJourneyMailAsync(name, mail.ChapterId, OnlineLifetimeToken),
                        updated => ShowJourneyMessage(name, updated, mail.ChapterId)));
            }

            AddJourneyNavigation(name, "M001 Journey Chapters", "Back to chapters", () => _ = LoadJourneyAsync(name));
        }

        private void ShowJourneyMessage(string name, JourneyOverview overview, int chapterId)
        {
            var mail = overview.Mail.FirstOrDefault(message => message.ChapterId == chapterId);
            if (mail == null)
            {
                ShowJourneyInbox(name, overview);
                return;
            }

            OpenProgression(JourneyStatus(mail.Title, overview));
            AddText(progressionRows, "M001 Journey Message State", mail.Claimed ? "Reward claimed" : "Reward ready", 52);
            AddButton(progressionRows, $"M001 Journey Claim {chapterId}",
                $"{(mail.Claimed ? "Claimed" : "Claim reward")}  |  {ActivityRewardText(mail.Gold, mail.Shards)}", () =>
                    _ = JourneyRequestAsync(name,
                        () => OnlineClient.ClaimJourneyMailAsync(name, chapterId, OnlineLifetimeToken),
                        updated => ShowJourneyMessage(name, updated, chapterId))).interactable = !mail.Claimed;
            AddJourneyNavigation(name, "M001 Journey Back Inbox", "Back to inbox", () =>
                _ = JourneyRequestAsync(name, () => OnlineClient.JourneyAsync(name, OnlineLifetimeToken),
                    updated => ShowJourneyInbox(name, updated)));
        }

        private void AddJourneyNavigation(string name, string control, string caption, Action navigate)
        {
            var actions = AddProfileButtonRow("M001 Journey Navigation");
            var back = AddButton(actions, "M001 Journey Profile", "Back to profile", () => _ = ReturnFromJourneyAsync(name));
            AddButton(actions, control, caption, navigate);
            input.SetSelectedGameObject(back.gameObject);
        }

        private Task ReturnFromJourneyAsync(string name) => RunProgressionAsync(async () =>
        {
            int view = progressionVersion;
            var updated = await OnlineClient.ProfileAsync(name, OnlineLifetimeToken);
            if (!IsJourneyPage(name, view)) return;
            SetDuelProfile(updated);
            RenderProfile();
        });

        private static string JourneyStatus(string heading, JourneyOverview overview) =>
            $"{heading}  |  {overview.Gold} gold  |  {overview.Shards} shards";
    }
}
