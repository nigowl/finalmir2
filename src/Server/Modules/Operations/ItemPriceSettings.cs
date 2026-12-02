using System.Text.Json;
using Mir2.Management;
using Server.Helpers;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed class ItemPriceSettings(SqliteDatabaseStorage storage, AdminChanges changes)
{
    public ItemPriceRow[] Read() => Envir.Main.ItemInfoList.Where(item => item.CatalogAlias == null).OrderBy(item => item.Index).Select(Row).ToArray();

    private static ItemPriceRow Row(ItemInfo item)
    {
        var prices = ItemPriceRules.Get(item);
        return new(prices, item.FriendlyName, item.Type, item.Image, PublicShopRules.UnitText(item), AdminChanges.Version(prices), Details(item));
    }

    private static string[] Details(ItemInfo item)
    {
        var lines = new List<string> { item.Type.ToLocalizedString(),
            $"{item.RequiredType.ToLocalizedString()} {item.RequiredAmount} · 职业 {item.RequiredClass.ToLocalizedString()} · 性别 {item.RequiredGender.ToLocalizedString()}",
            $"负重 {item.UnitWeight:0.##}" + (item.IsEquipment ? $" · 耐久 {item.Durability / 1000}" : $" · 堆叠 {item.StackSize}") };
        lines.AddRange(StatLines(item));
        if (item.ClassBased)
            foreach (var role in Enum.GetValues<MirClass>())
            {
                var actual = Functions.GetRealItem(item, ushort.MaxValue, role, Envir.Main.ItemInfoList);
                if (actual != item && !actual.Stats.Equals(item.Stats))
                    lines.Add($"{role.ToLocalizedString()}方案：{string.Join("，", StatLines(actual))}");
            }
        if (!string.IsNullOrWhiteSpace(item.ToolTip)) lines.Add(item.ToolTip);
        return lines.ToArray();
    }

    private static IEnumerable<string> StatLines(ItemInfo item)
    {
        var ranges = new[] { (Stat.MinDC, Stat.MaxDC, "攻击"), (Stat.MinMC, Stat.MaxMC, "魔法"), (Stat.MinSC, Stat.MaxSC, "道术"),
            (Stat.MinAC, Stat.MaxAC, "防御"), (Stat.MinMAC, Stat.MaxMAC, "魔御") };
        foreach (var (min, max, name) in ranges)
            if (item.Stats[min] != 0 || item.Stats[max] != 0) yield return $"{name} {item.Stats[min]} - {item.Stats[max]}";
        foreach (var pair in item.Stats.Values.Where(pair => pair.Key > Stat.MaxSC)) yield return $"{pair.Key.ToLocalizedString()} {pair.Value}";
    }

    public ItemPriceRow Save(ItemPriceEdit edit)
    {
        if (edit?.Prices == null) throw new InvalidDataException("缺少物品价格。");
        var world = Envir.Main;
        var info = world.GetItemInfo(edit.Prices.ItemIndex) ?? throw new InvalidDataException("物品不存在。");
        AdminChanges.Match(Row(info).Version, edit.Version);
        var catalog = world.PublicShopCatalog ?? PublicShopCatalogRules.Current(world);
        if (edit.Prices.Buy == 0 && catalog.Tabs.SelectMany(tab => tab.Products).Any(product => product.ItemIndex == info.Index))
            throw new InvalidDataException("商城中仍有此商品，请先移除商品后再将买价设为0。");
        var previous = info.TradingPrices; var previousCatalog = world.PublicShopCatalog;
        changes.Commit(() => {
            info.TradingPrices = edit.Prices with { };
            PublicShopCatalogRules.Validate(catalog, world, loading: true);
            // 与旧商城倍率转换在同一事务保存，改买价后重启不能重新按旧绝对价换算。
            storage.Write(ItemPriceRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(ItemPriceRules.Current(world)));
            storage.Write(PublicShopCatalogRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(catalog));
            world.PublicShopCatalog = catalog;
        }, () => { info.TradingPrices = previous; world.PublicShopCatalog = previousCatalog; });
        foreach (var player in world.Players) {
            player.InvalidatePublicShop();
            player.Connection.SendItemPrice(info);
        }
        return Row(info);
    }
}
