internal static class NpcShopPresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var pages = NpcShopPresentation.Format(["你来啦。", "<查看/@BUYSELL> 商店。", "<修理/@REPAIR> 武器。", "<关闭/@EXIT>"], [ItemType.Weapon]);
        check(pages.SequenceEqual(new[] { "你来啦。", "<买入 武器/@BUYSELL>", "<卖出 武器/@BUYSELL>", "<修理 武器/@REPAIR>", "<关闭/@EXIT>" }), "买卖合一入口没有标准化为三个明确功能或改变原链接");
        check(NpcShopPresentation.Format(["普通对白。"], null).SequenceEqual(new[] { "普通对白。" }), "无商店分类的普通NPC对白失败");
        var noSell = NpcShopPresentation.Format(["<查看/@BUY>", "<卖出/@SELL>", "<修理/@REPAIR>"], []);
        check(noSell.SequenceEqual(new[] { "<买入 物品/@BUY>" }), "不具备出售/修理类型仍显示入口");
        var jewelry = NpcShopPresentation.Format(["<购买/@BUYSELLNEW>", "<出售/@SELL>"], [ItemType.Ring, ItemType.Bracelet, ItemType.Necklace]);
        check(jewelry.Count == 2 && jewelry[1] == "<卖出 首饰/@SELL>", "多种首饰分类或已有出售链接去重错误");
        var potion = NpcShopPresentation.Format(["<<查看/@BUYSELL/Yellow>>", "<修理/@REPAIR>"], [ItemType.Potion]);
        check(potion.Count == 2 && potion[0] == $"<买入 {ItemType.Potion.ToLocalizedString()}/@BUYSELL/Yellow>" && potion[1] == $"<卖出 {ItemType.Potion.ToLocalizedString()}/@BUYSELL/Yellow>", "药品功能/双尖括号颜色链接处理错误");
        var helmets = NpcShopPresentation.Format(["<查看/@BUYSELL> 头盔。", "<修理/@REPAIR> 头盔。"], [ItemType.Helmet]);
        check(helmets.SequenceEqual(new[] { "<买入 头盔/@BUYSELL>", "<卖出 头盔/@BUYSELL>", "<修理 头盔/@REPAIR>" }), "头盔店仍重复品类或带多余句号");
        check(NpcShopPresentation.Format(helmets, [ItemType.Helmet]).SequenceEqual(helmets), "商店入口重复规范化不稳定");
        check(NpcShopPresentation.Format(["<买入/@BUY> 头盔需要等级。"], [ItemType.Helmet]).Single().EndsWith("头盔需要等级。"), "误删有意义的商品说明");
        var offered = NpcShopPresentation.Format(["<查看/@BUYSELL>"], [ItemType.Weapon, ItemType.Armour], [ItemType.Helmet]);
        check(offered[0] == "<买入 头盔/@BUYSELL>" && offered[1] == "<卖出 装备/@BUYSELL>", "买入品类错误复用了NPC回收类型");
        check(NpcShopPresentation.Format(["<查看/@BUYNEW> 头盔。"], [], [ItemType.Helmet]).Single() == "<买入 头盔/@BUYNEW>", "只卖不收的NPC没有按真实货架显示品类");
        check(NpcShopPresentation.Format(["<查看/@BUYUSED>"], [ItemType.Weapon], [ItemType.Helmet], [ItemType.Ring]).Single() == "<买入 戒指/@BUYUSED>", "旧货入口没有使用实际旧货品类");
        check(NpcShopPresentation.Combined("[@buysellnew]") && !NpcShopPresentation.Combined("[@SELL]"), "买卖合一分类错误");
        check(NpcShopPresentation.Format(["<查看 任务/@QUEST>", "普通对白。"], [ItemType.Weapon]).SequenceEqual(new[] { "<查看 任务/@QUEST>", "普通对白。" }), "商店规范误改非商店对白");
    }
}
