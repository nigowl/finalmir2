using System.Text.Json;
using Client.MirObjects;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyNpcAppearances()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-npc-appearance-", StringComparison.Ordinal) || AssetsPortIsDefault()) throw new Exception("仅允许隔离人物外观检查。");
        stage = "NPC appearance original TCP login";
        await Until(() => Client.HandshakeReady); Client.Login("NpcObserver", "Native123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading);
        await Until(() => State.Actors.Values.Any(actor => actor.Name == "林小满") && State.Actors.Values.Any(actor => actor.Name == "牧长风"));
        var pet = State.Actors.Values.Single(actor => actor.Name == "林小满");
        var stable = State.Actors.Values.Single(actor => actor.Name == "牧长风");
        if (pet.Image != 12 || stable.Image != 160 || pet.NpcRole != "宠物买卖·升级" || stable.NpcRole != "坐骑买卖·进阶") throw new Exception("真实宠骑商人姓名、功能或外观错误。");
        using var audit = JsonDocument.Parse(File.ReadAllText(Argument("--npc-revision")));
        var before = audit.RootElement.GetProperty("Before").EnumerateArray().ToDictionary(row => row.GetProperty("Id").GetInt32(), row => row.GetProperty("Image").GetInt32());
        var changed = audit.RootElement.GetProperty("After").EnumerateArray().Where(row => before[row.GetProperty("Id").GetInt32()] != row.GetProperty("Image").GetInt32()).Select(row => row.GetProperty("Image").GetInt32()).Distinct().ToArray();
        foreach (var image in changed)
        {
            var library = $"NPC/{image:00}"; stage = "NPC original frame warm " + library;
            await Until(() => Client.Assets.Frames(library) is { } frames && frames.Frames.Where(pair => pair.Key is MirAction.Standing or MirAction.Harvest).All(pair =>
                Enumerable.Range(0, 3).All(direction => Client.Assets.PrepareAnimation(library, pair.Value, (MirDirection)direction))));
            var frames = Client.Assets.Frames(library)!.Frames;
            foreach (var frame in frames.Where(pair => pair.Key is MirAction.Standing or MirAction.Harvest).Select(pair => pair.Value))
                for (var direction = 0; direction < 3; direction++)
                for (var step = 0; step < frame.Count; step++)
                    if (Client.Assets.Sprite(library, frame.Start + direction * frame.OffSet + step) == null) throw new Exception("人物实际纹理为空：" + library);
        }
        var panel = SettingsPanel(); Setting(panel, "CRT").ButtonPressed = false; CloseSettingsPanel(panel);
        await Screenshot("npc-revised-town");
        GD.Print($"PASS native NPC appearances: original TCP names/roles and distinct pet/stable bodies; {changed.Length} original libraries, three directions and both idle clips decoded.");
        await Client.Quit();
    }
}
