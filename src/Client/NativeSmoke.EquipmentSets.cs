using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyEquipmentSets()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-sets-", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("套装界面检查只允许隔离版本。");
        stage = "equipment set native metadata and tooltip";
        await Until(() => Client.HandshakeReady); Client.Login("NativeGM", "Native123"); await Packet<S.LoginSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && State.Hero != null && !Client.World.Loading && State.EquipmentSets.Sets.Length == 1);
        var ring = State.User!.Equipment[(int)EquipmentSlot.RingL]; var item = State.User.Equipment[(int)EquipmentSlot.Weapon];
        var tooltip = Client.BuildItemTooltip(ring);
        var panel = new PanelContainer { Position = new Vector2(100, 130) };
        panel.AddThemeStyleboxOverride("panel", Client.Theme.GetStylebox("panel", "GameItemTooltip")); panel.AddChild(tooltip); Client.AddChild(panel);
        string Text() => ((RichTextLabel)tooltip.FindChild("EquipmentSetDetails", true, false)).GetParsedText();
        await Until(() => tooltip.FindChild("EquipmentSetDetails", true, false) != null);
        if (!Text().Contains("（6/6）") || Text().Split("已激活").Length != 3 || !Text().Contains("复活") || !Text().Contains("生命吸取"))
            throw new Exception("装备详情漏套装部位、两档奖励或高级效果。");
        await Screenshot("sets-active");
        stage = "equipment set live receipt removes all tiers";
        var to = Array.FindIndex(State.User.Inventory, 6, entry => entry == null);
        Client.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = ring.UniqueID, To = to });
        if (!(await Packet<S.RemoveItem>()).Success) throw new Exception("真实卸戒指失败。");
        await Until(() => Text().Split("未激活").Length == 3);
        if (!EquipmentSets.Active(State.EquipmentSets.Sets.Single(), 6, State.Hero!.Equipment)) throw new Exception("人物卸装污染英雄套装。");
        await Screenshot("sets-inactive");
        Client.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = ring.UniqueID, To = (int)EquipmentSlot.RingL });
        if (!(await Packet<S.EquipItem>()).Success) throw new Exception("真实重穿戒指失败。");
        await Until(() => Text().Split("已激活").Length == 3);
        panel.QueueFree();
        GD.Print("PASS native equipment sets: real catalogue, 6/6 members, all tier/effect text, same open tooltip follows remove/equip receipts; hero independent.");
        await Client.Quit();
    }
}
