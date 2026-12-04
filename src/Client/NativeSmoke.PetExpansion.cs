using Godot;
using Client.MirObjects;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyPetExpansion()
    {
        var user = State.User!; var record = Argument("--pet-record");
        string Snapshot() => JsonSerializer.Serialize(new {
            Assets = WindowAssets(),
            Materials = user.QuestInventory.Where(item => item != null).OrderBy(item => item.UniqueID).Select(item => new { item.UniqueID, item.ItemIndex, item.Count }),
            Pets = user.IntelligentCreatures.OrderBy(pet => (byte)pet.PetType).Select(pet => new { pet.PetType, pet.CustomName, pet.petMode }),
            Equipment = user.Equipment.Select((item, slot) => (item, slot)).Where(pair => pair.item != null).Select(pair => new { pair.slot, pair.item.UniqueID, pair.item.ItemIndex, pair.item.MaxDura,
                Dura = pair.slot == (int)EquipmentSlot.Mount ? 0 : pair.item.CurrentDura, Added = pair.item.AddedStats.Values, Slots = pair.item.Slots.Select(item => item?.UniqueID ?? 0) }) });
        if (OS.GetCmdlineUserArgs().Contains("--verify-pets-saved"))
        {
            stage = "expanded pets/mount/fragments full restart";
            await Until(() => user.CreatureSummoned && user.SummonedCreatureType == PetCompanions.Type(19, 2));
            File.WriteAllText(record + ".restored", Snapshot());
            if (File.ReadAllText(record) != Snapshot()) throw new Exception("完整重启后宠物品种/等级/装备意图、坐骑/配件/背包/材料或金币改变。");
            var mount = user.Equipment[(int)EquipmentSlot.Mount];
            if (mount.CurrentDura < ushort.Parse(File.ReadAllText(record + ".loyalty")) || mount.CurrentDura > mount.MaxDura) throw new Exception("坐骑忠诚恢复超出原规则。");
            WindowCall("ShowEquipmentPage", 0); await Screenshot("expanded-pets-restored");
            GD.Print("PASS expanded pet/mount full restart: 20 owned varieties, exact grades/intent/identities/fragments/assets and original mount-loyalty recovery."); await Client.Quit(); return;
        }
        Actor Vendor(string name) => State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name.Split('\n')[0] == name);
        var petVendor = Vendor("灵兽商人"); var stable = Vendor("盟重马倌");
        async Task<S.NPCResponse> Call(Actor npc, string key)
        {
            await ToSignal(GetTree().CreateTimer(.35), SceneTreeTimer.SignalName.Timeout); packets.RemoveAll(packet => packet is S.NPCResponse);
            Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = key }); return await Packet<S.NPCResponse>();
        }
        async Task<S.NPCGoods> Goods(Actor npc)
        {
            var page = await Call(npc, "[@MAIN]"); if (!page.Page.Any(line => line.Contains("/@BUY", StringComparison.OrdinalIgnoreCase))) throw new Exception("商人没有真实买入许可。");
            packets.RemoveAll(packet => packet is S.NPCGoods); Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@BUY]" }); return await Packet<S.NPCGoods>();
        }
        async Task<UserItem> Buy(Actor npc, string name)
        {
            var goods = await Goods(npc); var item = goods.List.First(item => item.Info.Name == name);
            var ids = user.Inventory.Where(item => item != null).Select(item => item.UniqueID).ToHashSet(); var gold = user.Gold;
            Client.Send(new C.BuyItem { ItemIndex = item.UniqueID, Count = 1, Type = PanelType.Buy });
            await Until(() => user.Gold < gold && user.Inventory.Any(item => item?.Info.Name == name && !ids.Contains(item.UniqueID)));
            return user.Inventory.Single(item => item?.Info.Name == name && !ids.Contains(item.UniqueID));
        }
        async Task Upgrade(Actor npc, string page, bool insufficient)
        {
            await Call(npc, "[@MAIN]"); var response = await Call(npc, "[@" + page + "]");
            if (!response.Page.Any(line => line.Contains("/@" + page + "-confirm", StringComparison.OrdinalIgnoreCase)) || !response.Page.Any(line => line.Contains("碎片"))) throw new Exception("升级确认缺少材料说明或真实许可。");
            packets.RemoveAll(packet => packet is S.Chat); var gold = user.Gold;
            Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@" + page + "-confirm]" });
            if (insufficient)
            {
                await Until(() => packets.OfType<S.Chat>().Any(packet => packet.Message.Contains("升级需要", StringComparison.Ordinal)));
                if (gold != user.Gold) throw new Exception("材料不足仍扣金币。");
            }
        }
        int Count(string name) => user.Inventory.Concat(user.QuestInventory).Where(item => item?.Info.Name == name).Sum(item => item!.Count);
        stage = "real NPC 20 pet and 47 mount shelves";
        var petGoods = await Goods(petVendor); var mountGoods = await Goods(stable);
        await Until(() => petGoods.List.Concat(mountGoods.List).All(item => State.Items.ContainsKey(item.ItemIndex)));
        // 原商店同时展示玩家卖回的旧货，同一品种不能按实物件数重复计算。
        var petNames = petGoods.List.Select(item => State.Items[item.ItemIndex].Name).Distinct().Order().ToArray();
        var mountNames = mountGoods.List.Select(item => State.Items[item.ItemIndex].Name).Distinct().Order().ToArray();
        var verbose = petGoods.List.Concat(mountGoods.List).Select(item => State.Items[item.ItemIndex]).DistinctBy(info => info.Index).Where(info => info.ToolTip.Length > 20).Select(info => info.Name + ":" + info.ToolTip).ToArray();
        if (!petNames.SequenceEqual(PetCompanions.PetNames.Select(name => name + "灵契").Order()) || !mountNames.SequenceEqual(Enumerable.Range(0, 47).Select(family => PetCompanions.MountItemName(1, family)).Order()) || verbose.Length != 0)
            throw new Exception($"货架：宠物{petNames.Length}、坐骑{mountNames.Length}；冗长说明：{string.Join("；", verbose)}。");
        await VerifyCompanionIcons(petGoods.List.Concat(mountGoods.List).Select(item => State.Items[item.ItemIndex]).DistinctBy(info => info.Index).ToArray());
        if (OS.GetCmdlineUserArgs().Contains("--verify-shop-disclosure")) { await VerifyShopDisclosure(); await Client.Quit(); return; }
        await Screenshot("forty-seven-mount-shop");
        var mountButton = WindowField<HudShortcutButton>("mountShortcut");
        if (!OS.GetCmdlineUserArgs().Contains("--resume-pet-combat"))
        {
            for (var family = 0; family < PetCompanions.PetNames.Length; family++)
            {
                if (user.IntelligentCreatures.Any(pet => PetCompanions.Family(pet.PetType) == family)) continue;
                stage = "real pet adoption " + PetCompanions.PetNames[family];
                var name = PetCompanions.PetNames[family] + "灵契";
                var item = user.Inventory.FirstOrDefault(item => item?.Info.Name == name) ?? await Buy(petVendor, name); Client.UseItem(item.UniqueID);
                await Until(() => user.IntelligentCreatures.Any(pet => PetCompanions.Family(pet.PetType) == family) && user.Inventory.All(owned => owned?.UniqueID != item.UniqueID));
                // 连续测试领养需要让原五秒网络限流窗口有余量，不改变正式限制。
                await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        }
        if (user.IntelligentCreatures.Count != 20) throw new Exception("原拥有列表未能收集20种宠物。");
        var pet = user.IntelligentCreatures.Single(pet => PetCompanions.Family(pet.PetType) == 19);
        Client.Send(new C.UpdateIntelligentCreature { Creature = pet, SummonMe = true }); await Until(() => user.CreatureSummoned && user.SummonedCreatureType == pet.PetType);
        stage = "insufficient fragments and real harvest-animal death drops";
        if (Count(PetCompanions.PetFragment) != 9 || Count(PetCompanions.MountFragment) != 9) throw new Exception("隔离碎片起始数量错误。");
        await Upgrade(petVendor, "pet-upgrade", true);
        var trial = State.Actors.Values.Single(actor => actor.Name == "碎片试炼鸡");
        if (Functions.MaxDistance(user.Location, trial.Location) != 1) throw new Exception("真实掉落试炼兽不在相邻格。");
        WindowField<Control>("npc").Hide();
        await ClickSelectionControl(mountButton); await Until(() => State.Me?.RidingMount == true);
        for (var attempt = 0; attempt < 8 && !trial.Dead; attempt++)
        {
            Client.Attack(Main.Direction(user.Location, trial.Location), Spell.None);
            await ToSignal(GetTree().CreateTimer(.9), SceneTreeTimer.SignalName.Timeout);
        }
        await Until(() => Count(PetCompanions.PetFragment) == 10 && Count(PetCompanions.MountFragment) == 10);
        await ClickSelectionControl(mountButton); await Until(() => State.Me?.RidingMount == false);
        stage = "actual fragment and gold consumption for both upgrades";
        var goldBefore = user.Gold; await Upgrade(petVendor, "pet-upgrade", false);
        await Until(() => user.SummonedCreatureType == PetCompanions.Type(19, 2) && user.Gold == goldBefore - 10000 && Count(PetCompanions.PetFragment) == 0);
        var mountItem = await Buy(stable, PetCompanions.MountItemName(1, 46)); Client.UseItem(mountItem.UniqueID);
        await Until(() => user.Equipment[(int)EquipmentSlot.Mount]?.UniqueID == mountItem.UniqueID);
        goldBefore = user.Gold; await Upgrade(stable, "mount-upgrade", false);
        await Until(() => PetCompanions.MountLevel(user.Equipment[(int)EquipmentSlot.Mount].Info) == 2 && user.Gold == goldBefore - 10000 && Count(PetCompanions.MountFragment) == 0);
        if (user.Equipment[(int)EquipmentSlot.Mount].UniqueID != mountItem.UniqueID || user.Equipment[(int)EquipmentSlot.Mount].Info.Shape != 46) throw new Exception("进阶改变坐骑编号或品种。");
        await Upgrade(petVendor, "pet-upgrade", true); await Upgrade(stable, "mount-upgrade", true);
        }
        if (user.IntelligentCreatures.Count != 20 || Count(PetCompanions.PetFragment) != 0 || Count(PetCompanions.MountFragment) != 0 || user.Equipment[(int)EquipmentSlot.Mount]?.Info.Shape != 46)
            throw new Exception("骑战阶段的原升级资产状态不符，未重复购买或升级。");
        if (user.SummonedCreatureType != PetCompanions.Type(19, 2) || PetCompanions.MountLevel(user.Equipment[(int)EquipmentSlot.Mount].Info) != 2) throw new Exception("材料不足仍升级。");
        WindowField<Control>("npc").Hide(); stage = "new mount original riding and pet equipment tooltip";
        var start = new System.Drawing.Point(stable.Location.X, stable.Location.Y + 1);
        Client.SetDestination(start, false); await Until(() => user.Location == start);
        await ClickSelectionControl(mountButton); await Until(() => State.Me?.RidingMount == true && State.Me.MountType == 46);
        await Until(() => Client.Assets.Sprite("Mount/46", 16) != null && Client.World.ActorBody(State.Me!, Environment.TickCount64) != null);
        await Screenshot("new-mount-and-pet");
        Client.Send(new C.HealthDisplayRequest()); var enemy = State.Actors.Values.Single(actor => actor.Name == "骑乘试炼兽");
        await Until(() => enemy.CurrentHealth > 0); var health = enemy.CurrentHealth;
        var preferences = WindowField<ClientPreferences>("preferences"); var oldRun = preferences.DefaultRun; preferences.DefaultRun = true;
        Client.SelectTarget(enemy.Id);
        await Until(() => enemy.CurrentHealth < health && packets.OfType<S.DamageIndicator>().Any(packet => packet.ObjectID == enemy.Id && packet.Damage < 0));
        Client.SelectTarget(0); preferences.DefaultRun = oldRun;
        if (Functions.MaxDistance(user.Location, enemy.Location) != 1 || State.Me?.RidingMount != true) throw new Exception("骑乘追击没有贴近目标或攻击时意外下马。");
        var mountedAttack = FrameSet.Player[MirAction.MountAttack];
        if (Client.World.MountedBody(State.Me!, mountedAttack, mountedAttack.Start + (int)State.Me!.Direction * mountedAttack.OffSet, Environment.TickCount64) == null) throw new Exception("空攻击帧没有保留坐骑待机造型。");
        await Screenshot("mounted-real-pursuit-and-hit");
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout); await ClickSelectionControl(mountButton); await Until(() => State.Me?.RidingMount == false);
        WindowCall("ShowEquipmentPage", 0); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var slot = WindowField<Button>("companionPetSlot"); await MoveMouse(slot.GetGlobalRect().GetCenter());
        await Until(() => GetViewport().GetNodeOrNull<ItemTooltip>("ItemTooltipScroll")?.FindChild("CompanionProperties", true, false) is RichTextLabel label && label.GetParsedText().Contains("每秒恢复生命 10", StringComparison.Ordinal));
        await Screenshot("pet-equipment-style-detail");
        var mountSlot = WindowField<List<Button>>("equipmentButtons")[(int)EquipmentSlot.Mount]; await MoveMouse(mountSlot.GetGlobalRect().GetCenter());
        await Until(() => GetViewport().GetNodeOrNull<ItemTooltip>("ItemTooltipScroll") is { } tip && tip.SourceControl == mountSlot && tip.FindChild("CompanionProperties", true, false) is RichTextLabel label && label.GetParsedText().Contains("每秒恢复生命 10", StringComparison.Ordinal));
        await Screenshot("mount-short-description-detail");
        File.WriteAllText(record, Snapshot()); File.WriteAllText(record + ".loyalty", user.Equipment[(int)EquipmentSlot.Mount].CurrentDura.ToString());
        GD.Print("PASS native real 20/47 shelves, all 20 pet purchases/adoptions, missing-fragment rejection, actual harvest kill and automatic fragment pickup, both original NPC upgrades and matching deductions, new mount riding and equipment-style pet/mount tooltips.");
        await Client.Quit();
    }
}
