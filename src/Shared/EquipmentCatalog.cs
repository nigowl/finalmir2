using System.Text.RegularExpressions;

public static class EquipmentCatalog
{
    public static void Refresh(IEnumerable<ItemInfo> items, EquipmentSetCatalog sets = null, PublicShopCatalog shop = null)
    {
        var all = items.ToList();
        foreach (var item in all) item.CatalogAlias = null;
        var setItems = sets?.Sets.SelectMany(set => set.Items).ToHashSet() ?? [];
        foreach (var family in all.Where(item => item.IsEquipment && item.ClassBased && !item.LevelBased)
                     .GroupBy(item => (Name: Regex.Replace(item.Name, @"\d+$", ""), item.Type, item.RequiredGender)))
        {
            var common = family.FirstOrDefault(item => item.RequiredClass == RequiredClass.None && item.Name == family.Key.Name);
            if (common == null || family.Count() < 2 || family.Any(item => setItems.Contains(item.Index))) continue;
            var ids = family.Select(item => item.Index).ToHashSet();
            var offers = shop?.Tabs.SelectMany(tab => tab.Products.Where(product => ids.Contains(product.ItemIndex))
                .Select(product => (tab.Id, product.PriceRate))).Distinct().Count() ?? 0;
            if (offers > 1 || Enum.GetValues<MirClass>().Any(role => !family.Contains(Functions.GetRealItem(common, ushort.MaxValue, role, all)))) continue;
            var basis = Signature(common);
            // 通用模板可能按职业换属性；只有整族规则完全一致才可归并新来源，旧资产不改编号。
            if (family.Any(item => !Signature(item).SequenceEqual(basis))) continue;
            foreach (var item in family.Where(item => item != common)) item.CatalogAlias = common;
        }
    }

    private static byte[] Signature(ItemInfo item)
    {
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) item.Save(writer);
        bytes.Position = 0;
        var copy = new ItemInfo(new BinaryReader(bytes));
        copy.Index = 0; copy.Name = ""; copy.RequiredClass = RequiredClass.None;
        bytes.SetLength(0); bytes.Position = 0;
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
        {
            copy.Save(writer);
            writer.Write(item.TradingPrices != null);
            if (item.TradingPrices is {} prices) { writer.Write(prices.Buy); writer.Write(prices.Sell); writer.Write(prices.Recycle); }
        }
        return bytes.ToArray();
    }
}
