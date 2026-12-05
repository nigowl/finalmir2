using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyEquipmentAutomation()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").StartsWith("/private/tmp/mir2-gameplay-world.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("装备自动化验收只允许隔离版本。");
        stage = "职业评分/全身修复真实TCP";
        await Until(() => Client.HandshakeReady); Client.Login("EquipScore", "Native123"); await Packet<S.LoginSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && State.Hero != null && State.HeroState == HeroSpawnState.Summoned && !Client.World.Loading);
        var user = State.User!; var hero = State.Hero!;
        string Snapshot() => JsonSerializer.Serialize(new { user.Gold,
            Bag = user.Inventory.Where(item => item != null).OrderBy(item => item.UniqueID).Select(item => new { item.UniqueID, item.ItemIndex, item.Count, item.CurrentDura, item.MaxDura }),
            Worn = user.Equipment.Select(item => item == null ? "" : $"{item.UniqueID}:{item.CurrentDura}:{item.MaxDura}"),
            Hero = hero.Equipment.Select(item => item == null ? "" : $"{item.UniqueID}:{item.CurrentDura}:{item.MaxDura}") });
        var record = Argument("--smoke-record"); if (record.Length == 0) throw new Exception("需要记录文件。");
        if (OS.GetCmdlineUserArgs().Contains("--verify-equipment-saved"))
        {
            if (Snapshot() != File.ReadAllText(record)) throw new Exception("完整重启后金币、装备编号、耐久或神水数量不同。");
            GD.Print("PASS native equipment restart: exact gold/items/durability/hero preserved."); await Client.Quit(); return;
        }
        var glove = user.Inventory.Single(item => item?.Info.FriendlyName == "皮制手套"); var protectedRing = user.Inventory.Single(item => item?.Info.Name == "隔离低分戒指");
        var upgrade = user.Inventory.Single(item => item?.Info.Name == "隔离角色升级戒指"); var heroUpgrade = user.Inventory.Single(item => item?.Info.Name == "隔离英雄升级戒指");
        var ownLeft = user.Equipment[7].UniqueID; var heroLeft = hero.Equipment[7].UniqueID;
        var card = Client.BuildItemTooltip(user.Equipment[5]); card.Position = new(40, 100); Client.AddChild(card);
        await Screenshot("equipment-durability-red"); card.QueueFree();
        var prefs = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        prefs.AutoSell = true; prefs.RecycleWeakerEquipment = true; prefs.RecycleOtherClassEquipment = true; prefs.AutoEquip = true;
        prefs.RecycleEquipmentQualityProtection = true; prefs.RecycleEquipmentProtectAboveQuality = EquipmentGrade.Excellent;
        WindowCall("PersistSettings", prefs);
        await Until(() => WindowField<ConfirmationDialog>("autoEquipDialog").Visible);
        if (!WindowField<ConfirmationDialog>("autoEquipDialog").DialogText.Contains("评分：")) throw new Exception("自动穿戴确认没有评分依据。");
        await Screenshot("equipment-role-score-confirmation");
        await Until(() => user.Equipment[8]?.UniqueID == upgrade.UniqueID && hero.Equipment[8]?.UniqueID == heroUpgrade.UniqueID);
        await Until(() => user.Inventory.All(item => item?.UniqueID != glove.UniqueID) && user.Inventory.Count(item => item != null) == 2);
        if (user.Equipment[7].UniqueID != ownLeft || hero.Equipment[7].UniqueID != heroLeft || user.Inventory.All(item => item?.UniqueID != protectedRing.UniqueID) ||
            !packets.OfType<S.EquipItem>().Any(packet => packet.Grid == MirGridType.HeroInventory && packet.UniqueID == heroUpgrade.UniqueID && packet.Success))
            throw new Exception("人物/英雄弱侧换装、强侧保留或绑定保护不符。");
        var water = user.Inventory.Single(item => RepairWater.IsItem(item?.Info));
        await Until(() => Client.Assets.ItemIcon(water.Info) != null);
        var beforeUse = water.Count; var maximums = user.Equipment.Select(item => item?.MaxDura).ToArray();
        Client.Send(new C.UseItem { Grid = MirGridType.Inventory, UniqueID = water.UniqueID }); await Until(() => water.Count == beforeUse - 1);
        if (!user.Equipment.Where(RepairWater.Supports).All(item => item.CurrentDura == item.MaxDura) || !maximums.SequenceEqual(user.Equipment.Select(item => item?.MaxDura))) throw new Exception("全身修理漏修或改变耐久上限。");
        var afterUse = water.Count; var replies = packets.OfType<S.UseItem>().Count();
        Client.Send(new C.UseItem { Grid = MirGridType.Inventory, UniqueID = water.UniqueID }); await Until(() => packets.OfType<S.UseItem>().Count() > replies);
        if (water.Count != afterUse || packets.OfType<S.UseItem>().Last().Success) throw new Exception("全耐久重复使用仍消耗神水。");
        Client.Send(new C.UseItem { Grid = MirGridType.HeroInventory, UniqueID = water.UniqueID }); await Until(() => water.Count == afterUse - 1);
        if (!hero.Equipment.Where(RepairWater.Supports).All(item => item.CurrentDura == item.MaxDura)) throw new Exception("英雄全身修复没有独立生效。");
        stage = "宠物远距离拾取和原瞬移特效";
        await Until(() => user.CreatureSummoned && State.Actors.Values.Any(CompanionPetPresentation.IsPet));
        await Until(() => Enumerable.Range(1590, 20).All(index => Client.Assets.PrepareSprite("Magic", index)));
        var drawn = new HashSet<int>(); void Drawn(string library, int frame) { if (library == "Magic") drawn.Add(frame); }
        Client.World.EffectFrameDrawn += Drawn;
        using var connection = new GameConnection(); var other = new GameState(); var incoming = new List<Packet>();
        async Task Peer(Func<bool> done) => await Until(() => { while (connection.Received.TryDequeue(out var packet)) { incoming.Add(packet); other.Apply(packet); } if (connection.Errors.TryDequeue(out var error)) throw new IOException(error); return done(); });
        try
        {
            await connection.Connect(Client.Assets.Host, Client.Assets.GamePort); await Peer(() => incoming.OfType<S.Connected>().Any());
            await connection.Send(new C.ClientVersion { VersionHash = [] }); await Peer(() => incoming.OfType<S.ClientVersion>().Any());
            await connection.Send(new C.Login { AccountID = "ScoreDrop", Password = "Native123" }); await Peer(() => other.Characters.Count == 1);
            await connection.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index }); await Peer(() => other.User != null);
            var gold = user.Gold; var peerGold = other.User!.Gold; var pet = State.Actors.Values.Single(CompanionPetPresentation.IsPet);
            if (Functions.MaxDistance(pet.Location, other.User.Location) <= 5) throw new Exception("隔离掉落没有形成远距离追赶。");
            var outs = packets.OfType<S.ObjectTeleportOut>().Count();
            await connection.Send(new C.DropGold { Amount = 123 }); await Peer(() => other.User.Gold == peerGold - 123);
            await Until(() => packets.OfType<S.ObjectTeleportOut>().Count() > outs && drawn.Any(frame => frame is >= 1590 and < 1600) && drawn.Any(frame => frame is >= 1600 and < 1610));
            await Screenshot("pet-pickup-teleport"); await Until(() => user.Gold == gold + 123);
            await connection.Send(new C.LogOut()); await Peer(() => other.User == null);
        }
        finally { Client.World.EffectFrameDrawn -= Drawn; }
        stage = "商城真实购买修复神水";
        Client.Send(new C.PublicShopCatalogRequest()); await Until(() => State.PublicShop?.Items.Any(entry => State.Items.GetValueOrDefault(entry.ItemIndex)?.Name == RepairWater.Name) == true);
        var offer = State.PublicShop!.Items.Single(entry => State.Items[entry.ItemIndex].Name == RepairWater.Name);
        var purchaseGold = user.Gold; var ownedWater = user.Inventory.Where(item => RepairWater.IsItem(item?.Info)).Sum(item => item.Count);
        Client.Send(new C.PublicShopBuy { RequestId = 77201, ItemIndex = offer.ItemIndex, UnitPrice = offer.Price, Count = 1 });
        await Until(() => packets.OfType<S.PublicShopResult>().Any(packet => packet.RequestId == 77201));
        if (!packets.OfType<S.PublicShopResult>().Last().Success || user.Gold != purchaseGold - offer.Price ||
            user.Inventory.Where(item => RepairWater.IsItem(item?.Info)).Sum(item => item.Count) != ownedWater + 1) throw new Exception("商城神水购买没有按真实报价扣款入包。");
        var repairedCard = Client.BuildItemTooltip(user.Equipment[5]); repairedCard.Position = new(40, 100); Client.AddChild(repairedCard);
        await Screenshot("equipment-durability-green"); repairedCard.QueueFree();
        if (user.Inventory.All(item => item?.UniqueID != protectedRing.UniqueID) || user.Equipment[8].UniqueID != upgrade.UniqueID || hero.Equipment[8].UniqueID != heroUpgrade.UniqueID) throw new Exception("后续自动化发生降级或删除绑定装备。");
        File.WriteAllText(record, Snapshot());
        GD.Print("PASS native equipment automation: screenshot glove recycled, role/hero weaker slot upgrades, bound protection, full repair/no-waste/hero receipts, pet true pickup and drawn teleport out/in.");
        await Client.Quit();
    }
}
