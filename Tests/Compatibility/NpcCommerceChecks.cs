using Crystal.Native;
using S = ServerPackets;

internal static class NpcCommerceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var state = new GameState();
        var product = new ItemInfo { Index = 990401, Name = "配方测试成品", Type = ItemType.Potion, StackSize = 999 };
        var material = new ItemInfo { Index = 990402, Name = "配方测试原料", Type = ItemType.CraftingMaterial, StackSize = 999 };
        var recipe = new ClientRecipeInfo { Gold = 37, Chance = 50, Item = new UserItem(product) { UniqueID = 71, Count = 2 }, Ingredients = [new UserItem(material) { Count = 3 }] };
        state.Apply(new S.NewRecipeInfo { Info = recipe });
        state.Apply(new S.NewItemInfo { Info = product }); state.Apply(new S.NewItemInfo { Info = material });
        check(state.Recipes[71].Item.Info == product && state.Recipes[71].Ingredients[0].Info == material && state.Recipes[71].Gold == 37,
            "原配方未按成品编号保存，或后到物品定义未绑定原料");
        state.Apply(new S.UserInformation { ObjectID = 1, Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = new UserItem[40] });
        state.Apply(new S.LogOutSuccess());
        check(state.Recipes.ContainsKey(71), "换角色清除了本连接只发送一次的配方");
        state.Apply(new S.UserInformation { ObjectID = 2, Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = new UserItem[40] });
        state.User!.Inventory[6] = new UserItem(product) { UniqueID = 89, Count = 20 };
        state.User.Inventory[7] = new UserItem(product) { UniqueID = 90, Count = 3 };
        state.Apply(new S.ConsignItem { UniqueID = 89, Success = false });
        check(state.User.Inventory[6]?.Count == 20, "寄售失败提前移除了整叠物品");
        state.Apply(new S.ConsignItem { UniqueID = 89, Success = true }); var revision = state.InventoryRevision;
        state.Apply(new S.ConsignItem { UniqueID = 89, Success = true });
        check(state.User.Inventory[6] == null && state.User.Inventory[7]?.Count == 3 && state.InventoryRevision == revision,
            "整叠上架未按唯一编号移除，或重复回执误扣其他物品");
        state.Reset(); check(state.Recipes.Count == 0, "断线后仍复用上一连接的配方编号");
    }
}
