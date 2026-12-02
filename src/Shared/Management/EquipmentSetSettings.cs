namespace Mir2.Management;

public sealed record EquipmentSetItem(int Id, string Name, ItemType Type, string Requirement, int Image);
public sealed record EquipmentSetCandidate(string Name, int[] Items, string Basis);
public sealed record EquipmentSetDocument(EquipmentSetCatalog Catalog, EquipmentSetCandidate[] Candidates, EquipmentSetItem[] Items, string Version);
public sealed record EquipmentSetEdit(EquipmentSetCatalog Catalog, string Version);
