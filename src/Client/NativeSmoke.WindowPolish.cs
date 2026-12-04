using System.Reflection;
using System.Text.Json;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private const BindingFlags WindowFlags = BindingFlags.Instance | BindingFlags.NonPublic;
    private T WindowField<T>(string name) => (T)typeof(Main).GetField(name, WindowFlags)!.GetValue(Client)!;
    private void SetWindowField(string name, object? value) => typeof(Main).GetField(name, WindowFlags)!.SetValue(Client, value);
    private object? WindowCall(string name, params object[] args) => typeof(Main).GetMethod(name, WindowFlags)!.Invoke(Client, args);
    private int WindowCombatActions => packets.Count(p => p switch {
        S.ObjectStruck hit => hit.AttackerID == State.User?.ObjectID,
        S.ObjectAttack attack => attack.ObjectID == State.User?.ObjectID,
        S.ObjectRangeAttack attack => attack.ObjectID == State.User?.ObjectID,
        S.ObjectMagic magic => magic.ObjectID == State.User?.ObjectID && magic.Cast,
        S.Magic { Cast: true } => true, _ => false });
    private string WindowAssets() => JsonSerializer.Serialize(new { State.User!.Gold,
        Items = State.User.Inventory.Where(i => i != null).OrderBy(i => i.UniqueID).Select(i => new { i.UniqueID, i.ItemIndex, i.Count, i.Identified, i.EquipmentQuality, i.CurrentDura, i.MaxDura, Added = i.AddedStats.Values }) });

    private async Task VerifyWindowPolish()
    {
        if (OS.GetCmdlineUserArgs().Contains("--verify-approach-only"))
        { VerifyApproachPaths(); await Client.Quit(); return; }
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-heroes.presentation.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("界面及战斗并行检查只能使用隔离版本。");
        await Until(() => Client.HandshakeReady); Client.Login("TradeRight", "Trade123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single().Index });
        await Until(() => State.User != null && State.Hero != null && !Client.World.Loading);
        if (OS.GetCmdlineUserArgs().Contains("--verify-guild-layout-only")) await VerifyGuildLayouts();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-guild-permissions-only")) await VerifyGuildPermissionViews();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-guild-features") && !OS.GetCmdlineUserArgs().Contains("--verify-window-polish-saved")) await VerifyGuildFeatures();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-guild-improvements")) await VerifyGuildImprovements();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-window-cursors-only")) await VerifyGameCursorArt();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-window-polish-saved"))
        {
            if (WindowAssets() != File.ReadAllText(Argument("--window-record"))) throw new Exception("鉴定及战斗并行后资产未完整重启恢复。");
            if (OS.GetCmdlineUserArgs().Contains("--verify-guild-features"))
            {
                using var saved = JsonDocument.Parse(File.ReadAllText(Argument("--window-record") + ".guild"));
                await Until(() => State.InGuild && !State.GuildMembersDirty);
                if (State.Guild!.GuildName != saved.RootElement.GetProperty("Guild").GetString() || State.Guild.GuildRankName != saved.RootElement.GetProperty("Rank").GetString() || State.Me?.GuildName != State.Guild.GuildName)
                    throw new Exception("完整重启后行会/职位/头顶名称未恢复。");
            }
            GD.Print("PASS native window restart: exact item identities, quantities, quality, durability and gold restored.");
        }
        else
        {
            if (!OS.GetCmdlineUserArgs().Contains("--verify-window-battle-only"))
            { await VerifyWindowPositions(); await VerifyPublicGuildWindows(); await VerifyGameCursorArt(); }
            await VerifyAppraisalDuringBattle();
            File.WriteAllText(Argument("--window-record"), WindowAssets());
        }
        var until = Environment.TickCount64 + 30000;
        do
        {
            packets.RemoveAll(p => p is S.LogOutSuccess or S.LogOutFailed); Client.Send(new C.LogOut());
            await Until(() => packets.Any(p => p is S.LogOutSuccess or S.LogOutFailed));
            if (packets.Any(p => p is S.LogOutSuccess)) break;
            if (Environment.TickCount64 >= until) throw new Exception("原战斗退出保护超时。");
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        } while (true);
        await Client.Quit();
    }

    private async Task VerifyWindowPositions()
    {
        stage = "paired windows, header clearance and original header/body/footer";
        var bag = WindowField<Control>("inventory"); var materials = WindowField<Control>("questBag"); var storage = WindowField<Control>("storage");
        bag.Show(); WindowCall("ToggleMaterialBag");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (bag.GetRect().Intersects(materials.GetRect())) throw new Exception("材料栏仍覆盖背包。");
        await Screenshot("window-materials-and-bag"); materials.Hide();
        WindowCall("OpenInventoryStorage"); await Until(() => storage.Visible);
        if (!State.StorageUnlocked)
        {
            Client.EnterStoragePassword("Window123", confirmation: "Window123");
            await Until(() => State.StorageUnlocked);
        }
        if (bag.GetRect().Intersects(storage.GetRect())) throw new Exception("仓库仍覆盖背包。");
        WindowCall("ToggleMaterialBag");
        if (materials.GetRect().Intersects(storage.GetRect()) || materials.GetRect().Intersects(bag.GetRect())) throw new Exception("仓库、背包及材料栏未错开。");
        await Screenshot("window-storage-materials"); WindowCall("CloseStorage"); materials.Hide();
        Client.OpenGroup(); WindowCall("ToggleSocial", 0);
        var group = WindowField<Control>("group"); var social = WindowField<Control>("social");
        if (group.GetRect().Intersects(social.GetRect()) || bag.GetRect().Intersects(social.GetRect())) throw new Exception("组队、好友或背包默认位置互相遮挡。");
        var style = social.GetThemeStylebox("panel") as StyleBoxTexture;
        if (style == null || style.TextureMarginTop != 33 || style.TextureMarginBottom != 34 || style.Texture.GetHeight() <= 64) throw new Exception("好友没有完整原版标题、内容和底栏。");
        foreach (var title in Client.FindChildren("WindowTitle", "Label", true, false).OfType<Label>())
            if (WindowField<Control>("game").IsAncestorOf(title) && (title.Position.X < ClientUi.TitleInset || title.GetRect().End.X > title.GetParent<Control>().Size.X - 28))
                throw new Exception("弹窗标题仍触及角饰或关闭区域：" + title.GetPath());
        await Screenshot("window-friends-group-bag");
        var previous = social.Position; WindowCall("ToggleSocial", 1);
        if (!social.Visible || social.Position != previous) throw new Exception("消息和好友窗口位置不一致。");
        await Screenshot("window-mail-group-bag"); WindowCall("CloseSocial"); WindowCall("CloseGroup"); bag.Hide();
        var bounded = (Vector2)typeof(Main).GetMethod("WindowPosition", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [social, new Vector2(-500, 2000)])!;
        if (bounded.X != 8 || bounded.Y + social.Size.Y > 648) throw new Exception("拖动弹窗仍能完全遮住底部HUD或移出画布。");
        GD.Print("PASS native window layout: storage/materials/bag and group/social separated, shared 28px title inset, original full header/body/footer and bounded drag area.");
    }

    private async Task VerifyPublicGuildWindows()
    {
        stage = "public guild directory and actual invitation transition";
        Client.OpenGuild(); var browser = WindowField<Control>("guildBrowser"); var member = WindowField<Control>("guild");
        await Until(() => WindowField<Mir2.GuildDirectory?>("guildDirectory") != null);
        if (!browser.Visible || member.Visible) throw new Exception("未入会仍显示本会管理界面。");
        WindowCall("ShowGuildCreationGuide"); var guide = WindowField<AcceptDialog>("guildCreationGuide");
        if (!guide.DialogText.Contains("金币") || !guide.DialogText.Contains("行会管理员")) throw new Exception("建会指引未显示实际条件和NPC入口。");
        await Screenshot("guild-directory-guide"); guide.Hide();
        using var leader = new GameConnection(); var other = new GameState(); var received = new List<Packet>();
        async Task LeadUntil(Func<bool> condition) => await Until(() =>
        {
            while (leader.Received.TryDequeue(out var p)) { other.Apply(p); received.Add(p); }
            if (leader.Errors.TryDequeue(out var e)) throw new IOException(e);
            return condition();
        });
        await leader.Connect(Client.Assets.Host, Client.Assets.GamePort); await LeadUntil(() => received.Any(p => p is S.Connected));
        await leader.Send(new C.ClientVersion { VersionHash = [] }); await LeadUntil(() => received.Any(p => p is S.ClientVersion));
        await leader.Send(new C.Login { AccountID = "NativeGuild", Password = "Native123" }); await LeadUntil(() => other.Characters.Count > 0);
        await leader.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index }); await LeadUntil(() => other.User != null && other.InGuild);
        await (Task)WindowCall("RefreshGuildDirectory", 0)!;
        var listing = WindowField<Mir2.GuildDirectory>("guildDirectory").Items.Single(i => i.Name == other.Guild!.GuildName);
        if (listing.Recruiter != other.User!.Name) throw new Exception("行会列表没有采用真实在线招募者。");
        var contact = browser.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text == "申请加入");
        contact.EmitSignal(BaseButton.SignalName.Pressed);
        await LeadUntil(() => received.OfType<S.Chat>().Any(p => p.Type == ChatType.WhisperIn && p.Message.EndsWith(Mir2.GuildRecruitment.Application(listing.Name), StringComparison.Ordinal)));
        await Until(() => State.AllowGuildInvitations);
        await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
        await leader.Send(new C.EditGuildMember { ChangeType = 0, Name = State.User!.Name }); await Until(() => State.GuildInvitation.Length > 0);
        Client.RespondGuildInvitation(true); await Until(() => State.InGuild && member.Visible && !browser.Visible);
        await Screenshot("guild-member-window");
        Client.LeaveGuild(); await Until(() => !State.InGuild && browser.Visible && !member.Visible);
        WindowCall("CloseGuild"); await leader.Send(new C.LogOut()); await LeadUntil(() => received.Any(p => p is S.LogOutSuccess));
        GD.Print("PASS native guild directory: current-version public list, actual creation costs, original whisper/invite/consent, member screen on join and browser restored on leave.");
    }

    private async Task VerifyGameCursorArt()
    {
        stage = "original cursor artwork and repair selection";
        if (DisplayServer.GetName() == "headless") return;
        var cursors = WindowField<Dictionary<Input.CursorShape, ImageTexture>>("gameCursors");
        if (cursors.Count != 8) throw new Exception("随包原版光标没有完整加载。");
        if (cursors.Values.Any(texture => texture.GetSize() != new Vector2(24, 24)))
            throw new Exception("整套鼠标光标没有统一缩小为24像素。");
        using var lens = cursors[Input.CursorShape.Cross].GetImage();
        if (lens.GetPixel(0, 0).A > .01f || lens.GetPixel(8, 8).A == 0 || lens.GetPixel(21, 21).A == 0)
            throw new Exception("鉴定未使用透明底的独立放大镜。");
        using var hammer = cursors[Input.CursorShape.CanDrop].GetImage();
        var original = Client.Assets.StartupCursor("Cursor_Upgrade.CUR")!;
        using var expectedHammer = Image.CreateFromData(original.Width, original.Height, false, Image.Format.Rgba8, original.Pixels);
        expectedHammer.Resize(24, 24, Image.Interpolation.Lanczos);
        if (!hammer.GetData().SequenceEqual(expectedHammer.GetData()))
            throw new Exception("维修光标未沿用等比缩小的独立原铁锤。");
        var board = new Panel { Position = new Vector2(240, 150), Size = new Vector2(540, 200), MouseFilter = Control.MouseFilterEnum.Ignore };
        Client.AddChild(board);
        var kinds = new[] { Input.CursorShape.Arrow, Input.CursorShape.PointingHand, Input.CursorShape.Cross, Input.CursorShape.CanDrop, Input.CursorShape.Drag, Input.CursorShape.Forbidden, Input.CursorShape.Help, Input.CursorShape.Ibeam };
        var labels = new[] { "默认", "选取", "鉴定", "维修", "攻击", "强制攻击", "对话", "文本" };
        for (var i = 0; i < kinds.Length; i++)
        {
            var size = cursors[kinds[i]].GetSize() * 2;
            board.AddChild(new TextureRect { Texture = cursors[kinds[i]], TextureFilter = CanvasItem.TextureFilterEnum.Nearest, Position = new Vector2(14 + i * 64 + (64 - size.X) / 2, 20), Size = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
            board.AddChild(new Label { Text = labels[i], Position = new Vector2(14 + i * 64, 104), Size = new Vector2(64, 24), HorizontalAlignment = HorizontalAlignment.Center });
        }
        await Screenshot("game-cursors"); board.QueueFree();
        var bag = WindowField<Control>("inventory"); var npc = WindowField<Control>("npc"); bag.Show(); npc.Show();
        SetWindowField("shopMode", (PanelType?)PanelType.Repair); WindowCall("UpdateGameCursor");
        var cells = WindowField<List<(Button button, int slot)>>("inventorySlots");
        if (cells.Any(c => c.button.MouseDefaultCursorShape != Control.CursorShape.CanDrop)) throw new Exception("维修未切换铁锤光标。");
        npc.Hide(); SetWindowField("shopMode", null); WindowCall("UpdateGameCursor");
        if (cells.Any(c => c.button.MouseDefaultCursorShape != Control.CursorShape.Arrow)) throw new Exception("关闭维修后光标未恢复。");
        WindowCall("SetAppraisalCursor", true);
        if (cells.Any(c => c.button.MouseDefaultCursorShape != Control.CursorShape.Cross)) throw new Exception("鉴定未切换独立放大镜。");
        WindowCall("CancelAppraisalSelection");
        if (cells.Any(c => c.button.MouseDefaultCursorShape != Control.CursorShape.Arrow)) throw new Exception("取消鉴定后光标未恢复。");
        bag.Hide(); GD.Print("PASS native cursors: all eight textures are 24px, standalone lens and scaled original hammer, repair/appraisal reset.");
    }

    private async Task VerifyAppraisalDuringBattle()
    {
        stage = "actual TCP combat during appraisal selection, confirmation and delayed reply";
        var scroll = State.User!.Inventory.Single(i => EquipmentAppraisal.IsScroll(i?.Info));
        var scrollCount = scroll.Count;
        var target = State.User.Inventory.First(EquipmentAppraisal.Pending);
        var prefs = WindowField<ClientPreferences>("preferences"); prefs.AutoRoam = false; prefs.NoMonsterRandom = false;
        WindowCall("ToggleAutoBattle"); await Until(() => WindowCombatActions > 0);
        WindowCall("ToggleSocial", 0); var ordinary = WindowCombatActions; await Until(() => WindowCombatActions > ordinary); WindowCall("CloseSocial");
        var settings = WindowField<Control>("settingsDialog"); settings.Show(); ordinary = WindowCombatActions;
        await Until(() => WindowCombatActions > ordinary); settings.Hide();
        await Until(() => !(bool)WindowCall("AppraisalBusy")!); WindowCall("BeginAppraisalSelection", scroll);
        if (WindowField<ulong>("selectingAppraisalScroll") == 0) throw new Exception("没有进入真实鉴定选取状态。");
        var count = WindowCombatActions; await Until(() => WindowCombatActions > count);
        await DragServiceItem(target.UniqueID); WindowCall("ConfirmItemService");
        var confirm = WindowField<ConfirmationDialog>("appraisalScrollDialog"); await Until(() => confirm.Visible);
        count = WindowCombatActions; await Until(() => WindowCombatActions > count);
        await Screenshot("appraisal-while-auto-battle"); await ClickSelectionControl(confirm.GetCancelButton());
        if (scroll.Count != scrollCount || target.Identified) throw new Exception("取消鉴定改变资产。");
        var request = new C.AppraiseEquipment { ScrollID = scroll.UniqueID, ItemID = target.UniqueID };
        SetWindowField("appraisalPending", request); SetWindowField("appraisalItem", target.UniqueID); SetWindowField("appraisalSent", Environment.TickCount64 - 6000);
        count = WindowCombatActions; await Until(() => WindowCombatActions > count);
        if (!WindowField<bool>("appraisalUnknown") || WindowField<Packet>("appraisalPending") != request) throw new Exception("回执未知时资产锁被战斗解除。");
        WindowCall("AppraisalPacket", new S.EquipmentAppraisalResult { UniqueID = target.UniqueID, Success = false, Message = "隔离延迟回执样本" });
        WindowCall("StopAutoBattle");
        if (OS.GetCmdlineUserArgs().Contains("--verify-window-battle-only"))
        { GD.Print("PASS native player-only combat during appraisal selection, confirmation and simulated unknown reply; hero actions excluded, assets unchanged."); return; }
        await Until(() => !(bool)WindowCall("AppraisalBusy")!); WindowCall("BeginAppraisalSelection", scroll); await DragServiceItem(target.UniqueID); WindowCall("ConfirmItemService");
        await ClickSelectionControl(confirm.GetOkButton()); var result = await Packet<S.EquipmentAppraisalResult>();
        if (!result.Success || scroll.Count != scrollCount - 1 || !State.User.Inventory.Single(i => i?.UniqueID == target.UniqueID).Identified) throw new Exception("战斗并行后真实鉴定结果错误。");
        GD.Print("PASS native appraisal concurrency: original TCP attack/cast progresses during selection, open confirmation and simulated delayed/unknown reply; asset lock retained, cancel unchanged, real appraisal consumes exactly one scroll.");
    }
}
