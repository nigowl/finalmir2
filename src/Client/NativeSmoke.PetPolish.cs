using Godot;
using Client.MirObjects;
using System.Reflection;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyPetPolish(Func<string> snapshot)
    {
        var user = State.User!;
        if (!OS.GetCmdlineUserArgs().Contains("--verify-pet-polish-shop-only"))
        {
        stage = "equipped pet slot and removed summon HUD";
        await Until(() => user.CreatureSummoned);
        var savedType = user.SummonedCreatureType;
        WindowCall("ShowEquipmentPage", 0);
        var slot = WindowField<Button>("companionPetSlot");
        var mount = (Button)Client.FindChild("MountShortcut", true, false);
        if (slot.Position != new Vector2(16, 224) || slot.Size != new Vector2(36, 32) || mount.Position != new Vector2(202, 692) || mount.Size != new Vector2(20, 20) ||
            Client.FindChild("PetShortcut", true, false) != null || Client.FindChild("PetPortraitMode", true, false) != null || Client.FindChild("PetCombatMode", true, false) != null)
            throw new Exception("宠物装备格/骑乘快捷键未匹配标注，或仍有旧宠物HUD。");
        await Until(() => slot.Icon != null); await Screenshot("pet-equipment-marked-slot");
        await ClickSelectionControl(slot); await Until(() => !user.CreatureSummoned);
        await ClickSelectionControl(slot); await Until(() => WindowField<Control>("social").Visible);
        SetWindowField("selectedPet", savedType); WindowCall("RenderSocial");
        var equip = WindowField<Button[]>("socialActions")[0]; await ClickSelectionControl(equip);
        await Until(() => user.CreatureSummoned && user.SummonedCreatureType == savedType);
        WindowCall("CloseSocial"); WindowCall("CloseEquipment");
        stage = "original mount rendering and actual mounted walk/run";
        if (State.Me?.RidingMount == true)
        { await ClickSelectionControl(mount); await Until(() => State.Me?.RidingMount == false); await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout); }
        await ClickSelectionControl(mount); await Until(() => State.Me?.RidingMount == true);
        var horseLibrary = $"Mount/{State.Me!.MountType:00}";
        await Until(() => Client.Assets.Sprite(horseLibrary, 0) != null && Client.World.ActorBody(State.Me, Environment.TickCount64) != null);
        var frameMethod = typeof(WorldView).GetMethod("ActorFrame", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Frame? FrameNow() => (Frame?)frameMethod.Invoke(Client.World, [State.Me, Environment.TickCount64, 0]);
        await Until(() => FrameNow()?.Start == FrameSet.Player[MirAction.MountStanding].Start);
        await Screenshot("mounted-standing");
        var start = user.Location;
        var direction = Enum.GetValues<MirDirection>().First(dir => Enumerable.Range(1, 8).All(step => Client.World.Walkable(Functions.PointMove(start, dir, step))));
        var destination = Functions.PointMove(start, direction, 7); var steps = new List<int>(); var previous = start;
        void Movement(Packet packet) { if (packet is S.UserLocation location) { steps.Add(Functions.MaxDistance(previous, location.Location)); previous = location.Location; } }
        Client.PacketReceived += Movement;
        try
        {
            Client.SetDestination(destination, true);
            await Until(() => State.Me!.Action == MirAction.Running && FrameNow()?.Start == FrameSet.Player[MirAction.MountRunning].Start);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Capture(Path.ChangeExtension(Argument("--screenshot"), "mounted-running.png"));
            await Until(() => user.Location == destination);
            if (!steps.Contains(3)) throw new Exception("骑乘未产生原三格跑步回执。");
            Client.SetDestination(start, false); await Until(() => user.Location == start);
        }
        finally { Client.PacketReceived -= Movement; }
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        await ClickSelectionControl(mount); await Until(() => State.Me?.RidingMount == false); await Screenshot("dismounted");
        stage = "pet ignores legacy filters and collects a real TCP distant gold drop";
        var pet = user.IntelligentCreatures.Single(pet => pet.PetType == savedType);
        using var copy = new MemoryStream(); pet.Save(new BinaryWriter(copy)); copy.Position = 0;
        var legacy = new ClientIntelligentCreature(new BinaryReader(copy)) { petMode = IntelligentCreaturePickupMode.SemiAutomatic, Filter = new IntelligentCreatureItemFilter { PetPickupAll = false } };
        Client.Send(new C.UpdateIntelligentCreature { Creature = legacy });
        using var connection = new GameConnection(); var other = new GameState(); var received = new List<Packet>();
        async Task Peer(Func<bool> done) => await Until(() => { while (connection.Received.TryDequeue(out var p)) { other.Apply(p); received.Add(p); } if (connection.Errors.TryDequeue(out var error)) throw new IOException(error); return done(); });
        await ToSignal(GetTree().CreateTimer(5.2), SceneTreeTimer.SignalName.Timeout);
        await connection.Connect(Client.Assets.Host, Client.Assets.GamePort); await Peer(() => received.OfType<S.Connected>().Any());
        await connection.Send(new C.ClientVersion { VersionHash = [] }); await Peer(() => received.OfType<S.ClientVersion>().Any());
        await connection.Send(new C.Login { AccountID = "PetDropper", Password = "Native123" }); await Peer(() => other.Characters.Count == 1);
        await connection.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index }); await Peer(() => other.User != null);
        var goal = Functions.PointMove(user.Location, MirDirection.Right, 6);
        while (other.User!.Location != goal)
        {
            var nextDirection = Functions.DirectionFromPoint(other.User.Location, goal); var next = Functions.PointMove(other.User.Location, nextDirection, 1);
            if (!Client.World.Walkable(next)) throw new Exception("隔离掉落检查路线被阻挡。");
            await connection.Send(new C.Walk { Direction = nextDirection }); await Peer(() => other.User.Location == next);
            await ToSignal(GetTree().CreateTimer(.7), SceneTreeTimer.SignalName.Timeout);
        }
        var gold = user.Gold; var otherGold = other.User.Gold;
        await connection.Send(new C.DropGold { Amount = 123 }); await Peer(() => other.User.Gold == otherGold - 123);
        await Until(() => user.Gold == gold + 123);
        var supply = other.User.Inventory.First(item => item?.Info?.Type == ItemType.Potion);
        var beforeSupply = user.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count);
        var supplied = supply.Count;
        await connection.Send(new C.DropItem { UniqueID = supply.UniqueID, Count = 1 });
        await Peer(() => other.User.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count) == supplied - 1);
        await Until(() => user.Inventory.Where(item => item?.ItemIndex == supply.ItemIndex).Sum(item => item!.Count) == beforeSupply + 1);
        await connection.Send(new C.LogOut()); await Peer(() => other.User == null);
        if (!user.CreatureSummoned || user.SummonedCreatureType != savedType || user.IntelligentCreatures.Single(pet => pet.PetType == savedType).petMode != IntelligentCreaturePickupMode.Automatic)
            throw new Exception("旧宠物设置关闭了装饰宠物拾取或持久装备意图。");
        }
        else
        {
            WindowCall("ShowEquipmentPage", 0); await Screenshot("pet-equipment-final-look"); WindowCall("CloseEquipment");
        }
        stage = "NPC single item direct rows and multiple variant groups";
        var infos = State.Items.Values.Where(info => info.Image > 0).DistinctBy(info => info.FriendlyName).Take(2).ToArray();
        UserItem Sample(ItemInfo info, ulong id) => new(info) { UniqueID = id, Count = 1, CurrentDura = info.Durability, MaxDura = info.Durability };
        Client.RenderGoods(new S.NPCGoods { List = [Sample(infos[0], 900001), Sample(infos[1], 900002), Sample(infos[1], 900003)], Rate = 1, Type = PanelType.Buy });
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var goods = WindowField<VBoxContainer>("npcGoods");
        if (goods.GetChildren().OfType<ShopItemButton>().Count(button => button.Name == "GoodsItem" && !button.Expandable) != 1 || goods.GetChildren().OfType<ShopItemButton>().Count(button => button.Expandable) != 1)
            throw new Exception("NPC单件商品仍需展开，或多规格分组丢失。");
        await Screenshot("npc-single-direct-multiple-group"); WindowField<Control>("npc").Hide();
        WindowCall("TogglePublicShop"); await Until(() => State.PublicShop != null && WindowField<VBoxContainer>("publicShopRows").GetChildCount() > 0);
        foreach (var category in State.PublicShop!.Items.Select(item => item.Category).Distinct())
        {
            SetWindowField("publicShopCategory", category); WindowCall("RenderPublicShop");
            var grouped = State.PublicShop.Items.Where(item => item.Category == category && State.Items.ContainsKey(item.ItemIndex)).GroupBy(item => PublicShopRules.GroupName(State.Items[item.ItemIndex])).ToArray();
            var rows = WindowField<VBoxContainer>("publicShopRows");
            if (rows.GetChildren().OfType<HBoxContainer>().Count() != grouped.Count(group => group.Count() == 1) || rows.GetChildren().OfType<ShopItemButton>().Count(button => button.Expandable) != grouped.Count(group => group.Count() > 1))
                throw new Exception($"商城单件/多规格层级未统一：分类{category}，单件{rows.GetChildren().OfType<HBoxContainer>().Count()}/{grouped.Count(group => group.Count() == 1)}，分组{rows.GetChildren().OfType<ShopItemButton>().Count(button => button.Expandable)}/{grouped.Count(group => group.Count() > 1)}。");
        }
        await Screenshot("public-shop-single-direct"); WindowCall("ClosePublicShop");
        GD.Print("PASS native pet polish: marked equipment slot/equip/remove, no old summon HUD, actual mounted horse/rider frames and original three-cell run, distant original TCP gold automatically collected despite old filters, NPC/public-shop single rows and multi-variant groups.");
        File.WriteAllText(Argument("--pet-record"), snapshot());
        await Client.Quit();
    }
    private async Task VerifySceneGuildNames()
    {
        stage = "smaller scene names and nine real-level guild colours";
        await Until(() => packets.OfType<S.ObjectGuildLevel>().Any(packet => packet.ObjectID == State.User!.ObjectID));
        var me = State.Me!; var ids = new List<uint>();
        try
        {
            for (var level = 1; level <= 9; level++)
            {
                var id = 0x70007000u + (uint)level; ids.Add(id);
                State.Apply(new S.ObjectPlayer { ObjectID = id, Name = $"字号检查{level}", GuildName = $"{level}级行会", Class = me.Class, Gender = me.Gender,
                    Armour = (short)me.Armour, Hair = (byte)me.Hair, Weapon = -1, MountType = -1, Direction = MirDirection.Down, NameColour = System.Drawing.Color.White,
                    Location = new System.Drawing.Point(me.Location.X + ((level - 1) % 3 - 1) * 4, me.Location.Y + 4 + (level - 1) / 3 * 2) });
                State.Apply(new S.ObjectGuildLevel { ObjectID = id, Level = (byte)level });
            }
            if (GuildNamePresentation.NameSize != 11 || GuildNamePresentation.GuildSize != 9 || ids.Select(id => GuildNamePresentation.Colour(State.Actors[id].GuildLevel)).Distinct().Count() != 9)
                throw new Exception("名称未缩小一号或九个等级未使用独立配色。");
            await Screenshot("smaller-names-nine-guild-colours");
        }
        finally { foreach (var id in ids) State.Actors.Remove(id); }
        GD.Print("PASS native scene names: real guild-level subscription reply, 11px names/9px guild text, nine injected presentation samples, normal player-name colours retained.");
    }

}
