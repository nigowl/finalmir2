using System.Runtime.CompilerServices;
using Server;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

internal static class ClassAvailabilityChecks
{
    public static void Run(Action<bool, string> check)
    {
        var world = Envir.Main;
        var enabled = Enum.GetValues<MirClass>().Select(Settings.CanCreateClass).ToArray();
        var heroClasses = Settings.Hero_CanCreateClass;
        var items = world.ItemInfoList; var catalog = world.PublicShopCatalog; var nextId = world.NextUserItemID;
        try
        {
            Settings.AllowCreateWarrior = Settings.AllowCreateWizard = Settings.AllowCreateTaoist = Settings.AllowCreateArcher = true;
            Settings.AllowCreateAssassin = false; Settings.Hero_CanCreateClass = [true, true, true, true, true];
            var assassin = new ItemInfo { Index = 991001, Name = "刺客专用", Type = ItemType.Weapon, RequiredClass = RequiredClass.Assassin, Price = 10 };
            var warrior = new ItemInfo { Index = 991002, Name = "战士专用", Type = ItemType.Weapon, RequiredClass = RequiredClass.Warrior, Price = 10 };
            var shared = new ItemInfo { Index = 991003, Name = "战刺共用", Type = ItemType.Armour, RequiredClass = RequiredClass.Warrior | RequiredClass.Assassin };
            var common = new ItemInfo { Index = 991004, Name = "通用", Type = ItemType.Potion, RequiredClass = RequiredClass.None, StackSize = 999 };
            var book = new ItemInfo { Index = 991005, Name = "刺客技能", Type = ItemType.Book, Shape = (short)Spell.FatalSword,
                RequiredClass = RequiredClass.Assassin, Price = 10 };
            world.ItemInfoList = [assassin, warrior, shared, common, book];
            check(!Settings.IsItemEnabled(assassin) && !Settings.IsItemEnabled(book) && Settings.IsItemEnabled(warrior) &&
                Settings.IsItemEnabled(shared) && Settings.IsItemEnabled(common), "职业过滤误伤通用/多职业物品，或保留禁用品");
            check(!Settings.CanCreateHeroClass(MirClass.Assassin) && Settings.CanCreateHeroClass(MirClass.Archer), "英雄没有与全局职业取交集");
            Settings.Hero_CanCreateClass[(int)MirClass.Archer] = false;
            check(!Settings.CanCreateHeroClass(MirClass.Archer), "全局开关覆盖了英雄独立禁用");
            check(world.CreateDropItem(assassin, true) == null && world.NextUserItemID == nextId, "禁用掉落仍生成物品或占用编号");
            var owned = world.CreateFreshItem(assassin);
            check(owned.Info == assassin && owned.UniqueID > nextId, "已有资产转移用的创建接口被职业开关破坏");
            DropInfo Drop(ItemInfo item) => new() { Item = item, Chance = 1 };
            check(Drop(assassin).AttemptDrop().Items.Count == 0 && Drop(common).AttemptDrop().Items.Single() == common, "普通掉落过滤不正确");
            var first = new DropInfo { Chance = 1, GroupedDrop = new() { First = true } };
            first.GroupedDrop.AddRange([Drop(assassin), Drop(warrior)]);
            check(first.AttemptDrop().Items.Count == 0, "禁用GROUP首件后错误重抽下一件，改变原掉率");
            var random = new DropInfo { Chance = 1, GroupedDrop = new() { Random = true } };
            random.GroupedDrop.AddRange([Drop(assassin), Drop(warrior)]);
            var hits = Enumerable.Range(0, 5000).Count(_ => random.AttemptDrop().Items.Contains(warrior));
            check(hits is > 2200 and < 2800, "过滤禁用品后重分配随机分组概率：" + hits);
            QuestAndShopChecks(check, assassin, warrior, common, book);
            Settings.AllowCreateAssassin = true;
            check(world.CreateDropItem(assassin, true)?.Info == assassin && Settings.CanCreateHeroClass(MirClass.Assassin), "恢复职业后产出/英雄仍隐藏");
            check(PublicShopCatalogRules.Current(world).Tabs.Single().Products.Any(product => product.ItemIndex == assassin.Index) &&
                world.PublicShopCatalog!.Tabs.Single().Products.Length == 2, "隐藏时删除了商城配置，无法恢复");
            Settings.AllowCreateWarrior = Settings.AllowCreateWizard = Settings.AllowCreateTaoist = Settings.AllowCreateAssassin = Settings.AllowCreateArcher = false;
            check(Settings.IsItemEnabled(common) && !Settings.IsItemEnabled(shared), "全部职业禁用时通用物品或专属物品处理错误");
        }
        finally
        {
            Settings.AllowCreateWarrior = enabled[0]; Settings.AllowCreateWizard = enabled[1]; Settings.AllowCreateTaoist = enabled[2];
            Settings.AllowCreateAssassin = enabled[3]; Settings.AllowCreateArcher = enabled[4]; Settings.Hero_CanCreateClass = heroClasses;
            world.ItemInfoList = items; world.PublicShopCatalog = catalog; world.NextUserItemID = nextId;
        }
    }

