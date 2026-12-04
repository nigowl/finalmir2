using System.Text.Json;
using Godot;
using Point = System.Drawing.Point;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private int[] DisplayedInventory() => WindowField<List<(Button button, int slot)>>("inventorySlots")
        .Where(pair => pair.button.GetParent() == WindowField<Control>("inventoryGrid"))
        .OrderBy(pair => pair.button.Position.Y).ThenBy(pair => pair.button.Position.X).Select(pair => pair.slot).ToArray();

    private async Task VerifyGuildImprovements()
    {
        var record = Argument("--window-record");
        if (OS.GetCmdlineUserArgs().Contains("--verify-window-polish-saved"))
        {
            if (!DisplayedInventory().SequenceEqual(JsonSerializer.Deserialize<int[]>(File.ReadAllText(record + ".order"))) || WindowAssets() != File.ReadAllText(record))
                throw new Exception("完整服务端/客户端重启后，排列、编号、数量或金币未恢复。");
            GD.Print("PASS native inventory full restart: exact display order, item IDs, quantities and gold restored immediately.");
            return;
        }
        stage = "settings button opens and closes with repeated actual clicks";
        var button = Client.FindChildren("*", "Button", true, false).OfType<OriginalButton>().Single(b => b.TooltipText == "游戏设置");
        var settings = WindowField<Control>("settingsDialog");
        await ClickSelectionControl(button); if (!settings.Visible) throw new Exception("首次点击未打开设置。");
        await ClickSelectionControl(button); if (settings.Visible) throw new Exception("再次点击未关闭设置。");
        await ClickSelectionControl(button); if (!settings.Visible) throw new Exception("关闭后未能重新打开设置。");
        WindowCall("MenuAction", 13); if (settings.Visible) throw new Exception("菜单入口未复用设置开关。");

        await VerifyGuildLayouts();
        await Until(() => WindowField<Mir2.GuildDirectory?>("guildDirectory")?.Items.Any(i => i.Recruiter.Length > 0) == true);
        stage = "real companion recruiter responds to explicit player request";
        var apply = WindowField<Control>("guildBrowser").FindChildren("*", "Button", true, false).OfType<Button>().Single(b => b.Text == "申请加入");
        await ClickSelectionControl(apply); await Until(() => State.GuildInvitation.Length > 0);
        if (State.InGuild) throw new Exception("玩家未确认就被自动加入行会。");
        Client.RespondGuildInvitation(true); await Until(() => State.InGuild);
        await Screenshot("companion-guild-accepted");
        Client.LeaveGuild(); await Until(() => !State.InGuild); WindowCall("CloseGuild");

        stage = "sorted inventory persists across original logout and re-login";
        WindowCall("SortInventoryDisplay");
        var order = DisplayedInventory();
        var saved = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!;
        if (!saved.InventoryDisplayOrder.SequenceEqual(order)) throw new Exception("整理后的实际格序没有保存。");
        File.WriteAllText(record + ".order", JsonSerializer.Serialize(order)); File.WriteAllText(record, WindowAssets());
        WindowField<Control>("inventory").Show(); await Screenshot("inventory-order-persisted");
        var character = State.Characters.Single().Index;
        packets.RemoveAll(p => p is S.LogOutSuccess); Client.Send(new C.LogOut()); await Packet<S.LogOutSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = character });
        await Until(() => State.User != null && !Client.World.Loading);
        if (!DisplayedInventory().SequenceEqual(order) || WindowAssets() != File.ReadAllText(record)) throw new Exception("重新登录没有立即恢复排列或改动真实资产。");
        VerifyApproachPaths();
        GD.Print("PASS native guild/settings/inventory: aligned actual controls and injected 9/1279/1280 sample; actual settings clicks; real companion invitation and player consent; logout/re-login display order and assets.");
    }

    private async Task VerifyGuildLayouts()
    {
        stage = "friend and guild footer horizontal alignment";
        WindowCall("ToggleSocial", 0);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CheckHorizontalRow((HBoxContainer)Client.FindChild("SocialFooter", true, false), 4);
        await Screenshot("improved-social-footer"); WindowCall("CloseSocial");
        Client.OpenGuild();
        await Until(() => WindowField<Mir2.GuildDirectory?>("guildDirectory") != null);
        var directory = WindowField<Mir2.GuildDirectory>("guildDirectory");
        var boundary = new Mir2.GuildListing(999, "边界样本长行会名称用于检查省略", 9, 1279, 1280, "边界样本长会长名称", "NativeGuildLead");
        SetWindowField("guildDirectory", directory with { Items = [boundary] }); WindowCall("RenderGuildDirectory");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CheckHorizontalRow((HBoxContainer)Client.FindChild("GuildDirectoryFooter", true, false), 6);
        CheckHorizontalRow(WindowField<VBoxContainer>("guildListings").GetChildren().OfType<HBoxContainer>().Single(), 5);
        await Screenshot("improved-guild-boundary-sample");
        SetWindowField("guildDirectory", directory); WindowCall("RenderGuildDirectory");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("PASS native footer/row layout: actual control rectangles, vertical centers, panel bounds and injected 9/1279/1280 label sample.");
    }

    private static void CheckHorizontalRow(HBoxContainer row, int count)
    {
        var controls = row.GetChildren().OfType<Control>().Where(control => control.Visible).ToArray();
        if (controls.Length != count) throw new Exception("水平行控件数量错误：" + row.Name);
        var center = controls[0].Position.Y + controls[0].Size.Y / 2;
        for (var i = 0; i < controls.Length; i++)
        {
            var control = controls[i];
            if (Math.Abs(control.Position.Y + control.Size.Y / 2 - center) > .5 || control.GetRect().End.X > row.Size.X + .5 ||
                i > 0 && control.Position.X < controls[i - 1].GetRect().End.X)
                throw new Exception("控件未居中、互相覆盖或溢出：" + row.Name + "/" + control.Name);
        }
        if (row.Position.X + row.Size.X > row.GetParent<Control>().Size.X + .5) throw new Exception("水平行溢出弹窗：" + row.Name);
        if (row.Name.ToString().EndsWith("Footer", StringComparison.Ordinal))
        {
            if (controls.Any(control => Math.Abs(control.Position.Y) > .5 || Math.Abs(control.Size.Y - row.Size.Y) > .5))
                throw new Exception("底部控件上下边缘未完全对齐：" + row.Name);
            GD.Print(row.Name + ": " + string.Join("; ", controls.Select(control => $"{control.GetRect()}")));
        }
    }

    private static void VerifyApproachPaths()
    {
        // 仅注入测试地图，使用真正的Godot AStarGrid2D和生产Approach。
        var map = (global::Client.MirObjects.MapReader)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(global::Client.MirObjects.MapReader));
        map.Width = map.Height = 32; map.MapCells = new global::Client.MirObjects.CellInfo[32, 32];
        for (var y = 0; y < 32; y++) for (var x = 0; x < 32; x++) map.MapCells[x, y] = new();
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 1, Location = new(10, 15), Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
        using var world = new WorldView { Map = map, State = state };
        var nav = (AStarGrid2D)typeof(WorldView).GetField("navigation", WindowFlags)!.GetValue(world)!;
        nav.Region = new Rect2I(0, 0, 32, 32); nav.DiagonalMode = AStarGrid2D.DiagonalModeEnum.Always; nav.Update();
        for (var y = 0; y <= 16; y++) { map.MapCells[19, y].FrontImage = 0x8000; nav.SetPointSolid(new(19, y)); }
        var target = state.Actors[2] = new Actor { Id = 2, Kind = ObjectType.Monster, Location = new(20, 15) };
        var point = world.Approach(target) ?? throw new Exception("隔墙目标没有可达接敌格。");
        var lengths = Enumerable.Range(-1, 3).SelectMany(x => Enumerable.Range(-1, 3).Select(y => new Point(20 + x, 15 + y)))
            .Where(p => p != target.Location).Select(p => world.PathTo(p)).Where(p => p.Length > 1).Select(p => p.Length).ToArray();
        if (world.PathTo(point).Length != lengths.Min()) throw new Exception("接敌仍按直线距离选择绕路更长的落点。");
        if (world.Approach(target, 1, point) != point) throw new Exception("同一目标的合法接敌落点反复改变。");
        state.Actors[3] = new Actor { Id = 3, Kind = ObjectType.Monster, Location = point };
        if (world.Approach(target, 1, point) == point) throw new Exception("接敌落点被占后没有重选。");
        GD.Print("PASS native approach: real Godot shortest adjacent route around a wall, stable endpoint and dynamic occupancy reselection (synthetic grid).");
    }
}
