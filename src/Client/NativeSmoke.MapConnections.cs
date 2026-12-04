using Godot;
using C = ClientPackets;
using S = ServerPackets;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyMapConnections()
    {
        if (AssetsPortIsDefault()) throw new InvalidOperationException("地图连接检查仅允许隔离版本。");
        stage = "original map metadata and entrance markers";
        await Until(() => Client.HandshakeReady);
        Client.Login("NativeGM", "Native123"); await Packet<S.LoginSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single(character => character.Name == "NativeGM").Index });
        var map = Client.MiniMap;
        await Until(() => State.User != null && !Client.World.Loading && map.Revision.Length == 64 && State.MapDetails.ContainsKey(State.Map!.MapIndex));
        var origin = State.Map!.MapIndex; var exits = map.Connections.ToArray();
        if (exits.Length != 1) throw new Exception("服务端可见出口未显示或泄露了隐藏出口。");
        var exit = exits.Single();
        map.SetExpanded(false);
        if (map.ConnectionAt(map.Project(exit.Location))?.Destination != exit.Destination) throw new Exception("小地图出口未正确投影。");
        await MoveMouse(map.GlobalPosition + map.Project(exit.Location));
        await Screenshot("connections-small");
        map.SetExpanded(true);
        var click = map.Project(exit.Location);
        if (map.CellAt(click) != exit.Location || map.ConnectionAt(click)?.Destination != exit.Destination) throw new Exception("大地图出口投影或点击坐标不一致。");
        await MoveMouse(map.GlobalPosition + click);
        await Until(() => map.TooltipText.Contains(exit.Title));
        await Screenshot("connections-large");
        if (packets.OfType<S.NewMapInfo>().Count(packet => packet.MapIndex == origin) != 1) throw new Exception("切换大小地图重复读取连接点。");
        using (var input = new InputEventMouseButton { Position = click + Vector2.One, ButtonIndex = MouseButton.Left, Pressed = true }) map._GuiInput(input);
        if (map.Expanded || map.Route.Count < 2 || map.Route[^1] != exit.Location) throw new Exception("点击出口未吸附到原出口格或没有生成步行路线。");
        await Until(() => State.Map!.MapIndex == exit.Destination && !Client.World.Loading && State.MapDetails.ContainsKey(exit.Destination));
        if (map.Connections.Any()) throw new Exception("第二张地图泄露了不允许显示的返回出口。");
        var item = new ItemInfo { Name = "力量石", Type = ItemType.Stone }; item.Stats[Stat.HP] = 10; item.Stats[Stat.MP] = 10;
        item.ToolTip = "石纹深处，似有微光流转。";
        var tip = Client.BuildItemTooltip(new UserItem(item)); Client.AddChild(tip);
        if (tip.FindChild("ItemTooltipBrief", true, false) is not Label label || !label.Text.Contains("赤蓝双色")) throw new Exception("旧通用简介未按物品独立意象显示。");
        tip.QueueFree();
        GD.Print("PASS native map connections: original NewMapInfo, visible/hidden exits, both map sizes, destination hover, 48x32 projection, marker snapping and original TCP walking across exit; item description resolved.");
        await Client.Quit();
    }
}