    private static void QuestAndShopChecks(Action<bool, string> check, ItemInfo assassin, ItemInfo warrior, ItemInfo common, ItemInfo book)
    {
        var world = Envir.Main;
        var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        connection.SentQuestInfo = []; connection.SentItemInfo = []; connection.Observers = [];
        var player = new Player { Info = new CharacterInfo(), Account = new AccountInfo { Gold = 100 }, Connection = connection };
        var quest = new QuestInfo { Index = 99101,
            FixedRewards = [new() { Item = assassin }, new() { Item = common, Count = 2 }],
            SelectRewards = [new() { Item = assassin }, new() { Item = warrior }, new() { Item = book }] };
        player.CheckQuestInfo(quest);
        var shown = player.Packets.OfType<S.NewQuestInfo>().Last().Info;
        check(shown.RewardsFixedItem.Single().Item == common && shown.RewardsSelectItem.Single().Item == warrior &&
            quest.FixedRewards.Count == 2 && quest.SelectRewards.Count == 3, "任务过滤修改了权威定义或漏掉禁用品");
        check(player.TrySelectQuestReward(quest, 0, out var selected) && selected.Item == warrior, "过滤后的第0项错领原第0件");
        check(!player.TrySelectQuestReward(quest, -1, out _) && !player.TrySelectQuestReward(quest, 1, out _), "有选奖时缺选/越界仍可领取");
        Settings.AllowCreateAssassin = true;
        check(!player.TrySelectQuestReward(quest, 0, out _) && player.Account.Gold == 100 && player.Info.Inventory.All(item => item == null), "开关变化后旧下标错领或修改资产");
        check(player.TrySelectQuestReward(quest, 0, out selected) && selected.Item == assassin, "刷新后的合法原第0项无法领取");
        Settings.AllowCreateAssassin = false;
        check(!player.TrySelectQuestReward(quest, 0, out _) && player.TrySelectQuestReward(quest, 0, out selected) && selected.Item == warrior,
            "禁用后旧选择未拒绝或刷新后仍错领");
        Settings.AllowCreateAssassin = true;
        var skillQuest = new QuestInfo { Index = 99102, FixedRewards = [new() { Item = book }], SelectRewards = [new() { Item = book }] };
        player.CheckQuestInfo(skillQuest);
        check(player.Packets.OfType<S.NewQuestInfo>().Last().Info.RewardsFixedItem.Single().Item == book &&
            player.Packets.OfType<S.NewQuestInfo>().Last().Info.RewardsSelectItem.Single().Item == book, "未学习技能的任务书籍奖励被隐藏");
        player.Info.Magics.Add(new UserMagic(Spell.FatalSword) { IsTempSpell = true });
        check(skillQuest.CreateClientQuestInfo(player).RewardsFixedItem.Count == 1, "临时技能错误隐藏了永久任务书奖励");
        player.Info.Magics.Clear(); player.Info.Magics.Add(new UserMagic(Spell.FatalSword));
        player.RefreshQuestRewardAvailability(Spell.FatalSword);
        var refreshed = player.Packets.OfType<S.NewQuestInfo>().Last().Info;
        check(refreshed.RewardsFixedItem.Count == 0 && refreshed.RewardsSelectItem.Count == 0 &&
            !player.TrySelectQuestReward(skillQuest, 0, out _) && player.TrySelectQuestReward(skillQuest, -1, out selected) && selected == null,
            "已学技能的任务书籍没有隐藏，或旧下标可领取其它奖励");
        Settings.AllowCreateAssassin = false;
        quest.SelectRewards = [new() { Item = assassin }];
        connection.SentQuestInfo.Remove(quest); player.CheckQuestInfo(quest);
        check(player.TrySelectQuestReward(quest, -1, out selected) && selected == null, "全部选奖隐藏后不能按无选奖交付");

        world.PublicShopCatalog = new() { Tabs = [new() { Id = 0, Name = "商品", Products = [new() { ItemIndex = assassin.Index }, new() { ItemIndex = warrior.Index }] }] };
        check(player.PublicShopOffers().Select(offer => offer.ItemIndex).SequenceEqual([warrior.Index]) &&
            PublicShopCatalogRules.Current(world).Tabs.Single().Products.Length == 2, "公共商城没有过滤职业");
        Settings.AllowCreateAssassin = true; player.ReadPublicShop(); Settings.AllowCreateAssassin = false;
        var oldOffer = player.Packets.OfType<S.PublicShop>().Last().Items.Single(offer => offer.ItemIndex == assassin.Index);
        player.BuyPublicShop(new() { RequestId = 1, ItemIndex = assassin.Index, Count = 1, UnitPrice = oldOffer.Price });
        check(!player.Packets.OfType<S.PublicShopResult>().Last().Success && player.Account.Gold == 100 && player.Info.Inventory.All(item => item == null),
            "旧公共商城报价买到禁用品或被扣款");
        var script = (NPCScript)RuntimeHelpers.GetUninitializedObject(typeof(NPCScript));
        var goods = new UserItem(assassin) { UniqueID = 9910001 };
        script.Goods = [goods]; player.NPCPage = new(NPCScript.BuyKey);
        player.SendNPCGoods([goods, new(warrior)], 1, PanelType.Buy);
        check(player.Packets.OfType<S.NPCGoods>().Last().List.Single().Info == warrior, "NPC货架没有过滤禁用品");
        script.Buy(player, goods.UniqueID, 1);
        check(player.Account.Gold == 100 && goods.Count == 1 && player.Info.Inventory.All(item => item == null), "旧NPC商品请求扣款或改变库存");
        var recipe = (RecipeInfo)RuntimeHelpers.GetUninitializedObject(typeof(RecipeInfo)); recipe.Item = goods;
        script.CraftGoods = [recipe];
        script.Craft(player, goods.UniqueID, 1, []);
        check(!player.Packets.OfType<S.CraftItem>().Last().Success && player.Account.Gold == 100, "禁用制作仍扣料/扣款");
        player.NPCPage = new(NPCScript.BuyBackKey); player.SendNPCGoods([goods], 1, PanelType.Buy);
        check(player.Packets.OfType<S.NPCGoods>().Last().List.Single() == goods, "隐藏新货架破坏本人已出售资产的回购");
    }

    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void ReceiveChat(string text, ChatType type) { }
    }
}
