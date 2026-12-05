using Server.MirDatabase;
using Server.MirObjects;
using Server.MirEnvir;

internal static class PetCompanionChecks
{
    private sealed class Owner : PlayerObject { public override void Enqueue(Packet packet) { } }
    public static void Run(Action<bool, string> check)
    {
        for (var family = 0; family < PetCompanions.PetNames.Length; family++)
        for (var level = 1; level <= 9; level++)
        {
            var type = PetCompanions.Type(family, level); var info = IntelligentCreatureInfo.GetCreatureInfo(type);
            check(PetCompanions.Family(type) == family && PetCompanions.Level(type) == level && info != null && info.AutoPickupEnabled && info.MinimalFullness == 0, "宠物模板/等级/自动拾取规则错误");
            check(PetCompanions.PickupMilliseconds(type) * 2 == 1100 - level * 100 && PetCompanions.MoveMilliseconds(type) * 2 == 520 - level * 40 && PetCompanions.Bonus(type)[Stat.HP] == level * 10 && PetCompanions.Bonus(type)[Stat.MP] == level * 5, "等级速度和属性错误");
            var pet = new UserIntelligentCreature(type, 0) { petMode = IntelligentCreaturePickupMode.Automatic, CustomName = "原名字", Fullness = 7500 };
            using var bytes = new MemoryStream(); using var writer = new BinaryWriter(bytes); pet.Save(writer); bytes.Position = 0;
            var restored = new UserIntelligentCreature(new BinaryReader(bytes), Envir.Version, Envir.CustomVersion);
            check(restored.PetType == type && restored.petMode == IntelligentCreaturePickupMode.Automatic && restored.CustomName == "原名字" && restored.Fullness == 7500, "原宠物存档未保存等级/装备意图/名字");
            var display = pet.CreateClientIntelligentCreature(); using var protocol = new MemoryStream(); display.Save(new BinaryWriter(protocol)); protocol.Position = 0;
            check(new ClientIntelligentCreature(new BinaryReader(protocol)).PetType == type, "原宠物协议丢失等级模板");
        }
        check(!PetCompanions.IsPet(IntelligentCreatureType.Chick) && PetCompanions.Bonus(IntelligentCreatureType.Chick).Count == 0, "修改了旧宠物加成");
        check(!PetCompanions.IsPet((IntelligentCreatureType)49) && !PetCompanions.IsPet((IntelligentCreatureType)59), "错误接受未知模板");
        check(PetCompanions.PetSellPrice(PetCompanions.Type(0, 9)) == 190000 && PetCompanions.PetSellPrice(PetCompanions.Type(1, 1)) == 15000, "宠物出售退款不匹配真实投入");
        var creature = new IntelligentCreatureObject(new MonsterInfo { AI = 64, Effect = 40, Stats = new Stats { [Stat.HP] = 1 } });
        var owner = new Owner { Info = new CharacterInfo(), Account = new AccountInfo(), Stats = new Stats() };
        check(!creature.IsAttackTarget(owner) && creature.IsFriendlyTarget(owner) && creature.Attacked(owner, 99999) == 0 && !creature.Blocking, "装饰宠物参与伤害或挡路");
        var mount = new ItemInfo { Type = ItemType.Mount, Name = PetCompanions.MountItemName(1), Slots = 5 };
        owner.Info.Mount = new MountInfo(owner);
        owner.Info.Equipment[(int)EquipmentSlot.Mount] = new UserItem(mount);
        check(owner.Mount.CanRide && PetCompanions.MountLevel(mount) == 1, "新坐骑没有自带鞍具");
        mount.Name = "原有坐骑";
        check(!owner.Mount.CanRide && PetCompanions.MountLevel(mount) == 0, "放宽了原有坐骑马鞍要求");
        var gold = owner.Account.Gold; owner.CompanionCare("PETSELL");
        check(owner.Account.Gold == gold && owner.Info.IntelligentCreatures.Count == 0, "无NPC会话能出售宠物");
    }
}
