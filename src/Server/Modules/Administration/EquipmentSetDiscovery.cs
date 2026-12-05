using System.Text.RegularExpressions;
using Mir2.Management;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public static class EquipmentSetDiscovery
{
    public static EquipmentSetCandidate[] Read(Envir world)
    {
        var equipment = world.ItemInfoList.Where(EquipmentSets.Supports).ToArray();
        var result = new List<EquipmentSetCandidate>();
        void Add(string name, IEnumerable<ItemInfo> source, string basis)
        {
            var items = source.OrderBy(item => item.Index).ToArray();
            if (items.Length > EquipmentSets.MaximumItems || !items.Any(item => item.Type == ItemType.Bracelet) || !items.Any(item => item.Type == ItemType.Ring)) return;
            var ids = items.Select(item => item.Index).ToArray();
            if (result.Any(candidate => candidate.Items.SequenceEqual(ids))) return;
            result.Add(new(name, ids, basis));
        }
        foreach (var group in equipment.Where(item => item.Set != ItemSet.None).GroupBy(item => item.Set))
        {
            var first = ChineseText.ItemName(group.First().FriendlyName);
            var name = Regex.Replace(first, "（高级）|头盔|项链|手镯|戒指|断头刀|兜帽|手套|[刀剑轮坠]$", "");
            if (first.Contains("高级", StringComparison.Ordinal)) name += "（高级）";
            Add(name + "套装", group, "装备已有套装标记；原有固定加成继续保留，新配置为额外奖励。");
        }
        void Classic(string name, params string[] names) => Add(name, equipment.Where(item => names.Contains(item.Name) || names.Contains(item.FriendlyName) || names.Contains(ChineseText.ItemName(item.Name))),
            "经典系列候选：按当前名称及攻/魔/道属性梯度关联。属性要求数值不是角色等级，请核对后保存。");
        Classic("祖玛·战士", "力量戒指", "骑士手镯", "绿珠", "绿色项链", "黑铁头盔", "裁决之杖", "祖玛裁决之杖");
        Classic("祖玛·法师", "紫罗兰戒指", "紫碧螺", "龙手镯", "龙之手镯", "恶魔铃", "恶魔铃铛", "骨玉权杖", "祖玛骨玉权杖", "祖玛法冠");
        Classic("祖玛·道士", "泰坦戒指", "三眼手镯", "灵魂项链", "龙纹剑", "祖玛道冠");
        Classic("沃玛·战士", "龙戒指", "龙之戒指", "死亡护手", "死神手套", "蓝玉项链", "蓝翡翠", "沃玛战盔");
        Classic("沃玛·法师", "红宝石戒指", "咒术手镯", "思贝儿手镯", "生命项链", "沃玛法冠");
        Classic("沃玛·道士", "铂金戒指", "灵魂泉手镯", "心灵手镯", "珍珠项链", "天珠项链", "沃玛道冠");
        foreach (var name in new[] { "圣战", "法神", "天尊", "苍月", "赤霄", "青冥", "星王", "皓月", "玄门", "冰龙", "金龙", "烛龙" })
            Add(name + "套装", equipment.Where(item => item.FriendlyName.StartsWith(name, StringComparison.Ordinal)), "同系列显示名称候选；保存前请核对等级、职业和实际部位。");
        foreach (var prefix in new[] { "紫狐狸", "红狐狸", "蓝狐狸", "巨紫狐狸", "巨红狐狸", "巨蓝狐狸", "生存" })
            Add(prefix + "套装", equipment.Where(item => ChineseText.ItemName(item.Name).StartsWith(prefix, StringComparison.Ordinal)), "同系列名称、职业属性及等级梯度关联；缺少部位时仅提供可组成的档位。");
        foreach (var grade in new[] { "寶", "聖", "神" })
            Add($"昆仑（{grade}）", equipment.Where(item => item.Name.StartsWith("昆仑", StringComparison.Ordinal) &&
                (item.Name.Contains($"({grade})", StringComparison.Ordinal) || item.Name.Contains($"({grade}物)", StringComparison.Ordinal))),
                "同为60级昆仑系列，按宝/圣/神分开；职业变体保留真实物品编号，可在成员中进一步限制。");
        return result.ToArray();
    }
}
