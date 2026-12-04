using Crystal.Native;
using Mir2.Companions;
using C = ClientPackets;
using S = ServerPackets;
namespace Mir2.Companion;

public sealed partial class CompanionSession
{
    private long nextPetEquip, nextMountToggle;
    private bool mountRequested;
    private int careLevel, careFragments;
    private uint careGold;
    private string careKey = "", careFragmentName = "";
    private int FragmentCount(string name) => state.User!.Inventory.Concat(state.User.QuestInventory)
        .Where(item => item?.Info.Name == name && item.RentalInformation == null && item.SealedInfo == null && item.ExpireInfo == null &&
            (item.SoulBoundId < 0 || item.SoulBoundId == state.User.RealId)).Sum(item => (int)item!.Count);

    private async Task<bool> DismountForItems()
    {
        if (state.Me?.RidingMount != true) return false;
        await ToggleCompanionMount(false); return true;
    }
    private async Task ToggleCompanionMount(bool riding)
    {
        var now = Environment.TickCount64;
        if (now < nextMountToggle) return;
        nextMountToggle = now + 3000; mountRequested = riding;
        await Asset(new C.Chat { Message = "@骑乘" }, "mount-toggle", 0);
    }
    private async Task<bool> MaintainCompanionPets(long now)
    {
        var user = state.User!;
        if (state.Trading || state.StorageActive || Knowledge == null || state.Me?.Dead != false || Crowded(now)) return false;
        if (!Knowledge.NoCompanionPets && !user.CreatureSummoned && now >= nextPetEquip)
        {
            var owned = user.IntelligentCreatures.FirstOrDefault(pet => PetCompanions.IsPet(pet.PetType));
            nextPetEquip = now + 10000;
            if (owned != null)
            { await connection.Send(new C.UpdateIntelligentCreature { Creature = owned, SummonMe = true }); return true; }
            var contract = user.Inventory.FirstOrDefault(item => item?.Info.Type == ItemType.Pets &&
                PetCompanions.IsPet((IntelligentCreatureType)item.Info.Shape) && Usable(item.Info) && !refused.Contains(item.UniqueID));
            if (contract != null)
            { await Asset(new C.UseItem { Grid = MirGridType.Inventory, UniqueID = contract.UniqueID }, "use", contract.UniqueID); return true; }
        }
        // 只在已脱离战斗的赶路阶段上马，避免NPC修理、换装与上下马互相抢占。
        if (!Knowledge.NoMount && state.Me?.RidingMount == false && now >= nextMountToggle && now - monsterAttackedAt > 3000 &&
            Knowledge.Goal is { } goal && goal.Kind is "hunt" or "accept" or "turn-in" or "service" &&
            (goal.MapId != Knowledge.MapId || Distance(user.Location, new(goal.X, goal.Y)) > 8) &&
            PetCompanions.MountLevel(user.Equipment.ElementAtOrDefault((int)EquipmentSlot.Mount)?.Info) > 0 &&
            user.Equipment[(int)EquipmentSlot.Mount].CurrentDura > 0)
        { await ToggleCompanionMount(true); return true; }
        return false;
    }
    private async Task<bool> CompanionCareLink(string[] links)
    {
        if (Knowledge?.Goal is not { Kind: "service" } goal || goal.NpcId != npcId) return false;
        var pet = goal.Key.StartsWith("pet-upgrade/", StringComparison.Ordinal);
        if (!pet && !goal.Key.StartsWith("mount-upgrade/", StringComparison.Ordinal)) return false;
        var user = state.User!;
        careLevel = pet ? user.CreatureSummoned ? PetCompanions.Level(user.SummonedCreatureType) : 0 :
            PetCompanions.MountLevel(user.Equipment.ElementAtOrDefault((int)EquipmentSlot.Mount)?.Info);
        careFragmentName = pet ? PetCompanions.PetFragment : PetCompanions.MountFragment;
        if (careLevel is < 1 or >= PetCompanions.MaxLevel || PetCompanions.UpgradeCost(careLevel) > user.Gold / 2 ||
            FragmentCount(careFragmentName) < PetCompanions.UpgradeFragments(careLevel)) return false;
        var key = pet ? "pet-upgrade" : "mount-upgrade";
        var link = links.FirstOrDefault(link => link.Equals(key + "-confirm", StringComparison.OrdinalIgnoreCase)) ??
            links.FirstOrDefault(link => link.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (link == null) return false;
        if (!link.EndsWith("-confirm", StringComparison.OrdinalIgnoreCase)) { await Call(npcId, "[@" + link + "]"); return true; }
        careGold = user.Gold; careFragments = FragmentCount(careFragmentName); careKey = goal.Key;
        await Asset(new C.CallNPC { ObjectID = npcId, Key = "[@" + link + "]" }, pet ? "pet-upgrade" : "mount-upgrade",
            pet ? (ulong)(byte)user.SummonedCreatureType : user.Equipment[(int)EquipmentSlot.Mount].UniqueID);
        return true;
    }
    private async Task<bool> CompanionCareResult(Packet packet)
    {
        if (pendingAsset == "mount-toggle" && packet is S.MountUpdate mounted && mounted.ObjectID == state.User!.ObjectID)
        {
            await report(new("asset", Profile.Id, Text: "mount-toggle:" + (mounted.RidingMount == mountRequested ? "成功" : "拒绝")));
            pendingAsset = null; return true;
        }
        if (pendingAsset is not ("pet-upgrade" or "mount-upgrade") || packet is not S.NPCResponse response) return false;
        var rejected = response.Page.FirstOrDefault(line => line.StartsWith("养成失败：", StringComparison.Ordinal));
        if (rejected != null)
        { await report(new("goal-blocked", Profile.Id, Reason: rejected, Text: careKey)); pendingAsset = null; return true; }
        if (response.Page.Count != 0) return false;
        var user = state.User!;
        var level = pendingAsset == "pet-upgrade" ? PetCompanions.Level(user.SummonedCreatureType) :
            PetCompanions.MountLevel(user.Equipment.ElementAtOrDefault((int)EquipmentSlot.Mount)?.Info);
        if (level != careLevel + 1 || user.Gold != careGold - PetCompanions.UpgradeCost(careLevel) ||
            FragmentCount(careFragmentName) != careFragments - PetCompanions.UpgradeFragments(careLevel))
            throw new InvalidDataException("宠物/坐骑升级回执与金币、材料或等级不一致，已停止资产操作。");
        await report(new("asset", Profile.Id, Text: pendingAsset + ":成功", Reason: $"已升至{level}级，金币与碎片扣除一致"));
        pendingAsset = null; pendingNpc = npcId = 0; page = []; serviceVisitKey = ""; return true;
    }
}
