using Crystal.Native;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

internal static class ArmourGenderChecks
{
    private sealed class Hero(HeroInfo info, PlayerObject owner) : HeroObject(info, owner)
    {
        protected override void Load(CharacterInfo info, MirConnection connection) { Info = info; HInfo = (HeroInfo)info; Stats = new(); }
        public override void Enqueue(Packet packet) { }
    }

    public static void Run(Action<bool, string> check)
    {
        var patches = ClassicEquipmentRevision.ReadPlan(armourGenders: true);
        check(patches.Length == 24 && patches.Select(p => p.Id).Distinct().Count() == 24 &&
            patches.All(p => p.Before.Length == 64 && p.After.Length == 64 && p.Before != p.After), "衣服性别清单不完整或缺少指纹");
        foreach (var patch in patches)
        {
            var expected = patch.Name.Contains("（男）", StringComparison.Ordinal) ? RequiredGender.Male : RequiredGender.Female;
            check(patch.RequiredGender == expected && patch.RequiredClass == null && patch.RequiredAmount == null && patch.Weight == null &&
                patch.Durability == null && patch.ClassBased == null && patch.RequiredType == null, "性别修正夹带其他规则修改");
        }
        foreach (var gender in Enum.GetValues<MirGender>())
        foreach (var role in Enum.GetValues<MirClass>())
        {
            var player = new PlayerObject { Info = new CharacterInfo { Gender = gender, Class = role, Level = 70 }, Stats = new() };
            var hero = new Hero(new HeroInfo(new ClientPackets.NewHero { Gender = gender, Class = role }) { Level = 70 }, player);
            foreach (var required in new[] { RequiredGender.Male, RequiredGender.Female })
            {
                var item = new UserItem(new ItemInfo { Type = ItemType.Armour, RequiredGender = required, RequiredAmount = 65,
                    RequiredClass = (RequiredClass)(1 << (int)role), Weight = 15, Durability = 60000 }) { UniqueID = 12345 };
                var allowed = required == (gender == MirGender.Male ? RequiredGender.Male : RequiredGender.Female);
                check(player.CanEquipItem(item, (int)EquipmentSlot.Armour, false) == allowed &&
                    hero.CanEquipItem(item, (int)EquipmentSlot.Armour, false) == allowed, "人物/英雄未遵守衣服真实性别");
                var state = new GameState();
                state.Apply(new S.UserInformation { ObjectID = 1, RealId = 1, Gender = gender, Class = role, Level = 70,
                    Inventory = [item], Equipment = new UserItem[14], QuestInventory = [] });
                var found = false;
                foreach (var (text, met) in ItemPresentation.Requirements(item, state))
                    if (text.StartsWith("性别 ", StringComparison.Ordinal))
                    { found = true; check(text == "性别 " + required.ToLocalizedString() && met == allowed, "微端性别文案或可穿戴提示错误"); }
                check(found, "微端遗漏衣服性别要求");
            }
        }
        foreach (var stem in new[] { "昆仑龙魂(寶)", "昆仑龙魂(聖)" })
        {
            var family = patches.Where(p => p.Name.StartsWith(stem, StringComparison.Ordinal)).Select(p =>
            {
                var digit = p.Name[^1];
                return new ItemInfo { Name = p.Name, Type = ItemType.Armour, ClassBased = true, RequiredGender = p.RequiredGender!.Value,
                    RequiredClass = char.IsAsciiDigit(digit) ? (RequiredClass)(1 << (digit - '1')) : RequiredClass.None };
            }).ToList();
            foreach (var common in family.Where(i => i.RequiredClass == RequiredClass.None))
            foreach (var role in Enum.GetValues<MirClass>())
            {
                var chosen = Functions.GetRealItem(common, 70, role, family);
                check(chosen != common && chosen.RequiredGender == common.RequiredGender && chosen.RequiredClass == (RequiredClass)(1 << (int)role),
                    "修正模板性别后职业匹配丢失或串到另一性别");
            }
        }
        var sample = new ItemInfo { Index = 1, Name = "性别迁移检查", Type = ItemType.Armour };
        var patchSample = new EquipmentRevision { Id = 1, Name = sample.Name, Before = ClassicEquipmentRevision.Hash(sample), RequiredGender = RequiredGender.Male };
        patchSample.ApplyTo(sample); var after = ClassicEquipmentRevision.Hash(sample); sample.RequiredGender = RequiredGender.None;
        var prepared = ClassicEquipmentRevision.Prepare([sample], [patchSample with { After = after }]);
        check(sample.RequiredGender == RequiredGender.None && prepared.Single().After.RequiredGender == RequiredGender.Male, "预检提前改性别或未生成目标");
        try { (patchSample with { RequiredGender = (RequiredGender)0 }).ApplyTo(sample); throw new Exception("接受非法性别"); }
        catch (InvalidDataException) { check(sample.RequiredGender == RequiredGender.None, "非法性别改变原定义"); }
    }
}
