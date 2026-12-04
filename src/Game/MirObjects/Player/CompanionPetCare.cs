using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private long nextCompanionEquip;
    private bool AdoptCompanionPet(UserItem item, Action<string> rejection)
    {
        var type = (IntelligentCreatureType)item.Info.Shape;
        if (!PetCompanions.IsPet(type) || Envir.GetMonsterInfo(64, (byte)type) == null)
        { rejection("宠物定义缺失，未消耗灵契，请联系管理员。"); return false; }
        if (Info.IntelligentCreatures.Any(pet => PetCompanions.Family(pet.PetType) == PetCompanions.Family(type)))
        { rejection("已经拥有同类宠物，请在人物宠物格切换装备；未消耗灵契。"); return false; }
        if (Info.IntelligentCreatures.Count >= PetCompanions.PetNames.Length)
        { rejection($"宠物栏已满（最多{PetCompanions.PetNames.Length}只），未消耗灵契。"); return false; }
        if (CurrentMap?.Info.NoIntelligentCreatures != false)
        { rejection("当前地图禁止召唤宠物，请离开该地图后再装备；未消耗灵契。"); return false; }
        var pet = new UserIntelligentCreature(type, Info.IntelligentCreatures.Count) { petMode = IntelligentCreaturePickupMode.SemiAutomatic, CustomName = PetCompanions.Name(type) };
        Info.IntelligentCreatures.Add(pet); Enqueue(pet.GetInfo());
        EquipCompanionPet(type);
        ReceiveChat("已获得" + PetCompanions.Name(type) + "，可在人物宠物格或宠物面板装备。", ChatType.System);
        return true;
    }
    public bool EquipCompanionPet(IntelligentCreatureType type)
    {
        var pet = Info.IntelligentCreatures.FirstOrDefault(pet => pet.PetType == type);
        string reason = pet == null || !PetCompanions.IsPet(type) ? "尚未拥有该宠物，请先使用对应灵契。" :
            Dead ? "角色已死亡，复活后才能装备宠物。" : TradePartner != null || ItemRentalPartner != null ? "正在交易或租赁，结束后才能切换宠物。" :
            CurrentMap?.Info.NoIntelligentCreatures != false ? "当前地图禁止召唤宠物，请离开该地图后再装备。" : null;
        if (reason != null) { ReceiveChat(reason, ChatType.Hint); return false; }
        if (CreatureSummoned && SummonedCreatureType == type) return true;
        if (CreatureSummoned) UnSummonIntelligentCreature(SummonedCreatureType, false);
        foreach (var owned in Info.IntelligentCreatures.Where(owned => PetCompanions.IsPet(owned.PetType))) owned.petMode = IntelligentCreaturePickupMode.SemiAutomatic;
        pet.petMode = IntelligentCreaturePickupMode.Automatic;
        SummonIntelligentCreature(type);
        return CreatureSummoned && SummonedCreatureType == type;
    }
    private void RestoreCompanionPet()
    {
        if (Envir.Time < nextCompanionEquip) return;
        nextCompanionEquip = Envir.Time + 1000;
        if (Dead || CreatureSummoned || Node == null || TradePartner != null || ItemRentalPartner != null || CurrentMap?.Info.NoIntelligentCreatures != false) return;
        var pet = Info.IntelligentCreatures.FirstOrDefault(pet => PetCompanions.IsPet(pet.PetType) && pet.petMode == IntelligentCreaturePickupMode.Automatic);
        if (pet != null) SummonIntelligentCreature(pet.PetType);
    }
    public void CompanionCare(string operation)
    {
        if (operation is not ("MOUNTUPGRADE" or "PETUPGRADE" or "PETSELL")) return;
        // 必须由当前真实NPC页面授权；确认页完成后清会话，重复点击不能连续扣款。
        var expected = operation == "MOUNTUPGRADE" ? PetCompanions.MountScript : PetCompanions.PetScript;
        var npc = CurrentMap?.NPCs.FirstOrDefault(npc => npc.ObjectID == NPCObjectID && npc.Info.FileName == expected);
        if (npc == null || NPCPage == null || !npc.Visible || !npc.VisibleLog.TryGetValue(Info.Index, out var visible) || !visible ||
            !Functions.InRange(CurrentLocation, npc.CurrentLocation, Globals.NpcRange) || Dead || TradePartner != null || ItemRentalPartner != null) return;
        if (!(operation == "MOUNTUPGRADE" ? UpgradeCompanionMount() : CareForCompanionPet(operation)))
        { Enqueue(new S.NPCResponse { Page = ["养成失败：当前金币、碎片或装备条件已变化，请重新查看升级要求。"] }); return; }
        NPCSpeech.Clear(); NPCSuccess.Clear(); NPCPage = null; NPCObjectID = 0; NPCScriptID = 0;
        Enqueue(new S.NPCResponse { Page = [] });
    }

    private bool UpgradeCompanionMount()
    {
        var mount = Info.Equipment[(int)EquipmentSlot.Mount]; var level = PetCompanions.MountLevel(mount?.Info);
        if (level == 0 || level >= PetCompanions.MaxLevel || mount.CurrentDura == 0 || mount.RentalInformation != null || mount.SealedInfo != null || mount.ExpireInfo != null || mount.SoulBoundId >= 0 && mount.SoulBoundId != Info.Index)
        { ReceiveChat("请装备可进阶的完好坐骑；租赁、封印、限时或满9阶的坐骑不能进阶。", ChatType.System); return false; }
        var next = Envir.ItemInfoList.SingleOrDefault(item => item.Type == ItemType.Mount && item.Shape == mount.Info.Shape && item.Name == PetCompanions.NextMountName(mount.Info));
        if (next == null) { ReceiveChat("下阶坐骑定义缺失，未消耗金币或碎片。", ChatType.System); return false; }
        if (!SpendCompanionUpgrade(PetCompanions.MountFragment, level)) return false;
        mount.Info = next; mount.ItemIndex = next.Index;
        CheckItem(mount); Enqueue(new S.RefreshItem { Item = mount }); RefreshStats();
        ReceiveChat($"坐骑已进阶至{level + 1}阶。", ChatType.System); return true;
    }

    private bool CareForCompanionPet(string operation)
    {
        var pet = Info.IntelligentCreatures.FirstOrDefault(pet => pet.PetType == SummonedCreatureType && PetCompanions.IsPet(pet.PetType));
        if (pet == null || !CreatureSummoned) { ReceiveChat("请先装备要升级或出售的宠物。", ChatType.System); return false; }
        var type = pet.PetType; var level = PetCompanions.Level(type);
        if (operation == "PETSELL")
        {
            var gold = PetCompanions.PetSellPrice(type);
            if (!CanGainGold(gold)) { ReceiveChat("金币已接近上限，未出售宠物。", ChatType.System); return false; }
            UnSummonIntelligentCreature(type, false); ReleaseIntelligentCreature(type); GainGold(gold); RefreshStats();
            ReceiveChat($"已出售{PetCompanions.Name(type)}，获得{gold}金币；碎片不返还。", ChatType.System); return true;
        }
        if (level >= PetCompanions.MaxLevel) { ReceiveChat("宠物已达9级。", ChatType.System); return false; }
        var next = PetCompanions.Type(PetCompanions.Family(type), level + 1);
        if (Envir.GetMonsterInfo(64, (byte)next) == null) { ReceiveChat("该等级宠物定义缺失，未消耗金币或碎片。", ChatType.System); return false; }
        if (!SpendCompanionUpgrade(PetCompanions.PetFragment, level)) return false;
        UnSummonIntelligentCreature(type, false); pet.PetType = next; pet.Info = IntelligentCreatureInfo.GetCreatureInfo(next);
        SummonIntelligentCreature(next); GetCreaturesInfo(); RefreshStats();
        ReceiveChat($"宠物已升至{level + 1}级。", ChatType.System); return true;
    }

    private bool SpendCompanionUpgrade(string name, int level)
    {
        var material = Envir.ItemInfoList.SingleOrDefault(item => item.Name == name && item.Type == ItemType.CraftingMaterial);
        var cost = PetCompanions.UpgradeCost(level); var count = PetCompanions.UpgradeFragments(level);
        var available = material == null ? [] : CarriedItems.Where(item => item.Info == material && item.RentalInformation == null && item.SealedInfo == null && item.ExpireInfo == null && (item.SoulBoundId < 0 || item.SoulBoundId == Info.Index)).ToArray();
        if (Account.Gold < cost || available.Sum(item => (long)item.Count) < count)
        { ReceiveChat($"升级需要{cost:N0}金币、{name}×{count}（持有{available.Sum(item => (long)item.Count)}）。", ChatType.System); return false; }
        // 所有条件先整体校验，再沿原库存回执扣除；不足时金币和各叠材料均保持。
        var remaining = count;
        foreach (var item in available)
        {
            var used = (ushort)Math.Min(remaining, item.Count); ConsumeCarriedItem(item, used); remaining -= used;
            if (remaining == 0) break;
        }
        Account.Gold -= cost; Enqueue(new S.LoseGold { Gold = cost }); return true;
    }
}
