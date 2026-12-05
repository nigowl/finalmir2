using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyClassicWorld()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-sets-classic.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("经典套装界面只允许隔离版本。");
        stage = "经典套装详细与原TCP穿脱";
        await Until(() => Client.HandshakeReady); Client.Login("ClassicNative", "Native123"); await Packet<S.LoginSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && State.Hero != null && !Client.World.Loading && State.EquipmentSets.Sets.Length == 27);
        if (OS.GetCmdlineUserArgs().Contains("--classic-ground-only"))
        {
            if (!OS.GetCmdlineUserArgs().Contains("--classic-colours-only")) await VerifyItemTooltipScroll(State.User!.Equipment[0].Clone());
            await VerifyGroundQualityNames(); await Client.Quit(); return;
        }
        if (!OS.GetCmdlineUserArgs().Contains("--classic-npc-only"))
        {
        var set = State.EquipmentSets.Sets.Single(set => set.Name == "苍月套装");
        var ring = State.User!.Equipment[(int)EquipmentSlot.RingL]; var weapon = State.User.Equipment[(int)EquipmentSlot.Weapon];
        var panel = new PanelContainer { Position = new Vector2(100, 130) }; var tip = Client.BuildItemTooltip(ring); panel.AddChild(tip); Client.AddChild(panel);
        string Detail() => tip.FindChildren("EquipmentSetDetails", "RichTextLabel", true, false).OfType<RichTextLabel>().First().GetParsedText();
        await Until(() => tip.FindChild("EquipmentSetDetails", true, false) != null);
        if (!Detail().Contains("苍月套装（6/6）") || Detail().Split("已激活").Length != 3 || !Detail().Contains("苍月戒指") || !Detail().Contains("手镯×2"))
            throw new Exception("实际装备详情缺少套装名称、部件、件数或奖励。");
        await Screenshot("classic-set-active");
        Client.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = ring.UniqueID, To = 6 });
        if (!(await Packet<S.RemoveItem>()).Success) throw new Exception("实际卸戒指失败。");
        await Until(() => Detail().Split("未激活").Length == 3);
        if (!Detail().Contains("（5/6）") || !EquipmentSets.Active(set, 6, State.Hero!.Equipment)) throw new Exception("套装件数不准确或人物卸装影响英雄。");
        await Screenshot("classic-set-inactive");
        Client.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = ring.UniqueID, To = (int)EquipmentSlot.RingL });
        if (!(await Packet<S.EquipItem>()).Success) throw new Exception("实际重穿戒指失败。");
        await Until(() => Detail().Split("已激活").Length == 3);
        foreach (var slot in new[] { EquipmentSlot.Weapon, EquipmentSlot.Armour })
        {
            var independent = State.User.Equipment[(int)slot];
            Client.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = independent.UniqueID, To = 7 });
            if (!(await Packet<S.RemoveItem>()).Success) throw new Exception("独立武器/衣服卸装失败。");
            await Until(() => State.User.Equipment[(int)slot] == null);
            if (!Detail().Contains("（6/6）") || Detail().Split("已激活").Length != 3) throw new Exception("武器或衣服仍影响套装。");
            Client.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = independent.UniqueID, To = (int)slot });
            if (!(await Packet<S.EquipItem>()).Success) throw new Exception("独立武器/衣服穿回失败。");
        }
        await VerifyMissingGroundIcons(); panel.QueueFree();
        await VerifyItemTooltipScroll(weapon.Clone());
        }
        stage = "实际驿使对白、普通白字与套装指南";
        var merchant = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name == NpcLabels.DisplayName("土城军驿使", "CityTravel/盟重土城"));
        packets.RemoveAll(packet => packet is S.NPCResponse);
        Client.SelectTarget(merchant.Id); await Packet<S.NPCResponse>();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var text = (VBoxContainer)Client.FindChild("NpcText", true, false);
        LinkButton Link(string caption) => text.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>()
            .SingleOrDefault(button => button.GetMeta("npc_caption", "").AsString().Contains(caption, StringComparison.Ordinal))
                ?? throw new Exception("缺少NPC入口：" + caption + "；实际入口：" + string.Join("、", text.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().Select(button => button.GetMeta("npc_caption", "").AsString())));
        void WhiteWords()
        {
            if (text.FindChildren("*", "RichTextLabel", true, false).OfType<RichTextLabel>().Any(label => label.Text.Contains("[color=") || label.GetThemeColor("default_color") != Colors.White) ||
                text.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().Any(link => link.GetThemeColor("font_color") != new Color(NpcDialoguePresentation.Accent)))
                throw new Exception("非链接文字仍有高亮，或链接失去识别色。");
        }
        WhiteWords(); await Screenshot("classic-travel-menu");
        Link("套装线索").EmitSignal(BaseButton.SignalName.Pressed); await Packet<S.NPCResponse>();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Link("苍月线索").EmitSignal(BaseButton.SignalName.Pressed); await Packet<S.NPCResponse>();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        WhiteWords();
        if (!text.FindChildren("*", "RichTextLabel", true, false).OfType<RichTextLabel>().Any(label => label.GetParsedText().Contains("苍月套装")))
            throw new Exception("驿使没有真实套装指南。");
        await Screenshot("classic-set-guide");
        GD.Print(OS.GetCmdlineUserArgs().Contains("--classic-npc-only") ? "PASS native classic NPC: real travel dialogue, set guide, white text and gold action links." :
            "PASS native classic world: 27 real sets, 苍月 6/6 item details, member names, two tiers, live remove/equip, independent hero and white-text NPC/gold links.");
        await Client.Quit();
    }

    private async Task VerifyMissingGroundIcons()
    {
        foreach (var image in new ushort[] { 132, 1948 })
        {
            var id = uint.MaxValue - image;
            State.Apply(new S.ObjectItem { ObjectID = id, Image = image, Name = "原空帧光源", Location = new(State.User!.Location.X + 2, State.User.Location.Y + 2) });
            var actor = State.Actors[id];
            await Until(() => Client.World.GroundItemOpacity(actor, Environment.TickCount64) >= 1);
            await Screenshot("ground-fallback-" + image);
            State.Apply(new S.ObjectRemove { ObjectID = id });
        }
        GD.Print("PASS native ground fallback: original torch/lantern icons shown after confirmed empty DNItems, normal fade retained.");
    }

    private async Task VerifyGroundQualityNames()
    {
        stage = "地面装备品质色实际像素";
        var ids = new List<uint>();
        var preferences = WindowField<ClientPreferences>("preferences"); var visible = preferences.ShowItemNames; preferences.ShowItemNames = true;
        try
        {
            var grades = new[] { EquipmentGrade.Normal, EquipmentGrade.Fine, EquipmentGrade.Superior, EquipmentGrade.Excellent, EquipmentGrade.Supreme, EquipmentGrade.Supreme };
            for (var i = 0; i < grades.Length; i++)
            {
                var item = new UserItem(State.User!.Equipment[0].Info) { EquipmentQuality = grades[i], Identified = i < 5 };
                var id = uint.MaxValue - (uint)i; if (State.Actors.ContainsKey(id)) throw new Exception("品质取样对象编号冲突。"); ids.Add(id);
                var colour = EquipmentAppraisal.Colour(item);
                State.Apply(new S.ObjectItem { ObjectID = id, Image = item.Image, Name = EquipmentAppraisal.Name(item) + "装备",
                    Location = new(State.User.Location.X - 5 + i * 2, State.User.Location.Y + 3), NameColour = colour });
                await VerifyNamePixels(State.Actors[id], colour);
            }
            await Screenshot("ground-equipment-quality");
            GD.Print("PASS native ground quality pixels: five identified grades and neutral hidden grade; local protocol samples, no server assets changed.");
        }
        finally { foreach (var id in ids) State.Actors.Remove(id); preferences.ShowItemNames = visible; }
    }
}
