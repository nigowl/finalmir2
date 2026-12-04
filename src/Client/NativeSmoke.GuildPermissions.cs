using Godot;
using Mir2;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyGuildPermissionViews()
    {
        stage = "guild permission test leader login";
        var assets = WindowAssets();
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
        await leader.Send(new C.StartGame { CharacterIndex = lead.Characters.Single().Index }); await LeadUntil(() => lead.InGuild);
        Client.OpenGuild(); await Until(() => State.InGuild && !State.GuildMembersDirty);
        var safe = lead.User!.Location;
        if (Functions.MaxDistance(State.User!.Location, safe) == 1)
        {
            var away = Functions.PointMove(safe, MirDirection.Down, 1);
            await leader.Send(new C.Walk { Direction = MirDirection.Down }); await LeadUntil(() => lead.User!.Location == away);
            Client.Send(new C.Walk { Direction = Functions.DirectionFromPoint(State.User.Location, safe) }); await Until(() => State.User.Location == safe);
        }
        async Task Flags(byte rank, GuildRankOptions options)
        {
            for (var bit = 0; bit < 8; bit++) await leader.Send(new C.EditGuildMember { ChangeType = 5, RankIndex = rank, RankName = bit.ToString(), Name = options.HasFlag((GuildRankOptions)(1 << bit)) ? "true" : "false" });
            await Until(() => State.GuildRanks.Any(role => role.Index == rank && role.Options == options) && !State.GuildMembersDirty);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task View(int page) { Client.SelectGuildPage(page); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void NoManagement()
        {
            if (WindowField<HBoxContainer>("guildRankTools").Visible || WindowField<HBoxContainer>("guildRankNames").Visible || WindowField<HBoxContainer>("guildTemplateTools").Visible || WindowField<GridContainer>("guildPermissionEditor").Visible)
                throw new Exception("未获职位管理权限仍显示管理控件。");
            var labels = WindowField<List<Label>>("guildPermissionLabels");
            if (labels.Any(label => label.Size.Y > 24) || labels[2].Position.Y - labels[0].GetRect().End.Y > 3)
                throw new Exception("只读权限列表没有收紧行高和行距。");
            if (!WindowField<GridContainer>("guildPermissionReadOnly").Visible || !WindowField<Label>("guildRankAccess").Text.StartsWith("我的权限")) throw new Exception("普通成员未展示自己的只读权限。");
        }
        stage = "no permission member read-only view and forged operation rejection";
        await Flags(4, 0); await View(2); NoManagement();
        if (WindowField<List<Label>>("guildPermissionLabels").Any(label => !label.Text.EndsWith("未授权")) || WindowField<HBoxContainer>("guildRecruitRow").Visible)
            throw new Exception("无权限会员错误显示已授权或邀请控件。");
        await Screenshot("guild-no-permissions");
        await View(1);
        var memberRows = WindowField<VBoxContainer>("guildMemberRows");
        if (memberRows.GetThemeConstant("separation") != 2 || memberRows.GetChildren().OfType<Control>().Any(row => row.Size.Y > 28))
            throw new Exception("成员列表没有收紧行高和间距。");
        if (WindowField<VBoxContainer>("guildMemberRows").FindChildren("*", "OptionButton", true, false).Count != 0) throw new Exception("无职位权限仍显示可选职位控件。");
        await View(3); await Until(() => State.GuildStorageLoaded); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!WindowField<Label>("guildStorageAccess").Text.Contains("无存取权限") || !WindowField<Label>("guildHint").Text.Contains("只读仓库") || WindowField<OriginalButton>("guildWithdraw").Visible)
            throw new Exception("无仓库权限或非会长仍显示可取出资金。");
        packets.RemoveAll(p => p is S.GuildStorageItemChange);
        Client.Send(new C.EditGuildNotice { notice = ["越权测试"] });
        Client.Send(new C.EditGuildMember { ChangeType = 5, RankIndex = 4, RankName = "4", Name = "true" });
        Client.Send(new C.GuildStorageGoldChange { Type = 1, Amount = 1 });
        Client.Send(new C.GuildStorageItemChange { Type = 0, From = 0, To = 0 });
        await Until(() => packets.OfType<S.GuildStorageItemChange>().Any(packet => packet.Type >= 3));
        if (WindowAssets() != assets || State.GuildNotice.Contains("越权测试") || State.Guild!.MyOptions != 0) throw new Exception("伪造请求改变资产、公告或自身权限。");
        stage = "partial recruit/notice/store rights expose only actual actions";
        var partial = GuildRankOptions.CanRecruit | GuildRankOptions.CanChangeNotice | GuildRankOptions.CanStoreItem;
        await Flags(4, partial); await View(2); NoManagement();
        await View(0);
        if (!WindowField<OriginalButton>("guildEditNotice").Visible) throw new Exception("已获公告权限却没有编辑入口。");
        await View(3);
        if (!WindowField<Label>("guildStorageAccess").Text.Contains("仅可存入") || !WindowField<Label>("guildHint").Text.Contains("不可取出")) throw new Exception("部分仓库权限说明错误。");
        await View(2); await Screenshot("guild-partial-permissions");
        if (!WindowField<HBoxContainer>("guildRecruitRow").Visible) throw new Exception("已获招收权限却隐藏邀请入口。");
        stage = "partial administrator cannot delegate unowned rights";
        await Flags(2, partial | GuildRankOptions.CanChangeRank);
        await leader.Send(new C.EditGuildMember { ChangeType = 2, Name = State.User!.Name, RankIndex = 2 });
        await Until(() => State.Guild!.MyRankId == 2 && !State.GuildMembersDirty);
        await View(2); SetWindowField("guildSelectedRank", 4); WindowCall("RenderGuildRanks"); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var options = WindowField<List<CheckButton>>("guildRankOptions");
        if (!WindowField<GridContainer>("guildPermissionEditor").Visible || !options[4].Disabled || options[6].Disabled || WindowField<HBoxContainer>("guildTemplateTools").Visible)
            throw new Exception("部分管理员的可编辑权限范围或模板权限错误。");
        var editor = WindowField<GridContainer>("guildPermissionEditor");
        for (var i = 0; i < options.Count; i += 2)
            if (options[i].Position.Y != options[i + 1].Position.Y || options[i].Size != options[i + 1].Size || options[i + 1].GetRect().End.X > editor.Size.X + .5f) throw new Exception("权限按钮边缘未对齐。");
        await Screenshot("guild-partial-administrator");
        await ClickSelectionControl(options[1]);
        await Until(() => State.GuildRanks.Single(role => role.Index == 4).Options.HasFlag(GuildRankOptions.CanRecruit) == false && !State.GuildMembersDirty);
        packets.RemoveAll(p => p is S.Chat);
        Client.Send(new C.EditGuildMember { ChangeType = 5, RankIndex = 4, RankName = "4", Name = "true" });
        await Until(() => packets.OfType<S.Chat>().Any(packet => packet.Message.Contains("只能授予自己已有")));
        if (State.GuildRanks.Single(role => role.Index == 4).Options.HasFlag(GuildRankOptions.CanRetrieveItem)) throw new Exception("部分管理员伪造请求授予了未持有权限。");
        stage = "live notice permission revocation preserves draft";
        await View(0); Client.BeginGuildNoticeEdit(); Client.SetGuildNoticeDraft("撤权时保留的未提交草稿");
        await Flags(2, (partial | GuildRankOptions.CanChangeRank) & ~GuildRankOptions.CanChangeNotice);
        if (WindowField<TextEdit>("guildNotice").Editable || WindowField<OriginalButton>("guildSaveNotice").Visible || Client.GuildNoticeDraft != "撤权时保留的未提交草稿")
            throw new Exception("权限撤销未即时锁住编辑或丢失草稿。");
        await Screenshot("guild-permission-revoked-draft"); Client.ReloadGuildNotice();
        received.RemoveAll(p => p is S.Chat);
        await leader.Send(new C.Chat { Message = "@GUILDTEMPLATE gang" }); await LeadUntil(() => received.OfType<S.Chat>().Any(packet => packet.Message.StartsWith("已应用帮会")));
        await leader.Send(new C.EditGuildMember { ChangeType = 2, Name = State.User.Name, RankIndex = 4 });
        await Until(() => State.Guild!.MyRankId == 4 && State.Guild.MyOptions == GuildRankOptions.CanStoreItem && !State.GuildMembersDirty);
        if (WindowAssets() != assets) throw new Exception("权限专项改变了玩家个人资产。");
        await leader.Send(new C.LogOut()); await LeadUntil(() => received.Any(packet => packet is S.LogOutSuccess));
        GD.Print("PASS native guild permission views: actual zero/partial/admin controls, read-only own rights, aligned editable grid, live grant/revoke, preserved draft, real TCP denial of forged storage/gold/notice/permission and no asset change.");
    }
}
