using Mir2.Companions;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.ConsoleHost;

public static class CompanionPetDevelopment
{
    public static KnownGoal? Choose(PlayerObject player, CompanionProfile profile, NPCObject[] npcs,
        Dictionary<int, KnownExit?> routes, ISet<string>? blocked)
    {
        if (player.Dead || player.TradePartner != null || player.ItemRentalPartner != null) return null;
        var distances = CompanionSupplies.RouteDistances(player, routes);
        var pets = player.Info.IntelligentCreatures.Where(pet => PetCompanions.IsPet(pet.PetType)).ToArray();
        var pet = pets.FirstOrDefault(pet => player.CreatureSummoned && pet.PetType == player.SummonedCreatureType) ?? pets.FirstOrDefault();
        var mount = player.Info.Equipment[(int)EquipmentSlot.Mount];
        var carried = player.CarriedItems.ToArray();
        foreach (var npc in npcs.Where(npc => distances.ContainsKey(npc.CurrentMap.Info.Index))
            .OrderBy(npc => distances[npc.CurrentMap.Info.Index].Hops)
            .ThenBy(npc => Functions.MaxDistance(distances[npc.CurrentMap.Info.Index].Entry, npc.CurrentLocation)))
        {
            var isPet = npc.Info.FileName == PetCompanions.PetScript;
            if (!isPet && npc.Info.FileName != PetCompanions.MountScript) continue;
            var level = isPet ? pet == null ? 0 : PetCompanions.Level(pet.PetType) : PetCompanions.MountLevel(mount?.Info);
            var name = isPet ? "pet" : "mount";
            var upgradeKey = $"{name}-upgrade/{npc.ObjectID}";
            var fragment = isPet ? PetCompanions.PetFragment : PetCompanions.MountFragment;
            if (level is > 0 and < PetCompanions.MaxLevel && (isPet ? player.CreatureSummoned : mount!.CurrentDura > 0 && mount.RentalInformation == null && mount.SealedInfo == null && mount.ExpireInfo == null) &&
                blocked?.Contains(upgradeKey) != true && PetCompanions.UpgradeCost(level) <= player.Account.Gold / 2 &&
                carried.Where(item => item.Info.Name == fragment && item.RentalInformation == null && item.SealedInfo == null && item.ExpireInfo == null &&
                    (item.SoulBoundId < 0 || item.SoulBoundId == player.Info.Index)).Sum(item => (long)item.Count) >= PetCompanions.UpgradeFragments(level))
                return Goal(upgradeKey, "使用已有碎片和富余金币升级" + (isPet ? "宠物" : "坐骑"));
            if (isPet ? pets.Length > 0 || player.Info.IntelligentCreatures.Count >= PetCompanions.PetNames.Length || carried.Any(item => item.Info.Type == ItemType.Pets && PetCompanions.IsPet((IntelligentCreatureType)item.Info.Shape))
                : mount != null || carried.Any(item => item.Info.Type == ItemType.Mount)) continue;
            if (!player.Info.Inventory.Any(item => item == null)) continue;
            var key = $"{name}-buy/{npc.ObjectID}";
            if (blocked?.Contains(key) == true) continue;
            var script = NPCScript.Get(npc.ScriptID);
            if (!CompanionSupplies.Sells(script)) continue;
            var offer = script.Goods.Where(item => Server.Settings.IsItemEnabled(item.Info) &&
                CompanionSupplyRules.Usable(item.Info, player.Class, player.Gender, player.Level) &&
                (isPet ? item.Info.Type == ItemType.Pets && PetCompanions.IsPet((IntelligentCreatureType)item.Info.Shape) : item.Info.Type == ItemType.Mount && PetCompanions.MountLevel(item.Info) == 1) &&
                item.Info.UnitWeight <= player.Stats[Stat.BagWeight] - player.CurrentBagWeight)
                .OrderBy(item => item.BuyPrice()).FirstOrDefault(item =>
                {
                    var unit = item.Clone(); unit.Count = 1;
                    return CompanionSupplyRules.PurchaseLimit(item, unit.BuyPrice() * (double)NPCScript.PriceRate(player, npc), player.Account.Gold,
                        profile.Traits.Frugality, CompanionSupplyRules.Count(player.Info.Inventory, Stat.HP)) > 0;
                });
            if (offer != null) return Goal(key, "用富余金币购买首只" + (isPet ? "拾取宠物" : "坐骑")) with { NpcItemId = offer.ItemIndex };
            KnownGoal Goal(string goalKey, string reason) => new("service", npc.CurrentMap.Info.Index, npc.CurrentLocation.X, npc.CurrentLocation.Y,
                reason + "：" + npc.Name, NpcId: npc.ObjectID, NextExit: routes[npc.CurrentMap.Info.Index], Key: goalKey);
        }
        return null;
    }
}
