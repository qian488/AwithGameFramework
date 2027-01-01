using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.Realm;
using TrunkDuel.Application.TrunkDuel;

public sealed partial class DuelRoot
{
    private CoopGuardOnlineState coopState;
    private string coopRoomCode = "";
    private RealmCatalog realms;
    private RealmOverview realmOverview;
    private RealmRun realmRun;
    private RealmAttempt realmAttempt;
    private string realmTheme;
    private bool realmSettlementFailed;

    private void ShowCoop()
    {
        Text(sidebar, "Co-op Guard", 22);
        if (coopState == null)
        {
            Text(sidebar, "Prepare two formations together, then repel both enemy waves.", 16);
            Entry("Co-op room code", coopRoomCode, value => coopRoomCode = value);
            ActionButton(sidebar, "Create Lantern Watch room", () => Run(token => EnterCoopAsync(online.CreateCoopAsync(profile.Name, "lantern-watch", token))));
            ActionButton(sidebar, "Create Ember Crossing room", () => Run(token => EnterCoopAsync(online.CreateCoopAsync(profile.Name, "ember-crossing", token))));
            ActionButton(sidebar, "Join Co-op room", () => Run(token => EnterCoopAsync(online.JoinCoopAsync(profile.Name, coopRoomCode.Trim(), token))));
            ActionButton(sidebar, "Back to profile", () => EnterMenu(Route.Online));
            return;
        }
        Text(sidebar, $"Room {coopState.RoomCode} · Stage {coopState.Match.Stage}", 16);
        if (coopState.Paused) Text(sidebar, "Waiting for the other player to reconnect.", 16);
        if (coopState.Match.Phase == CoopGuardPhase.Finished)
            Text(sidebar, $"{coopState.Match.Outcome}" + (coopState.ClearSaved ? " · First clear saved" : ""), 16);
        ActionButton(sidebar, "Leave Co-op room", () => Run(async token =>
        {
            await LeaveRoomAsync(token);
            EnterMenu(Route.Coop);
        }));
    }

    private async Task EnterCoopAsync(Task<CoopGuardOnlineState> create)
    {
        coopState = await create;
        ResetSelection();
        ShowSidebar();
        Render($"Co-op room {coopState.RoomCode}");
    }

    private void PollCoop(double delta)
    {
        if (coopState == null) return;
        onlinePoll += delta;
        if (onlinePoll < 0.3) return;
        onlinePoll = 0;
        Run(async token =>
        {
            var previous = coopState;
            coopState = await online.CoopStateAsync(previous.RoomCode, previous.SeatToken, token);
            if (previous.Match.Wave != coopState.Match.Wave) ResetSelection();
            if (previous.Match.Phase != coopState.Match.Phase || previous.Paused != coopState.Paused ||
                previous.ClearSaved != coopState.ClearSaved) ShowSidebar();
        });
    }

    private void SendCoop(DuelCommandKind kind, int source, int target) => Run(async token =>
    {
        var room = coopState;
        coopState = await online.CoopCommandAsync(room.RoomCode, room.SeatToken, room.Sequence + 1, kind, source, target, token);
        if (coopState.Accepted) ResetSelection();
        Render(coopState.Accepted ? "" : "The co-op board declined that action.");
    });

    private async Task OpenRealmAsync(CancellationToken token)
    {
        realms ??= await RealmCatalog.LoadAsync(layout, token);
        realmOverview = await online.RealmAsync(profile.Name, token);
        EnterMenu(Route.Realm);
    }

