namespace Mir2.Management;

public sealed record ItemDefinition
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string InternalName { get; set; } = "";
    public ItemType Type { get; set; }
    public ItemGrade Grade { get; set; }
    public int Image { get; set; }
    public int Shape { get; set; }
    public int StackSize { get; set; }
    public RequiredType RequiredType { get; set; }
    public int RequiredAmount { get; set; }
    public RequiredClass RequiredClass { get; set; }
    public RequiredGender RequiredGender { get; set; }
    public int Weight { get; set; }
    public int Durability { get; set; }
    public int Light { get; set; }
    public string ToolTip { get; set; } = "";
    public Stats Stats { get; set; } = new();
    public string Version { get; set; } = "";
}
