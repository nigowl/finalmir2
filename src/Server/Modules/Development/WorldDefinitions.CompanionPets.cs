using System.Drawing;
using Mir2.Hosting;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    public int PrepareCompanionPets()
    {
        ValidateCompanionArt();
        var town = World.MapList.Single(map => map.Info.FileName == "3");
        var items = new List<ItemInfo>(); var monsters = new List<MonsterInfo>(); var npcs = new List<NPCInfo>();
        var descriptions = new List<(ItemInfo Item, string Before, string After)>();
        var files = new Dictionary<string, (string? Before, string After)>();
        var itemIndex = Math.Max(World.ItemIndex, World.ItemInfoList.Max(item => item.Index));
        var monsterIndex = Math.Max(World.MonsterIndex, World.MonsterInfoList.Max(monster => monster.Index));
        var npcIndex = Math.Max(World.NPCIndex, World.NPCInfoList.Max(npc => npc.Index));
        var egg = World.ItemInfoList.First(item => item.Type == ItemType.Pets && item.Shape == 1);
        var horse = World.ItemInfoList.First(item => item.Type == ItemType.Mount && item.Shape == 0);
        void StageItem(ItemInfo wanted, string? previous = null)
        {
            var existing = World.ItemInfoList.Where(item => item.Name == wanted.Name || wanted.Type == ItemType.Pets && item.Type == ItemType.Pets && item.Shape == wanted.Shape).ToArray();
            if (existing.Length == 0) { wanted.Index = ++itemIndex; items.Add(wanted); return; }
            if (existing.Length != 1 || existing[0].Name != wanted.Name || existing[0].Type != wanted.Type || existing[0].Shape != wanted.Shape || wanted.Type == ItemType.Pets && existing[0].Effect != 0)
                throw new InvalidDataException("宠物/坐骑定义冲突，未覆盖：" + wanted.Name);
            if (previous != null && existing[0].ToolTip == previous && previous != wanted.ToolTip) descriptions.Add((existing[0], previous, wanted.ToolTip));
        }
        for (var family = 0; family < PetCompanions.PetNames.Length; family++)
        {
            for (var level = 1; level <= PetCompanions.MaxLevel; level++)
            {
                var type = PetCompanions.Type(family, level); var name = PetCompanions.Name(type) + "·" + level + "级";
                var image = (Monster)PetCompanions.PetImage(family);
                var prior = World.MonsterInfoList.Where(monster => monster.Name == name || monster.AI == 64 && monster.Effect == (byte)type).ToArray();
                if (prior.Length == 1 && prior[0].Name == name && prior[0].AI == 64 && prior[0].Effect == (byte)type && prior[0].Image == image) continue;
                if (prior.Length != 0) throw new InvalidDataException("拾取宠物模板冲突，未覆盖：" + name);
                monsters.Add(new MonsterInfo { Index = ++monsterIndex, Name = name, AI = 64, Effect = (byte)type, Image = image, Level = (ushort)level,
                    MoveSpeed = (ushort)Math.Max(150, 550 - level * 40), AttackSpeed = (ushort)PetCompanions.PickupMilliseconds(type), ViewRange = 7,
                    CanTame = false, CanPush = false, CanRecall = true, AutoRev = false, Stats = new Stats { [Stat.HP] = 1 } });
            }
            StageItem(new ItemInfo { Name = PetCompanions.PetNames[family] + "灵契", Type = ItemType.Pets, Shape = (short)PetCompanions.Type(family, 1),
                Image = egg.Image, Price = PetCompanions.PetPrice(family), Weight = 1, StackSize = 1,
                RequiredClass = (RequiredClass)31, RequiredGender = RequiredGender.Male | RequiredGender.Female,
                ToolTip = "随行拾物的伙伴，双击装备。" }, family < 2 ? "双击获得永久" + PetCompanions.PetNames[family] + "并装备，同类仅可持有一只。\n1级 · 不参与攻击 · 自动拾取间隔1.0秒\n装备加成：生命+10，魔力+5；需走到掉落旁拾取，保留归属与背包限制。" : null);
        }
        // 原青骢马九个编号继续可进阶，新货架按真实素材另列完整品种，不改变旧实物外观。
        for (var family = -1; family < PetCompanions.MountNames.Length; family++)
        for (var level = 1; level <= PetCompanions.MaxLevel; level++)
        {
            var model = World.ItemInfoList.FirstOrDefault(item => item.Type == ItemType.Mount && item.Shape == family) ?? horse;
            StageItem(new ItemInfo { Name = PetCompanions.MountItemName(level, family), Type = ItemType.Mount, Shape = (short)Math.Max(0, family), Image = model.Image,
                Price = 50000u + (uint)(Math.Max(0, family) * 10000 + level * (level - 1) / 2 * 10000), Weight = model.Weight, Durability = model.Durability,
                Slots = Math.Max((byte)5, model.Slots), StackSize = 1, RequiredClass = (RequiredClass)31, RequiredGender = RequiredGender.Male | RequiredGender.Female,
                Stats = new Stats { [Stat.HP] = level * 5, [Stat.BagWeight] = level * 5 }, ToolTip = "自备鞍具的坐骑，装备后可骑乘。" }, family < 0 ? $"{level}阶青骢马，自备鞍具；装备后右键坐骑格或使用@骑乘上马。\n可在盟重马倌处进阶，最高9阶；生命和背包负重随阶数提升。" : null);
        }
        var materialModels = World.ItemInfoList.Where(item => item.Type == ItemType.CraftingMaterial && item.Image > 0).DistinctBy(item => item.Image).Take(2).ToArray();
        if (materialModels.Length < 2) throw new InvalidDataException("缺少可复用的碎片图标。");
        foreach (var (name, image) in new[] { (PetCompanions.PetFragment, materialModels[0].Image), (PetCompanions.MountFragment, materialModels[1].Image) })
            StageItem(new ItemInfo { Name = name, Type = ItemType.CraftingMaterial, Image = image, StackSize = 999, Weight = 1, RequiredClass = (RequiredClass)31,
                RequiredGender = RequiredGender.Male | RequiredGender.Female, ToolTip = name == PetCompanions.PetFragment ? "宠物升级材料，交给盟重林小满。" : "坐骑进阶材料，交给盟重牧长风。" },
                name == PetCompanions.PetFragment ? "宠物升级材料，交给盟重灵兽商人。" : "坐骑进阶材料，交给盟重马倌。");
        foreach (var (script, name, content, previous, offset) in new[] { (PetCompanions.PetScript, "灵兽商人", PetStoreScript, PreviousPetStoreScript, -5), (PetCompanions.MountScript, "盟重马倌", MountStoreScript, PreviousMountStoreScript, 5) })
        {
            var path = ProjectPaths.SafePath(paths.World, "Envir/NPCs/" + script + ".txt");
            var existing = World.NPCInfoList.Where(npc => npc.FileName == script || npc.Name == name).ToArray();
            var before = File.Exists(path) ? File.ReadAllText(path) : null;
            if (existing.Length == 1 && existing[0].FileName == script && existing[0].Name == name && existing[0].MapIndex == town.Info.Index && (before == content || before == previous))
            { if (before != content) files.Add(path, (before, content)); continue; }
            if (existing.Length != 0 || before != null) throw new InvalidDataException("宠物/坐骑商人或脚本已自定义，未覆盖。");
            var location = Nearby(new Point(330 + offset, 330), 12).FirstOrDefault(point => town.ValidPoint(point) && town.GetSafeZone(point) != null && FreeNpcTile(town, point) && npcs.All(npc => npc.Location != point) && town.Info.Movements.All(exit => exit.Source != point));
            if (location.IsEmpty) throw new InvalidDataException("盟重缺少商人的安全格。");
            npcs.Add(new NPCInfo { Index = ++npcIndex, Name = name, FileName = script, Location = location, MapIndex = town.Info.Index, Image = (ushort)(script == PetCompanions.PetScript ? 12 : 160), Colour = Color.Gold, ShowOnBigMap = true, CanTeleportTo = true }); files.Add(path, (null, content));
        }
        var drops = CompanionFragmentDrops(files);
        var changed = items.Count + monsters.Count + npcs.Count + descriptions.Count + files.Count + drops.Count;
        if (changed == 0) return 0;
        var counters = (World.ItemIndex, World.MonsterIndex, World.NPCIndex);
        Commit("companion-pets", () =>
        {
            foreach (var file in files) AssetCatalog.AtomicText(file.Key, file.Value.After);
            foreach (var change in descriptions) change.Item.ToolTip = change.After;
            foreach (var drop in drops) drop.Monster.DropPath = drop.After;
            World.ItemInfoList.AddRange(items); World.MonsterInfoList.AddRange(monsters); World.NPCInfoList.AddRange(npcs);
            World.ItemIndex = itemIndex; World.MonsterIndex = monsterIndex; World.NPCIndex = npcIndex;
        }, () =>
        {
            foreach (var file in files) { if (file.Value.Before == null) File.Delete(file.Key); else AssetCatalog.AtomicText(file.Key, file.Value.Before); }
            foreach (var change in descriptions) change.Item.ToolTip = change.Before;
            foreach (var drop in drops) drop.Monster.DropPath = drop.Before;
            foreach (var item in items) World.ItemInfoList.Remove(item);
            foreach (var monster in monsters) World.MonsterInfoList.Remove(monster);
            foreach (var npc in npcs) World.NPCInfoList.Remove(npc);
            (World.ItemIndex, World.MonsterIndex, World.NPCIndex) = counters;
        }, files.Where(file => file.Value.Before != null).Select(file => file.Key));
        return changed;
    }

    private void ValidateCompanionArt()
    {
        void Frame(string library, int index)
        {
            var frame = assets.Decoder.Frame(library, index);
            if (System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(frame) <= 0 || System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(frame.AsSpan(2)) <= 0)
                throw new InvalidDataException($"缺少宠物/坐骑素材帧：{library}/{index}，未安装。 ");
        }
        for (var family = 0; family < PetCompanions.MountNames.Length; family++)
            for (var index = 0; index < 144; index++) Frame($"Mount/{family:00}", index);
        for (var family = 0; family < PetCompanions.PetNames.Length; family++)
        {
            var image = PetCompanions.PetImage(family);
            Frame(image >= 10000 ? $"Pet/{image - 10000:00}" : $"Monster/{image:000}", 0);
        }
    }
}