    private void ShowRealm()
    {
        Text(sidebar, "Alien Realm", 22);
        Text(sidebar, $"{realmOverview.TotalStars} stars · {realmOverview.Gold} gold · {realmOverview.Shards} shards", 16);
        ActionButton(sidebar, "Back to profile", () => EnterMenu(Route.Online));
        if (realmRun != null)
        {
            if (realmSettlementFailed) ActionButton(sidebar, "Retry realm settlement", () => Run(SettleRealmAsync));
            return;
        }
        foreach (var stage in realmOverview.Stages)
        {
            var choice = ActionButton(sidebar, $"{stage.Name} · {stage.BestStars}★", () => Run(async token =>
            {
                realmAttempt = await online.StartRealmAsync(profile.Name, stage.Id, realms.Fingerprint, token);
                realmRun = new RealmRun(realms, stage.Id, realmAttempt.Formation);
                realmTheme = stage.ThemeKey;
                realmSettlementFailed = false;
                match = realmRun.Match;
                ResetSelection();
                ShowSidebar();
                Render("Finish within three rounds. Your actions will be replayed on the server.");
            }));
            choice.Disabled = !stage.Unlocked;
        }
        for (int i = 0; i < realmOverview.Formation.Length; i++)
        {
            int slot = i;
            var choices = new Godot.OptionButton();
            sidebar.AddChild(choices);
            var owned = profile.Collection.OwnedHeroIds;
            for (int option = 0; option < owned.Count; option++)
            {
                int id = owned[option];
                choices.AddItem($"Realm slot {slot + 1} · {layout.HeroDefinitions.First(hero => hero.Id == id).Name}", id);
                if (realmOverview.Formation[slot] == id) choices.Select(option);
            }
            choices.ItemSelected += index => Run(async token =>
            {
                int id = choices.GetItemId((int)index);
                int[] formation = realmOverview.Formation.ToArray();
                int existing = Array.IndexOf(formation, id);
                if (existing >= 0) formation[existing] = formation[slot];
                formation[slot] = id;
                realmOverview = await online.SaveRealmFormationAsync(profile.Name, formation, token);
                ShowSidebar();
            });
        }
        foreach (var reward in realmOverview.Rewards)
        {
            var claim = ActionButton(sidebar, $"Claim {reward.Stars}★ reward", () => Run(async token =>
            {
                realmOverview = await online.ClaimRealmRewardAsync(profile.Name, reward.Stars, token);
                ShowSidebar();
            }));
            claim.Disabled = reward.Claimed || realmOverview.TotalStars < reward.Stars;
        }
    }

    private async Task SettleRealmAsync(CancellationToken token)
    {
        RealmSettlement result;
        try { result = await online.SettleRealmAsync(profile.Name, realmAttempt.Id, realmRun.Commands, token); }
        catch
        {
            realmSettlementFailed = true;
            ShowSidebar();
            throw;
        }
        realmOverview = result.Overview;
        realmRun = null;
        realmTheme = null;
        realmSettlementFailed = false;
        ShowSidebar();
        Render($"Realm result · {result.Stars} stars");
    }

    private async Task SmokeOnlineAsync()
    {
        string handle = "Native" + Guid.NewGuid().ToString("N").Substring(0, 6);
        profile = await online.ProfileAsync(handle, Lifetime);
        EnterMenu(Route.Online);
        await AcceptRoomAsync(online.CreateAsync(profile.Name, Lifetime));
        await AcceptRoomAsync(online.AddBotAsync(onlineState.RoomCode, onlineState.SeatToken, token: Lifetime));
        summon.EmitSignal(Godot.BaseButton.SignalName.Pressed);
        await pending;
        Must(onlineState.Match.Seats[PlayerSeat].Cells.Any(piece => piece != null), "Online bot room did not receive the Godot summon command.");
        await LeaveRoomAsync(Lifetime);

        EnterMenu(Route.Coop);
        await EnterCoopAsync(online.CreateCoopAsync(profile.Name, "lantern-watch", Lifetime));
        using var second = new DuelOnlineClient(serverPort);
        var guest = await second.JoinCoopAsync(handle + "B", coopState.RoomCode, Lifetime);
        coopState = await online.CoopStateAsync(coopState.RoomCode, coopState.SeatToken, Lifetime);
        Render();
        summon.EmitSignal(Godot.BaseButton.SignalName.Pressed);
        await pending;
        Must(PlayerBoard().Cells.Any(piece => piece != null), "Co-op server did not accept the Godot summon.");
        guest = await second.CoopCommandAsync(guest.RoomCode, guest.SeatToken, guest.Sequence + 1, DuelCommandKind.Summon, token: Lifetime);
        ready.EmitSignal(Godot.BaseButton.SignalName.Pressed);
        await pending;
        guest = await second.CoopCommandAsync(guest.RoomCode, guest.SeatToken, guest.Sequence + 1, DuelCommandKind.Ready, token: Lifetime);
        coopState = await online.CoopStateAsync(coopState.RoomCode, coopState.SeatToken, Lifetime);
        Render();
        Must(guest.Match.Phase == CoopGuardPhase.Fighting && arena.IsVisibleInTree(), "Co-op did not start a three-board fight.");
        await LeaveRoomAsync(Lifetime);
    }
}
