public static class ItemDescriptions
{
    public static string Brief(ItemInfo item) => string.IsNullOrWhiteSpace(item.ToolTip) ? Default(item) :
        item.ToolTip.Trim().Split('\n', 2)[0].Trim();

    public static string Default(ItemInfo item) => item.FriendlyName switch
    {
        "大手镯" or "大力手镯" => "据说是大力士穿戴的手镯。",
        "木剑" => "初入江湖时，握在手中的第一柄剑。",
        "乌木剑" => "乌木纹理之间，藏着古朴的气息。",
        "青铜剑" => "青铜铸就的剑身，映着旧日的光。",
        "匕首" => "短刃藏锋，伴旅人走过漫漫长夜。",
        "凌风" => "剑如其名，似有清风掠过刃尖。",
        "破魂" => "冷峻的刃影，留下一个凌厉的名字。",
        "炼狱" => "斧刃沉重，仿佛历经烈火锻造。",
        "井中月" => "弯刃如月，映着江湖的风霜。",
        "裁决之杖" => "古朴而沉重，承载着武者的传说。",
        "骨玉权杖" => "骨纹与玉色之间，流转着古老气息。",
        "龙纹剑" => "龙纹盘绕剑身，古意深藏。",
        "逍遥扇" => "一扇清风，几分江湖逍遥。",
        "布甲" or "布衣" => "针脚朴素，陪伴旅途最初的风雨。",
        "死神手套" => "暗色手套上，留着岁月的痕迹。",
        "骷髅戒指" => "骷髅纹饰间，透出冷峻的气息。",
        "龙之戒指" => "细小的龙纹，盘绕于指间。",
        _ => item.Type switch
        {
            ItemType.Weapon => "久经打磨的兵器，静候新的征途。",
            ItemType.Armour => "一身行装，承载着征途的风霜。",
            ItemType.Helmet => "风尘落在盔沿，志气藏于眉间。",
            ItemType.Necklace => "颈间的一点光，映着远行的身影。",
            ItemType.Bracelet => "腕间的旧物，静候新的冒险。",
            ItemType.Ring => "方寸指环，也有属于自己的故事。",
            ItemType.Amulet => "薄薄符纸上，凝着书符人的心意。",
            ItemType.Belt => "束起行装，再赴下一段征途。",
            ItemType.Boots => "踏过尘土与山河，前路仍在脚下。",
            ItemType.Stone => "石纹深处，似有微光流转。",
            ItemType.Torch => "一点微光，照见旅途中的长夜。",
            ItemType.Potion => "一份随身补给，伴你走过漫长征途。",
            ItemType.Ore => "从山岩深处采来的矿石原料。",
            ItemType.Meat or ItemType.Fish or ItemType.Food => "旅途中收集的食材，带着烟火气。",
            ItemType.CraftingMaterial => "匠人眼中，寻常材料也有用处。",
            ItemType.Scroll => "薄卷藏玄机，展开前请看清用途。",
            ItemType.Gem or ItemType.Socket => "光泽内敛的小物，映着匠心。",
            ItemType.Mount => "与旅人同行的坐骑之物。",
            ItemType.Book => "泛黄书页中，记载着修习的门道。",
            ItemType.Script => "此物另有用途，使用前不妨细看。",
            ItemType.Reins or ItemType.Bells or ItemType.Saddle or ItemType.Ribbon or ItemType.Mask => "坐骑行装的一部分，伴你踏遍山河。",
            ItemType.Hook or ItemType.Float or ItemType.Bait or ItemType.Finder or ItemType.Reel => "临水垂钓时，别忘了这件小物。",
            ItemType.Quest => "一件待交付的信物，牵连着未完的故事。",
            ItemType.Awakening => "沉静的外表下，似乎藏着未醒之力。",
            ItemType.Pets => "一份与灵宠有关的奇妙缘分。",
            ItemType.Transform => "行走江湖，也可换一番装束。",
            ItemType.Deco => "小小摆设，为平日添些趣味。",
            ItemType.MonsterSpawn => "封存着异样气息，使用须谨慎。",
            ItemType.SiegeAmmo => "为城战准备的器物，带着烽火气。",
            ItemType.SealedHero => "封印之中，守候着并肩同行的伙伴。",
            _ => "江湖行囊中的一件物品，自有来处。"
        }
    };
}
