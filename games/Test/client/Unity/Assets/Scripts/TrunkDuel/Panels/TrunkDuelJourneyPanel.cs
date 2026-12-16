using System;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Journey;
using Test.Application.TrunkDuel;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelJourneyPanel
    {
        private readonly TrunkDuelView host;

        internal TrunkDuelJourneyPanel(TrunkDuelView host) => this.host = host;

        internal Task OpenAsync(string name) => RequestAsync(name,
            () => host.OnlineClient.JourneyAsync(name, host.OnlineLifetimeToken),
            overview => ShowChapters(name, overview), open: true);

        private Task RequestAsync(string name, Func<Task<JourneyOverview>> request,
            Action<JourneyOverview> render, bool open = false) => host.RunProgressionOperationAsync(async () =>
        {
            if (open)
            {
                host.OpenProgressionPage("Loading Main Journey…");
                AddNavigation(name, "M001 Journey Refresh", "Refresh", () => _ = OpenAsync(name));
            }

            int view = host.ProgressionVersion;
            try
            {
                var overview = await request();
                if (host.IsProfileProgressionPage(name, view)) render(overview);
            }
            catch (DuelOnlineException)
            {
                if (host.IsProfileProgressionPage(name, view))
                    host.SetProgressionStatus("Journey unavailable. Try again or refresh.");
            }
        });

        private void ShowChapters(string name, JourneyOverview overview)
        {
            host.OpenProgressionPage(FormatHeader("Main Journey", overview));
            foreach (var chapter in overview.Chapters)
            {
                var row = host.CreateProfileButtonRow($"M001 Journey Chapter Row {chapter.Id}");
                row.GetComponent<LayoutElement>().preferredHeight = 65;
                var detail = TrunkDuelUiWidgets.AddText(row, $"M001 Journey Chapter {chapter.Id}",
                    $"{chapter.Title}  |  {chapter.Progress} / {chapter.Target}\n{chapter.Objective}", 65);
                detail.fontSize = 16;
                detail.GetComponent<LayoutElement>().flexibleWidth = 3;

                bool ready = chapter.Progress >= chapter.Target;
                string state = chapter.Delivered ? "Sent to inbox" : !chapter.Unlocked ? "Locked" :
                    ready ? "Send reward" : "In progress";
                TrunkDuelUiWidgets.AddButton(row, $"M001 Journey Deliver {chapter.Id}", state, () => _ = RequestAsync(name,
                    () => host.OnlineClient.CompleteJourneyChapterAsync(name, chapter.Id, host.OnlineLifetimeToken),
                    updated => ShowChapters(name, updated))).interactable =
                    chapter.Unlocked && !chapter.Delivered && ready;
            }

            TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Journey Inbox", $"Inbox  |  {overview.UnreadCount} unread", () =>
                _ = RequestAsync(name, () => host.OnlineClient.JourneyAsync(name, host.OnlineLifetimeToken),
                    updated => ShowInbox(name, updated)));
            AddNavigation(name, "M001 Journey Refresh", "Refresh", () => _ = OpenAsync(name));
        }

        private void ShowInbox(string name, JourneyOverview overview)
        {
            host.OpenProgressionPage(FormatHeader("Journey Inbox", overview));
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Journey Unread", $"{overview.UnreadCount} unread", 26);
            if (overview.Mail.Length == 0)
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Journey Empty", "Chapter rewards will arrive here.", 42);
            foreach (var mail in overview.Mail)
            {
                string state = mail.Claimed ? "Claimed" : mail.Read ? "Read" : "Unread";
                TrunkDuelUiWidgets.AddButton(host.ProgressionRows, $"M001 Journey Mail {mail.ChapterId}", $"{mail.Title}  |  {state}", () =>
                    _ = RequestAsync(name,
                        () => host.OnlineClient.ReadJourneyMailAsync(name, mail.ChapterId, host.OnlineLifetimeToken),
                        updated => ShowMessage(name, updated, mail.ChapterId)));
            }

            AddNavigation(name, "M001 Journey Chapters", "Back to chapters", () => _ = OpenAsync(name));
        }

        private void ShowMessage(string name, JourneyOverview overview, int chapterId)
        {
            var mail = overview.Mail.FirstOrDefault(message => message.ChapterId == chapterId);
            if (mail == null)
            {
                ShowInbox(name, overview);
                return;
            }

            host.OpenProgressionPage(FormatHeader(mail.Title, overview));
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Journey Message State", mail.Claimed ? "Reward claimed" : "Reward ready", 52);
            TrunkDuelUiWidgets.AddButton(host.ProgressionRows, $"M001 Journey Claim {chapterId}",
                $"{(mail.Claimed ? "Claimed" : "Claim reward")}  |  {TrunkDuelUiWidgets.FormatReward(mail.Gold, mail.Shards)}", () =>
                    _ = RequestAsync(name,
                        () => host.OnlineClient.ClaimJourneyMailAsync(name, chapterId, host.OnlineLifetimeToken),
                        updated => ShowMessage(name, updated, chapterId))).interactable = !mail.Claimed;
            AddNavigation(name, "M001 Journey Back Inbox", "Back to inbox", () =>
                _ = RequestAsync(name, () => host.OnlineClient.JourneyAsync(name, host.OnlineLifetimeToken),
                    updated => ShowInbox(name, updated)));
        }

        private void AddNavigation(string name, string control, string caption, Action navigate)
        {
            var actions = host.CreateProfileButtonRow("M001 Journey Navigation");
            var back = TrunkDuelUiWidgets.AddButton(actions, "M001 Journey Profile", "Back to profile", () => _ = ReturnToProfileAsync(name));
            TrunkDuelUiWidgets.AddButton(actions, control, caption, navigate);
            host.FocusControl(back.gameObject);
        }

        private Task ReturnToProfileAsync(string name) => host.RunProgressionOperationAsync(async () =>
        {
            int view = host.ProgressionVersion;
            var updated = await host.OnlineClient.ProfileAsync(name, host.OnlineLifetimeToken);
            if (!host.IsProfileProgressionPage(name, view)) return;
            host.SetProfileSnapshot(updated);
            host.ShowProfilePage();
        });

        private static string FormatHeader(string heading, JourneyOverview overview) =>
            $"{heading}  |  {overview.Gold} gold  |  {overview.Shards} shards";
    }
}
