using Server.MirDatabase;
using Server.MirEnvir;

internal static class PublicServicesFixture
{
    public static void Configure(Envir world, ItemInfo potion, ItemInfo sword)
    {
        var character = world.CharacterList.Single(role => role.Name == "NativeGM");
        character.AccountInfo.Gold = 3_000_000; character.HP = 1; character.MP = 0; character.Level = 50;
        character.Equipment[0] = world.CreateFreshItem(sword);
        character.Inventory = new UserItem[46];
        character.Inventory[45] = world.CreateFreshItem(world.ItemInfoList.Single(item => item.Name == "NativeEquipFixture"));
        character.Inventory[0] = world.CreateFreshItem(world.GetItemInfo("RandomTeleport") ?? throw new InvalidDataException("测试世界缺少随机传送卷轴。"));
        character.Inventory[0].Count = 2;
        character.Magics.AddRange([new UserMagic(Spell.FireBall), new UserMagic(Spell.Fencing)]);
        foreach (var id in new[] { 1, 2 }) character.CurrentQuests.Add(new QuestProgressInfo(id) { StartDateTime = DateTime.UtcNow });
        var second = Path.Combine(Server.Settings.QuestPath, "NativeQuest2.txt");
        File.WriteAllText(second, File.ReadAllText(second).Replace("NativeTarget", "NativeDanger"));
        if (!world.ItemInfoList.Any(PublicShopRules.IsGuildHorn))
            world.ItemInfoList.Add(new ItemInfo { Index = ++world.ItemIndex, Name = "沃玛角", Type = ItemType.CraftingMaterial,
                Image = potion.Image, Price = 1_000_000, StackSize = 999, Weight = 1 });
        var shop = Path.Combine(Server.Settings.NPCPath, "NativeShop.txt");
        var setup = new InIReader(Path.Combine("Configs", "Setup.ini"));
        setup.Write("Optional", "ExpMobLevelDifference", false);
        setup.Write("Game", "TeleportToNPCCost", 1234);
        setup.Save();
        Server.Settings.TeleportToNPCCost = 1234;
        var shopNpc = world.NPCInfoList.Single(npc => npc.FileName == "NativeShop");
        shopNpc.CanTeleportTo = true;
        shopNpc.ShowOnBigMap = true;
        shopNpc.Location = new(shopNpc.Location.X + 1, shopNpc.Location.Y);
        world.NPCInfoList.Add(new NPCInfo { Index = ++world.NPCIndex, MapIndex = 2, FileName = "NativeQuestFinish", Name = "Native Quest Return",
            Location = new(shopNpc.Location.X, shopNpc.Location.Y), ShowOnBigMap = true });
        File.WriteAllText(Path.Combine(Server.Settings.NPCPath, "NativeQuestFinish.txt"), "[@MAIN]\n#SAY\n任务返回点。\n[Quests]\n-1\n");
        File.AppendAllLines(shop, world.ItemInfoList.Where(item => item.Index != potion.Index && PublicShopRules.Category(item) >= 0 && item.Price > 0)
            .GroupBy(item => (item.Type, item.Shape)).Select(group => group.First()).Select(item => item.Name + " 1"));
        world.SaveAccounts();
    }
}
