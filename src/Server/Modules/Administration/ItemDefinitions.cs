using Mir2.Management;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed class ItemDefinitions(AdminChanges changes)
{
    private static ItemInfo Item(int id) => Envir.Main.GetItemInfo(id) ?? throw new FileNotFoundException("未找到物品。");
    public ItemDefinition Read(int id)
    {
        var item = Item(id);
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) item.Save(writer);
        return new() { Id = id, Name = item.FriendlyName, InternalName = item.Name, Type = item.Type, Grade = item.Grade,
            Image = item.Image, Shape = item.Shape, StackSize = item.StackSize, RequiredType = item.RequiredType,
            RequiredAmount = item.RequiredAmount, RequiredClass = item.RequiredClass, RequiredGender = item.RequiredGender,
            Weight = item.Weight, Durability = item.Durability, Light = item.Light, ToolTip = item.ToolTip,
            Stats = new Stats(item.Stats), Version = AdminChanges.Version(bytes.ToArray()) };
    }

    public void Save(int id, ItemDefinition edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var before = Read(id);
        AdminChanges.Match(before.Version, edit.Version);
        if (edit.Id != id || edit.InternalName != before.InternalName || edit.Name != before.Name || edit.Type != before.Type ||
            edit.Grade != before.Grade || edit.Image != before.Image || edit.Shape != before.Shape || edit.StackSize != before.StackSize)
            throw new InvalidDataException("物品编号、名称、类型、外观和堆叠规则不能通过属性编辑修改。");
        if (!Enum.IsDefined(edit.RequiredType) || edit.RequiredAmount is < 0 or > 255 ||
            (int)edit.RequiredClass is < 1 or > 31 || (int)edit.RequiredGender is < 1 or > 3 ||
            edit.Weight is < 0 or > 255 || edit.Durability is < 0 or > 65535 || edit.Light is < 0 or > 255 ||
            edit.ToolTip == null || edit.ToolTip.Length > 4000 || edit.ToolTip.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
            throw new InvalidDataException("物品要求、负重、耐久、光照或说明无效。");
        if (edit.Stats?.Values == null || edit.Stats.Values.Count > Enum.GetValues<Stat>().Length ||
            edit.Stats.Values.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value < -1000000 ||
                pair.Value > (pair.Key is Stat.HP or Stat.MP ? 100000000 : 1000000)))
            throw new InvalidDataException("物品属性编号或数值无效。");
        foreach (var (min, max) in new[] { (Stat.MinDC, Stat.MaxDC), (Stat.MinMC, Stat.MaxMC), (Stat.MinSC, Stat.MaxSC),
                     (Stat.MinAC, Stat.MaxAC), (Stat.MinMAC, Stat.MaxMAC) })
            // 原库含反向上下限；未修改的旧值保持，实际修改时才验证新范围。
            if ((edit.Stats[min] != before.Stats[min] || edit.Stats[max] != before.Stats[max]) && edit.Stats[min] > edit.Stats[max])
                throw new InvalidDataException($"{min.ToLocalizedString()}不能大于{max.ToLocalizedString()}。");
        var item = Item(id);
        changes.Commit(() => Apply(item, edit), () => Apply(item, before));
    }

    private static void Apply(ItemInfo item, ItemDefinition edit)
    {
        item.RequiredType = edit.RequiredType; item.RequiredAmount = (byte)edit.RequiredAmount;
        item.RequiredClass = edit.RequiredClass; item.RequiredGender = edit.RequiredGender;
        item.Weight = (byte)edit.Weight; item.Durability = (ushort)edit.Durability; item.Light = (byte)edit.Light;
        item.ToolTip = edit.ToolTip; item.Stats = new Stats(edit.Stats);
    }
}
