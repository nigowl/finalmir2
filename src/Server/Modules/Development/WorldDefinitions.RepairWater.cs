using System.Text.Json;
using Server.Helpers;

namespace Server.ConsoleHost;

public sealed record RepairWaterSetup(int Added, int Listed, int ItemIndex, string Backup = "");

public sealed partial class WorldDefinitions
{
    public RepairWaterSetup PrepareRepairWater(SqliteDatabaseStorage storage)
    {
        var existing = World.ItemInfoList.Where(item => RepairWater.IsItem(item) || item.Name == RepairWater.Name).ToArray();
        if (existing.Length > 1 || existing.Any(item => !RepairWater.IsItem(item) || item.Name != RepairWater.Name))
            throw new InvalidDataException("修复神水名称或功能编号与已有物品冲突，未覆盖。");
        var item = existing.SingleOrDefault();
        if (item == null)
        {
            var model = World.ItemInfoList.FirstOrDefault(info => info.Type == ItemType.Scroll && info.Shape == 4 && info.Image > 0)
                ?? throw new InvalidDataException("缺少原版修理油图标参考，未创建修复神水。");
            item = new ItemInfo { Index = Next(World.ItemIndex, World.ItemInfoList.Select(info => info.Index)), Name = RepairWater.Name,
                Type = ItemType.Scroll, Shape = RepairWater.Shape, Image = model.Image, Weight = model.Weight, StackSize = 999, Price = RepairWater.Price,
                RequiredClass = (RequiredClass)31, RequiredGender = RequiredGender.Male | RequiredGender.Female, ToolTip = RepairWater.Description };
        }
        var before = World.PublicShopCatalog;
        var catalog = PublicShopCatalogRules.Current(World);
        var listed = catalog.Tabs.SelectMany(tab => tab.Products).Any(product => product.ItemIndex == item.Index);
        if (existing.Length == 1 && listed) return new(0, 0, item.Index);
        var tabId = (catalog.Tabs.FirstOrDefault(tab => tab.Name.Contains('药')) ?? catalog.Tabs.First()).Id;
        var updated = listed ? catalog : catalog with { Tabs = catalog.Tabs.Select(tab => tab.Id != tabId ? tab : tab with {
            Products = tab.Products.Append(new PublicShopProduct { ItemIndex = item.Index, PriceRate = null }).ToArray() }).ToArray() };
        World.SaveDB(); World.SaveAccounts();
        var backup = ChineseWorldTranslation.Backup(paths, storage, "repair-water");
        var counter = World.ItemIndex;
        try
        {
            storage.Transaction(() =>
            {
                if (existing.Length == 0) { World.ItemInfoList.Add(item); World.ItemIndex = item.Index; }
                PublicShopCatalogRules.Validate(updated, World);
                World.PublicShopCatalog = updated;
                storage.Write(PublicShopCatalogRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(updated));
                World.SaveDB();
            });
        }
        catch
        {
            if (existing.Length == 0) World.ItemInfoList.Remove(item);
            World.ItemIndex = counter; World.PublicShopCatalog = before; throw;
        }
        foreach (var player in World.Players) player.InvalidatePublicShop();
        return new(existing.Length == 0 ? 1 : 0, listed ? 0 : 1, item.Index, backup);
    }
}
