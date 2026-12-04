using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyCompanionPets()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-pet-system.", StringComparison.Ordinal) || AssetsPortIsDefault()) throw new Exception("宠物检查只能使用隔离版本。");
        stage = "companion pet login";
        await Until(() => Client.HandshakeReady); Client.Login("PetKeeper", "Native123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading);
        var record = Argument("--pet-record");
        string Snapshot() => WindowAssets() + "\n" + JsonSerializer.Serialize(new { Pets = State.User!.IntelligentCreatures.Select(pet => new { pet.PetType, pet.CustomName, pet.petMode }).ToArray(), Mount = State.User.Equipment[(int)EquipmentSlot.Mount] is { } mount ? $"{mount.UniqueID}:{mount.ItemIndex}:{mount.CurrentDura}:{mount.MaxDura}:" + string.Join(",", mount.Slots.Select(item => item?.UniqueID ?? 0)) : "" });
        if (OS.GetCmdlineUserArgs().Contains("--verify-pet-expansion")) { await VerifyPetExpansion(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-pet-polish")) { await VerifyPetPolish(Snapshot); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-pets-saved"))
        {
            await Until(() => State.User!.CreatureSummoned && PetCompanions.Level(State.User.SummonedCreatureType) == 2);
            var before = File.ReadAllLines(record); var current = Snapshot().Split('\n');
            File.WriteAllText(record + ".restored", Snapshot());
            using var saved = JsonDocument.Parse(before[1]); using var restored = JsonDocument.Parse(current[1]);
            var a = saved.RootElement.GetProperty("Mount").GetString()!.Split(':'); var b = restored.RootElement.GetProperty("Mount").GetString()!.Split(':');
            var loyalty = a.Length == 5 && b.Length == 5 && ushort.Parse(b[2]) >= ushort.Parse(a[2]) && ushort.Parse(b[2]) <= ushort.Parse(b[3]);
            if (loyalty) { a[2] = b[2] = ""; }
            if (before[0] != current[0] || saved.RootElement.GetProperty("Pets").GetRawText() != restored.RootElement.GetProperty("Pets").GetRawText() || !loyalty || !a.SequenceEqual(b))
                throw new Exception("完整重启后宠物/坐骑编号/阶数/配件、背包或金币改变，或坐骑忠诚异常；只允许原休息恢复忠诚。");
            WindowCall("ShowEquipmentPage", 0); await Screenshot("pets-restored-after-restart");
            WindowCall("ToggleSocial", 2); SetWindowField("selectedPet", State.User.SummonedCreatureType); WindowCall("RenderSocial");
            if (Client.FindChild("PetCombatMode", true, false) != null || !WindowField<TextEdit>("socialDetail").Text.Contains("2级") || WindowField<TextEdit>("socialDetail").Size.Y != 90)
                throw new Exception("装饰宠物仍显示攻击模式或等级说明被遮挡。");
            await Screenshot("decorative-pet-details");
            await VerifySceneGuildNames();
            GD.Print("PASS native pet/mount full restart: exact assets and original resting mount-loyalty recovery, original pet template levels and automatically restored equipment intent."); await Client.Quit(); return;
        }
        async Task Barrier()
        {
            var token = Environment.TickCount64; Client.Send(new C.KeepAlive { Time = token });
            await Until(() => packets.OfType<S.KeepAlive>().Any(packet => packet.Time == token));
        }
        Actor Vendor(string name) => State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name.StartsWith(name + "\n", StringComparison.Ordinal) || actor.Kind == ObjectType.Merchant && actor.Name == name);
        async Task<S.NPCResponse> Call(Actor npc, string key)
        {
            await ToSignal(GetTree().CreateTimer(.35), SceneTreeTimer.SignalName.Timeout); packets.RemoveAll(packet => packet is S.NPCResponse);
            Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = key }); return await Packet<S.NPCResponse>();
        }
        var petVendor = Vendor("灵兽商人"); var stable = Vendor("盟重马倌");
        async Task Buy(Actor vendor, string name)
        {
            var page = await Call(vendor, "[@MAIN]"); if (!page.Page.Any(line => line.Contains("/@BUY", StringComparison.OrdinalIgnoreCase))) throw new Exception("NPC没有真实买入链接。");
            packets.RemoveAll(packet => packet is S.NPCGoods); Client.Send(new C.CallNPC { ObjectID = vendor.Id, Key = "[@BUY]" });
            var goods = await Packet<S.NPCGoods>(); var item = goods.List.Single(item => item.Info.Name == name);
            var previous = State.User!.Inventory.Where(item => item != null).Select(item => item.UniqueID).ToHashSet(); var gold = State.User.Gold;
            Client.Send(new C.BuyItem { ItemIndex = item.UniqueID, Count = 1, Type = PanelType.Buy });
            await Until(() => State.User.Inventory.Any(item => item?.Info.Name == name && !previous.Contains(item.UniqueID)));
            if (State.User.Gold >= gold) throw new Exception("原NPC购买未扣费。");
        }
        async Task Confirm(Actor vendor, string page, string confirm)
        {
            await Call(vendor, "[@MAIN]"); var response = await Call(vendor, "[@" + page + "]");
            if (!response.Page.Any(line => line.Contains("/@" + confirm, StringComparison.OrdinalIgnoreCase))) throw new Exception("缺少真实确认链接。");
            await Call(vendor, "[@" + confirm + "]");
        }
        if (!State.User!.IntelligentCreatures.Any(pet => PetCompanions.Family(pet.PetType) == 1))
        {
        stage = "buy/adopt chicken and duplicate protection";
        if (!State.User!.IntelligentCreatures.Any(pet => PetCompanions.Family(pet.PetType) == 0))
        {
        await Buy(petVendor, "灵鸡灵契"); var egg = State.User.Inventory.Single(item => item?.Info.Name == "灵鸡灵契"); Client.UseItem(egg.UniqueID);
        await Until(() => State.User.CreatureSummoned && State.User.SummonedCreatureType == PetCompanions.Type(0, 1));
        await Buy(petVendor, "灵鸡灵契"); var duplicateEgg = State.User.Inventory.Single(item => item?.Info.Name == "灵鸡灵契");
        packets.RemoveAll(packet => packet is S.UseItem); Client.UseItem(duplicateEgg.UniqueID); var refusal = await Packet<S.UseItem>();
        if (refusal.Success || !State.User.Inventory.Any(item => item?.UniqueID == duplicateEgg.UniqueID)) throw new Exception("重复领养消耗了灵契。");
        }
        var startingLevel = PetCompanions.Level(State.User.SummonedCreatureType);
        if (startingLevel == 0) await Until(() => State.User.CreatureSummoned);
        startingLevel = PetCompanions.Level(State.User.SummonedCreatureType);
        stage = "pet upgrade all nine levels and confirmation replay";
        for (var level = startingLevel; level < 9; level++)
        {
            var gold = State.User.Gold; await Confirm(petVendor, "pet-upgrade", "pet-upgrade-confirm");
            await Until(() => State.User.CreatureSummoned && PetCompanions.Level(State.User.SummonedCreatureType) == level + 1);
            if (gold - State.User.Gold != PetCompanions.UpgradeCost(level)) throw new Exception("宠物升级扣款不匹配等级。");
            if (level == startingLevel)
            {
                var paid = State.User.Gold; Client.Send(new C.CallNPC { ObjectID = petVendor.Id, Key = "[@pet-upgrade-confirm]" }); await Barrier();
                if (State.User.Gold != paid || PetCompanions.Level(State.User.SummonedCreatureType) != level + 1) throw new Exception("升级确认重放连续扣款。");
            }
        }
        var capped = State.User.Gold; await Confirm(petVendor, "pet-upgrade", "pet-upgrade-confirm"); await Barrier();
        if (State.User.Gold != capped) throw new Exception("满级宠物仍被扣费。");
        Client.Send(new C.CallNPC { ObjectID = petVendor.Id, Key = "[@pet-upgrade-confirm]" }); await Barrier(); if (State.User.Gold != capped) throw new Exception("重复确认越过原NPC会话。");
        WindowCall("ToggleSocial", 2); SetWindowField("selectedPet", State.User.SummonedCreatureType); WindowCall("RenderSocial"); await Screenshot("pet-level-nine");
        stage = "sell active pet and equip persistent deer";
        var refund = PetCompanions.PetSellPrice(PetCompanions.Type(0, 9)); await Confirm(petVendor, "pet-sell", "pet-sell-confirm");
        await Until(() => State.User.IntelligentCreatures.Count == 0); if (State.User.Gold != capped + refund) throw new Exception("宠物出售退款错误。");
        await Buy(petVendor, "梅花鹿灵契"); var deer = State.User.Inventory.Single(item => item?.Info.Name == "梅花鹿灵契"); Client.UseItem(deer.UniqueID);
        await Until(() => State.User.CreatureSummoned && State.User.SummonedCreatureType == PetCompanions.Type(1, 1));
        await Confirm(petVendor, "pet-upgrade", "pet-upgrade-confirm"); await Until(() => State.User.SummonedCreatureType == PetCompanions.Type(1, 2));
        }
        var duplicate = State.User.Inventory.Single(item => item?.Info?.Name == "灵鸡灵契");
        await Until(() => State.User.CreatureSummoned && State.User.SummonedCreatureType == PetCompanions.Type(1, 2));
        stage = "buy/equip/ride mount and preserve its unique identity through nine tiers";
        var horse = State.User.Equipment[(int)EquipmentSlot.Mount];
        if (horse == null)
        {
            await Buy(stable, PetCompanions.MountItemName(1, 0)); horse = State.User.Inventory.Single(item => item?.Info?.Name == PetCompanions.MountItemName(1, 0));
            Client.UseItem(horse.UniqueID);
        }
        var identity = horse.UniqueID; var durability = horse.CurrentDura;
        await Until(() => State.User.Equipment[(int)EquipmentSlot.Mount]?.UniqueID == identity);
        Client.Send(new C.Chat { Message = "@骑乘" }); await Until(() => State.Me?.RidingMount == true);
        Client.Send(new C.Chat { Message = "@骑乘" }); await Until(() => State.Me?.RidingMount == false);
        for (var level = PetCompanions.MountLevel(horse.Info); level < 9; level++)
        {
            var gold = State.User.Gold; await Confirm(stable, "mount-upgrade", "mount-upgrade-confirm");
            await Until(() => PetCompanions.MountLevel(State.User.Equipment[(int)EquipmentSlot.Mount]?.Info) == level + 1);
            var current = State.User.Equipment[(int)EquipmentSlot.Mount];
            if (current.UniqueID != identity || current.CurrentDura != durability || gold - State.User.Gold != PetCompanions.UpgradeCost(level)) throw new Exception("坐骑进阶丢失原编号/耐久或扣费错误。");
        }
        await Call(petVendor, "[@MAIN]"); Client.Send(new C.CallNPC { ObjectID = petVendor.Id, Key = "[@SELL]" }); await Packet<S.NPCSell>();
        Client.Send(new C.SellItem { UniqueID = duplicate.UniqueID, Count = 1 }); await Until(() => State.User.Inventory.All(item => item?.UniqueID != duplicate.UniqueID));
        stage = "manual owner drop stays excluded";
        var potion = State.User.Inventory.First(item => item?.Info.Type == ItemType.Potion); var potionId = potion.ItemIndex; var count = potion.Count;
        Client.Send(new C.DropItem { UniqueID = potion.UniqueID, Count = 1 }); await Until(() => State.User.Inventory.Where(item => item?.ItemIndex == potionId).Sum(item => item!.Count) == count - 1);
        await ToSignal(GetTree().CreateTimer(2), SceneTreeTimer.SignalName.Timeout);
        if (State.User.Inventory.Where(item => item?.ItemIndex == potionId).Sum(item => item!.Count) != count - 1) throw new Exception("宠物捡回主人手动丢弃的物品。");
        stage = "real TCP other-player drop automatically collected without a pickup request";
        await ToSignal(GetTree().CreateTimer(5.2), SceneTreeTimer.SignalName.Timeout);
        using var dropper = new GameConnection(); var other = new GameState(); var incoming = new List<Packet>();
        async Task PeerUntil(Func<bool> ready) => await Until(() => { while (dropper.Received.TryDequeue(out var packet)) { other.Apply(packet); incoming.Add(packet); } if (dropper.Errors.TryDequeue(out var error)) throw new IOException(error); return ready(); });
        await dropper.Connect(Client.Assets.Host, Client.Assets.GamePort); await PeerUntil(() => incoming.OfType<S.Connected>().Any());
        await dropper.Send(new C.ClientVersion { VersionHash = [] }); await PeerUntil(() => incoming.OfType<S.ClientVersion>().Any());
        await dropper.Send(new C.Login { AccountID = "PetDropper", Password = "Native123" }); await PeerUntil(() => other.Characters.Count == 1);
        await dropper.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index }); await PeerUntil(() => other.User != null);
        var supply = other.User!.Inventory.First(item => item != null); var beforePickup = State.User.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count);
        await dropper.Send(new C.DropItem { UniqueID = supply.UniqueID, Count = 1 }); await PeerUntil(() => other.User.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count) == 2);
        await Until(() => State.User.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count) == beforePickup + 1);
        await dropper.Send(new C.LogOut()); await PeerUntil(() => other.User == null);
        WindowCall("ShowEquipmentPage", 0); await Until(() => WindowField<Button>("companionPetSlot").Icon != null); await Screenshot("pet-slot-mount-and-real-pickup");
        File.WriteAllText(record, Snapshot());
        GD.Print("PASS native companion pets: real NPC buy/sell, duplicate retention, chicken/deer, all nine pet/mount levels, exact fees/cap/replay, original equip/ride, no attacking, manual drop exclusion and real automatic loot; no client PickUp packet sent.");
        await Client.Quit();
    }
}
