using System.Text.Json;
using Mir2.Management;
using Server.Helpers;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed class EquipmentSetSettings(SqliteDatabaseStorage storage, AdminChanges changes)
{
    public EquipmentSetDocument Read()
    {
        var world = Envir.Main;
        var items = world.ItemInfoList.Where(EquipmentSets.Supports).OrderBy(item => item.Index).Select(item =>
            new EquipmentSetItem(item.Index, item.FriendlyName, item.Type,
                $"{item.RequiredClass.ToLocalizedString()} · {item.RequiredType.ToLocalizedString()} {item.RequiredAmount}", item.Image)).ToArray();
        var candidates = EquipmentSetDiscovery.Read(world);
        return new(world.EquipmentSets, candidates, items, AdminChanges.Version(new { world.EquipmentSets, items, candidates }));
    }

    public EquipmentSetDocument Save(EquipmentSetEdit edit)
    {
        if (edit == null) throw new InvalidDataException("缺少套装配置。");
        AdminChanges.Match(Read().Version, edit.Version);
        EquipmentSetRules.Validate(edit.Catalog, Envir.Main);
        var previous = Envir.Main.EquipmentSets;
        changes.Commit(() =>
        {
            storage.Write(EquipmentSetRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(edit.Catalog));
            Envir.Main.EquipmentSets = edit.Catalog;
        }, () => Envir.Main.EquipmentSets = previous);
        foreach (var player in Envir.Main.Players)
        {
            player.RefreshStats(); player.Hero?.RefreshStats(); player.SendEquipmentSets();
        }
        return Read();
    }
}

public static class EquipmentSetSettingsModule
{
    public static void MapEquipmentSetSettings(this RouteGroupBuilder group)
    {
        group.MapGet("/equipment-sets", (GameRuntime runtime, EquipmentSetSettings settings, CancellationToken token) => runtime.Invoke(settings.Read, token));
        group.MapPut("/equipment-sets", (GameRuntime runtime, EquipmentSetSettings settings, EquipmentSetEdit edit, CancellationToken token) => runtime.Invoke(() => settings.Save(edit), token));
    }
}
