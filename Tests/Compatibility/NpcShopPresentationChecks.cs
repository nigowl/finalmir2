internal static class NpcShopPresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var pages = NpcShopPresentation.Format(["你来啦。", "<查看/@BUYSELL> 商店。", "<修理/@REPAIR> 武器。", "<关闭/@EXIT>"], [ItemType.Weapon]);
        check(pages.SequenceEqual(new[] { "你来啦。", "<查看 商店/@BUYSELL>", "<卖出 武器/@BUYSELL>", "<修理 武器/@REPAIR>", "<关闭/@EXIT>" }), "买卖合一入口没有标准化为三个明确功能或改变原链接");
        check(NpcShopPresentation.Format(["普通对白。"], null).SequenceEqual(new[] { "普通对白。" }), "无商店分类的普通NPC对白失败");
        var noSell = NpcShopPresentation.Format(["<查看/@BUY>", "<卖出/@SELL>", "<修理/@REPAIR>"], []);
        check(noSell.SequenceEqual(new[] { "<查看 商店/@BUY>" }), "不具备出售/修理类型仍显示入口");
        var jewelry = NpcShopPresentation.Format(["<购买/@BUYSELLNEW>", "<出售/@SELL>"], [ItemType.Ring, ItemType.Bracelet, ItemType.Necklace]);
        check(jewelry.Count == 2 && jewelry[1] == "<卖出 首饰/@SELL>", "多种首饰分类或已有出售链接去重错误");
        var potion = NpcShopPresentation.Format(["<<查看/@BUYSELL/Yellow>>", "<修理/@REPAIR>"], [ItemType.Potion]);
        check(potion.Count == 2 && potion[0] == "<查看 商店/@BUYSELL/Yellow>" && potion[1] == $"<卖出 {ItemType.Potion.ToLocalizedString()}/@BUYSELL/Yellow>", "药品功能/双尖括号颜色链接处理错误");
        check(NpcShopPresentation.Combined("[@buysellnew]") && !NpcShopPresentation.Combined("[@SELL]"), "买卖合一分类错误");
        check(NpcShopPresentation.Format(["<查看 任务/@QUEST>", "普通对白。"], [ItemType.Weapon]).SequenceEqual(new[] { "<查看 任务/@QUEST>", "普通对白。" }), "商店规范误改非商店对白");
    }
}
