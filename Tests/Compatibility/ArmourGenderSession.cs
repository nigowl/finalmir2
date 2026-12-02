using System.Diagnostics;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using C = ClientPackets;
using S = ServerPackets;

internal static class ArmourGenderSession
{
    public static async Task Run(string[] args)
    {
        var paths = new ProjectPaths();
        if (!paths.Data.Contains("/mir2-armour-", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离衣服性别版本。");
        var at = Array.IndexOf(args, "--armour-gender-session"); var port = int.Parse(args[at + 1]); var record = args[at + 2];
        Packet.IsServer = false; using var connection = new GameConnection(); var state = new GameState(); var packets = new List<Packet>();
        async Task Until(Func<bool> ready)
        {
            var timer = Stopwatch.StartNew();
            while (true)
            {
                while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                if (ready()) return;
                if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                if (timer.Elapsed.TotalSeconds > 20) throw new TimeoutException("性别穿戴TCP超时：" + string.Join('|', packets.OfType<S.Chat>().Select(p => p.Message)));
                await Task.Delay(20);
            }
        }
        void Check(bool value, string message) { if (!value) throw new Exception(message); }
        string Assets() => JsonSerializer.Serialize(new { state.User!.Gold, Items = state.User.Inventory.Where(i => i != null).OrderBy(i => i.UniqueID)
            .Select(i => $"{i.UniqueID}:{i.ItemIndex}:{i.Count}:{i.CurrentDura}:{i.MaxDura}").ToArray() });
        await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
        await connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => packets.OfType<S.ClientVersion>().Any());
        await connection.Send(new C.Login { AccountID = "NativeGM", Password = "Native123" }); await Until(() => state.Characters.Count > 0);
        await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index }); await Until(() => state.User != null && state.Hero != null);
        Check(state.User!.Gender == MirGender.Male && state.Hero!.Gender == MirGender.Female, "人物/英雄测试性别错误");
        var original = Assets();
        if (File.Exists(record)) Check(File.ReadAllText(record) == original, "完整重启后资产变化");
        foreach (var hero in new[] { false, true })
        foreach (var id in new[] { 1583, 1577, 1608, 1602 })
        {
            var subject = hero ? state.Hero! : state.User; var grid = hero ? MirGridType.HeroInventory : MirGridType.Inventory;
            var item = state.User.Inventory.Single(i => i?.ItemIndex == id)!; var male = id is 1583 or 1608; var allowed = hero != male;
            Check(item.Info.RequiredGender == (male ? RequiredGender.Male : RequiredGender.Female), "TCP未同步真实衣服性别");
            var sawGender = false;
            foreach (var (text, met) in ItemPresentation.Requirements(item, state, hero))
                if (text.StartsWith("性别 ", StringComparison.Ordinal)) { sawGender = true; Check(met == allowed && text == (male ? "性别 男" : "性别 女"), "详情性别提示不符"); }
            Check(sawGender, "详情没有性别要求");
            packets.Clear(); await connection.Send(new C.EquipItem { Grid = grid, UniqueID = item.UniqueID, To = (int)EquipmentSlot.Armour });
            await Until(() => packets.OfType<S.EquipItem>().Any(p => p.UniqueID == item.UniqueID));
            Check(packets.OfType<S.EquipItem>().Last().Success == allowed, "人物或英雄穿戴许可错误");
            if (allowed)
            {
                Check(subject.Equipment[(int)EquipmentSlot.Armour]?.UniqueID == item.UniqueID, "成功后衣服未进入目标装备槽");
                var slot = Array.FindIndex(state.User.Inventory, 6, i => i == null);
                packets.Clear(); await connection.Send(new C.RemoveItem { Grid = grid, UniqueID = item.UniqueID, To = slot });
                await Until(() => packets.OfType<S.RemoveItem>().Any(p => p.UniqueID == item.UniqueID));
                Check(packets.OfType<S.RemoveItem>().Last().Success, "卸下合法衣服失败");
            }
            Check(Assets() == original && subject.Equipment[(int)EquipmentSlot.Armour] == null, "穿戴拒绝/卸装改变资产或装备槽");
        }
        await connection.Send(new C.LogOut()); await Until(() => packets.OfType<S.LogOutSuccess>().Any());
        File.WriteAllText(record, original);
        Console.WriteLine("PASS 原TCP两档昆仑男女衣服：人物/英雄同性别穿脱成功、异性拒绝、详情文案及资产/重启保持。");
    }
}
