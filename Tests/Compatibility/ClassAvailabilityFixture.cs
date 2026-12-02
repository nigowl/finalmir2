using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class ClassAvailabilityFixture
{
    public static void Configure(Envir world, string root)
    {
        if (!root.Contains("mir2-class-availability-", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离职业联动夹具。");
        var blade = new ItemInfo { Index = ++world.ItemIndex, Name = "ClassDisabledBlade", Type = ItemType.Weapon,
            RequiredClass = RequiredClass.Assassin, Durability = 10000, Price = 10 };
        var ring = new ItemInfo { Index = ++world.ItemIndex, Name = "ClassEnabledRing", Type = ItemType.Ring,
            RequiredClass = RequiredClass.Warrior, Durability = 10000, Price = 10 };
        var book = new ItemInfo { Index = ++world.ItemIndex, Name = "ClassDisabledBook", Type = ItemType.Book,
            RequiredClass = RequiredClass.Assassin, Shape = (short)Spell.FatalSword, Price = 10, RequiredAmount = 1 };
        var common = new ItemInfo { Index = ++world.ItemIndex, Name = "ClassCommonReward", Type = ItemType.Potion, StackSize = 999 };
        world.ItemInfoList.AddRange([blade, ring, book, common]);
        world.MagicInfoList.First(magic => magic.Spell == Spell.FatalSword).Level1 = 1;
        var role = world.CharacterList.Single(character => character.Name == "NativeGM");
        role.AccountInfo.AdminAccount = false; role.AccountInfo.Gold = 10000;
        role.HP = role.MP = 10000;
        role.Inventory = new UserItem[80]; role.Inventory[0] = world.CreateFreshItem(blade); role.CurrentQuests.Clear();
        foreach (var quest in world.QuestInfoList)
            File.WriteAllText(Path.Combine("Envir", "Quests", quest.FileName + ".txt"),
                "[@DESCRIPTION]\n职业联动验证\n[@CARRYITEMS]\nNativeToken" + quest.Index + " 1\n[@FIXEDREWARDS]\n" +
                blade.Name + " 1\n" + common.Name + " 2\n[@SELECTREWARDS]\n" + blade.Name + " 1\n" +
                (quest.Index == 1 ? ring.Name + " 1\n" : "") + "[@GOLDREWARD]\n77\n");
        File.WriteAllText(Path.Combine("Envir", "NPCs", "NativeShop.txt"),
            "[@MAIN]\n#SAY\n职业联动验证\n<购买/@BUY> <英雄/@CREATEHERO>\n[Quests]\n1\n2\n3\n[Trade]\n" +
            blade.Name + " 1\n" + ring.Name + " 1\n" + book.Name + " 1\n");
        foreach (var map in world.MapInfoList) map.Respawns.Clear();
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "NativeSmoke", Password = "Native123",
            CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow };
        var viewer = new CharacterInfo { Index = ++world.NextCharacterID, Name = "NativeWarrior", AccountInfo = account, Level = 50,
            Class = MirClass.Warrior, Gender = MirGender.Male, HP = 10000, MP = 10000, CurrentMapIndex = role.CurrentMapIndex,
            CurrentLocation = role.CurrentLocation, BindMapIndex = role.BindMapIndex, BindLocation = role.BindLocation,
            CurrentQuests = [new QuestProgressInfo(1)], Heroes = new HeroInfo[1], CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow };
        account.Characters.Add(viewer); world.AccountList.Add(account); world.CharacterList.Add(viewer);
        var ini = new InIReader(Path.Combine("Configs", "Setup.ini"));
        foreach (var name in Enum.GetNames<MirClass>()) ini.Write("Permission", "AllowCreate" + name, true);
        ini.Save(); world.SaveDB(); world.SaveAccounts();
        if (File.Exists(Envir.AccountPath + "n")) throw new InvalidDataException("职业联动夹具账户未完整保存。");
        File.WriteAllText(Path.Combine(root, "class-items.json"), JsonSerializer.Serialize(new { Blade = blade.Index, Ring = ring.Index, Book = book.Index, Common = common.Index,
            Owned = role.Inventory[0].UniqueID }));
    }
}
