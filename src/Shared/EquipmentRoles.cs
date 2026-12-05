public static class EquipmentRoles
{
    // 用途标签只服务自动筛选，不改变原服跨职业穿戴许可和原协议/存档。
    public static RequiredClass AutomationClass(ItemInfo item)
    {
        if (item.RequiredClass != RequiredClass.None || item.Type != ItemType.Weapon) return item.RequiredClass;
        var role = (item.Name, item.Shape) switch
        {
            ("青铜斧", 4) or ("凌风", 8) or ("王子匕首", 12) or ("烈火血剑", 1) or
            ("修罗", 5) or ("武神剑", 9) or ("炼狱", 14) or ("净化剑", 15) or ("巨斧", 16) or
            ("裁决之杖", 21) or ("龙剑", 19) or ("战神圣灵刀", 26) or ("屠龙", 29) or ("战神神剑", 32) or
            ("爆裂剑", 35) or ("冰封战刃", 52) or ("黑虎锤", 51) or ("野蛮剑", 46) => RequiredClass.Warrior,
            ("三叉戟", 6) or ("钩矛", 10) or ("法师法杖", 17) or ("血噬魂剑", 20) or ("骨玉权杖", 22) or
            ("魔法镰刀", 27) or ("龙法杖", 30) or ("巫术刀", 33) or ("神圣血矛", 36) or
            ("征服者矛", 54) or ("莲花法杖", 39) or ("青锋剑", 47) => RequiredClass.Wizard,
            ("八荒", 11) or ("降魔", 18) or ("无极棍", 23) or ("石竹扇", 28) or ("龙纹剑", 31) or
            ("倚天剑", 34) or ("龙血剑", 37) or ("白骨雕刻扇", 48) or ("红月剑", 25) => RequiredClass.Taoist,
            _ => RequiredClass.None
        };
        var magic = item.Stats[Stat.MinMC] + item.Stats[Stat.MaxMC];
        var tao = item.Stats[Stat.MinSC] + item.Stats[Stat.MaxSC];
        var physical = item.Stats[Stat.MinDC] + item.Stats[Stat.MaxDC];
        // 同名自定义混合属性不套旧武器标签，避免把未知改造误当作无用装备。
        return role switch
        {
            RequiredClass.Warrior when physical > 0 && magic == 0 && tao == 0 => role,
            RequiredClass.Wizard when magic > 0 && tao == 0 => role,
            RequiredClass.Taoist when tao > 0 && magic == 0 => role,
            _ => RequiredClass.None
        };
    }
}
