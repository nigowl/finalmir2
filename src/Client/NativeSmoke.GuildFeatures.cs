using Godot;
using System.Text.Json;
using Mir2;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyGuildFeatures()
    {
        stage = "guild features second original TCP client";
        using var leader = new GameConnection(); var lead = new GameState(); var received = new List<Packet>();
        async Task LeadUntil(Func<bool> condition) => await Until(() =>
        {
            while (leader.Received.TryDequeue(out var packet)) { lead.Apply(packet); received.Add(packet); }
            if (leader.Errors.TryDequeue(out var error)) throw new IOException(error);
            return condition();
        });
        await ToSignal(GetTree().CreateTimer(5.2), SceneTreeTimer.SignalName.Timeout);
        await leader.Connect(Client.Assets.Host, Client.Assets.GamePort); await LeadUntil(() => received.Any(p => p is S.Connected));
        await leader.Send(new C.ClientVersion { VersionHash = [] }); await LeadUntil(() => received.Any(p => p is S.ClientVersion));
        await leader.Send(new C.Login { AccountID = "NativeGuild", Password = "Native123" }); await LeadUntil(() => lead.Characters.Count > 0);
        await leader.Send(new C.StartGame { CharacterIndex = lead.Characters.Single().Index }); await LeadUntil(() => lead.User != null && lead.InGuild);
        await leader.Send(new C.GuildRallyRequest());
        received.RemoveAll(p => p is S.Chat);
        await leader.Send(new C.Chat { Message = "@GUILDTEMPLATE gang" });
        await LeadUntil(() => lead.Guild?.GuildRankName == "帮主" && received.OfType<S.Chat>().Any(p => p.Message.StartsWith("已应用帮会")));
        if (!State.InGuild)
        {
        stage = "original guild invitation and current permission";
        packets.RemoveAll(p => p is S.Chat);
        if (!State.AllowGuildInvitations) Client.ToggleGuildInvitations();
        await Until(() => packets.OfType<S.Chat>().Any(p => p.Message.Contains("行会") && p.Message.Contains("邀请") || p.Message.Contains("guild", StringComparison.OrdinalIgnoreCase) && p.Message.Contains("invit", StringComparison.OrdinalIgnoreCase)));
        received.RemoveAll(p => p is S.Chat);
        await leader.Send(new C.EditGuildMember { ChangeType = 0, Name = State.User!.Name });
        await LeadUntil(() => State.GuildInvitation.Length > 0 || received.Any(p => p is S.Chat));
        if (State.GuildInvitation.Length == 0) throw new Exception("原邀请被拒绝：" + string.Join("；", received.OfType<S.Chat>().Select(p => p.Message)));
        Client.RespondGuildInvitation(true);
        }
        Client.OpenGuild();
        await Until(() => State.InGuild && State.GuildRanks.Count == 5 && State.Me?.GuildName.Length > 0);
        if (State.Guild!.MyRankId != 4 || State.Guild.MyOptions != GuildRankOptions.CanStoreItem) throw new Exception("真实套模板后加入的普通成员权限错误。");
        Client.SelectGuildPage(1); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var rows = WindowField<VBoxContainer>("guildMemberRows").GetChildren().OfType<HBoxContainer>().ToArray();
        foreach (var row in rows) CheckHorizontalRow(row, 4);
        CheckHorizontalRow((HBoxContainer)Client.FindChild("GuildRecruitRow", true, false), 2);
        await Screenshot("guild-members-aligned");
        Client.SelectGuildPage(2); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var grid = (GridContainer)Client.FindChild("GuildPermissionGrid", true, false);
        var options = grid.GetChildren().OfType<CheckButton>().ToArray();
        if (options.Length != 8) throw new Exception("权限网格不是八项。");
        for (var i = 0; i < options.Length; i += 2)
            if (options[i].Position.Y != options[i + 1].Position.Y || options[i].Size != options[i + 1].Size || options[i].GetRect().End.X + 11.5f > options[i + 1].Position.X || options[i + 1].GetRect().End.X > grid.Size.X + .5f)
                throw new Exception("权限选项上下边缘、间隔或边界不一致。");
        await Screenshot("guild-permissions-aligned");
        var names = WindowField<Control>("guildRanksPage").GetChild<VBoxContainer>(0);
        foreach (var row in names.GetChildren().OfType<HBoxContainer>()) CheckHorizontalRow(row, 2);
        Client.SelectGuildPage(3); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var hint = WindowField<Label>("guildStorageAccess");
        if (!hint.Text.Contains("仅可存入")) throw new Exception("普通会员没有显示取出权限说明。");
        Client.RetrieveGuildItem(0); await Screenshot("guild-storage-permission-hint");
        WindowCall("CloseGuild"); WindowField<Control>("inventory").Hide();
        stage = "original TCP public shop purchase of guild rally item";
        Client.Send(new C.PublicShopCatalogRequest()); await Until(() => State.PublicShop?.Items.Any(entry => State.Items.GetValueOrDefault(entry.ItemIndex)?.Name == GuildRally.Name) == true);
        var offer = State.PublicShop!.Items.Single(entry => State.Items[entry.ItemIndex].Name == GuildRally.Name);
        var gold = State.User!.Gold; var owned = State.User.Inventory.Where(item => item?.ItemIndex == offer.ItemIndex).Sum(item => item.Count); packets.RemoveAll(p => p is S.PublicShopResult);
        Client.Send(new C.PublicShopBuy { RequestId = 77101, ItemIndex = offer.ItemIndex, UnitPrice = offer.Price, Count = 1 });
        await Until(() => packets.OfType<S.PublicShopResult>().Any(p => p.RequestId == 77101));
        if (!packets.OfType<S.PublicShopResult>().Last().Success || State.User.Gold != gold - offer.Price || State.User.Inventory.Where(item => item?.ItemIndex == offer.ItemIndex).Sum(item => item.Count) != owned + 1)
            throw new Exception("商城购买没有实际扣费、入包或回执失败。");
        stage = "rally firework, native confirmation and refusal";
        await LeadUntil(() => lead.User!.Inventory.Any(item => item != null && GuildRally.IsItem(item.Info)));
        var arrow = lead.User!.Inventory.First(item => item != null && GuildRally.IsItem(item.Info)); var count = arrow.Count;
        received.RemoveAll(p => p is S.UseItem);
        await leader.Send(new C.UseItem { UniqueID = arrow.UniqueID, Grid = MirGridType.Inventory });
        var dialog = (ConfirmationDialog)Client.FindChild("GuildRallyConfirmation", true, false);
        await Until(() => dialog.Visible); await LeadUntil(() => received.OfType<S.UseItem>().Any());
        if (!received.OfType<S.UseItem>().Last().Success || arrow.Count != count - 1) throw new Exception("真实使用没有消耗恰好一支。");
        await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
        Capture(System.IO.Path.ChangeExtension(Argument("--screenshot"), "guild-rally-launch.png"));
        await ToSignal(GetTree().CreateTimer(.8), SceneTreeTimer.SignalName.Timeout);
        if (Client.World.GuildFireworkCount != 1) throw new Exception("烟花表现未接收或未保持独立事件。");
        Capture(System.IO.Path.ChangeExtension(Argument("--screenshot"), "guild-rally-firework-and-invitation.png"));
        var location = State.User.Location; await ClickSelectionControl(dialog.GetCancelButton());
        await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
        if (State.User.Location != location || dialog.Visible) throw new Exception("拒绝集结仍移动或弹窗未关闭。");
        received.RemoveAll(p => p is S.UseItem); await leader.Send(new C.UseItem { UniqueID = arrow.UniqueID, Grid = MirGridType.Inventory });
        await LeadUntil(() => received.OfType<S.UseItem>().Any());
        if (received.OfType<S.UseItem>().Last().Success || arrow.Count != count - 1) throw new Exception("冷却内重复使用仍扣物品。");
        await ToSignal(GetTree().CreateTimer(60.5), SceneTreeTimer.SignalName.Timeout);
        stage = "rally accept and actual adjacent teleport";
        await leader.Send(new C.UseItem { UniqueID = arrow.UniqueID, Grid = MirGridType.Inventory }); await Until(() => dialog.Visible);
        await ClickSelectionControl(dialog.GetOkButton());
        await Until(() => packets.OfType<S.Chat>().Any(p => p.Message.Contains("已响应穿云箭")) && !Client.World.Loading);
        if (Functions.MaxDistance(State.User.Location, lead.User.Location) != 1 || State.Me?.GuildName != lead.Guild?.GuildName) throw new Exception("真实集结没有传到同会使用者身旁。");
        await Screenshot("guild-rally-arrived-with-guild-name");
        File.WriteAllText(Argument("--window-record"), WindowAssets());
        File.WriteAllText(Argument("--window-record") + ".guild", JsonSerializer.Serialize(new { Guild = State.Guild?.GuildName, Rank = State.Guild?.GuildRankName }));
        await leader.Send(new C.LogOut()); await LeadUntil(() => received.Any(p => p is S.LogOutSuccess));
        GD.Print("PASS native guild features: actual row/permission rectangles, warehouse denial, guild name, original TCP template/join/shop/use/cooldown/refuse/accept/adjacent teleport and animated firework.");
    }
}
