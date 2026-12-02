using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using Mir2.Management;
using C = ClientPackets;
using S = ServerPackets;

internal static class ClassicEquipmentSession
{
    public static async Task Run(string[] args)
    {
        var paths = new ProjectPaths();
        if (!paths.Data.Contains("/mir2-classic-", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离装备验证版本。");
        var at = Array.IndexOf(args, "--classic-equipment-session"); var port = int.Parse(args[at + 1]); var record = args[at + 2];
        var saved = File.Exists(record) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(record))! : null;
        var account = saved?["account"] ?? "Classic" + Guid.NewGuid().ToString("N")[..8]; const string password = "Classic123";
        Packet.IsServer = false;
        using var connection = new GameConnection(); var state = new GameState(); var packets = new List<Packet>();
        async Task Until(Func<bool> ready)
        {
            var timer = Stopwatch.StartNew();
            while (true)
            {
                while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                if (ready()) return;
                if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                if (timer.Elapsed.TotalSeconds > 20) throw new TimeoutException("装备TCP验证超时：" + string.Join('|', packets.OfType<S.Chat>().Select(p => p.Message)));
                await Task.Delay(20);
            }
        }
        await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
        await connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => packets.OfType<S.ClientVersion>().Any());
        if (saved == null)
        {
            await connection.Send(new C.NewAccount { AccountID = account, Password = password }); await Until(() => packets.OfType<S.NewAccount>().Any());
            if (packets.OfType<S.NewAccount>().Last().Result != 8) throw new Exception("原TCP注册失败。");
        }
        await connection.Send(new C.Login { AccountID = account, Password = password }); await Until(() => packets.OfType<S.LoginSuccess>().Any());
        if (saved == null)
        {
            await connection.Send(new C.NewCharacter { Name = "经典核对" + Guid.NewGuid().ToString("N")[..5], Class = MirClass.Warrior, Gender = MirGender.Male });
            await Until(() => packets.OfType<S.NewCharacterSuccess>().Any());
        }
        await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index }); await Until(() => state.User != null);
        string Assets() => JsonSerializer.Serialize(new { state.User!.Gold, Items = state.User.Inventory.Where(i => i != null)
            .Select(i => $"{i.UniqueID}:{i.ItemIndex}:{i.Count}:{i.CurrentDura}:{i.MaxDura}").ToArray() });
        var assets = Assets();
        if (saved != null && assets != saved["assets"]) throw new Exception("完整重启后人物资产变化。");
        using var http = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("MIR2_SERVER")!) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", File.ReadAllText(paths.AdminKeyFile).Trim());
        http.DefaultRequestHeaders.Add("X-Mir2-Version", paths.VersionId);
        var original = (await http.GetFromJsonAsync<PublicShopDocument>("management/shop"))!;
        var ids = new[] { 242, 244, 245, 247, 248, 259, 262, 275, 333, 335, 337 };
        var shop = original.Catalog with { Tabs = [new() { Id = 0, Name = "装备验证", Products = ids.Select(id => new PublicShopProduct { ItemIndex = id, PriceRate = 1 }).ToArray() }] };
        using (var response = await http.PutAsJsonAsync("management/shop", new PublicShopEdit(shop, original.Version))) if (!response.IsSuccessStatusCode) throw new Exception("隔离商城保存失败：" + await response.Content.ReadAsStringAsync());
        try
        {
            await connection.Send(new C.PublicShopCatalogRequest()); await Until(() => ids.All(state.Items.ContainsKey) && state.PublicShop != null);
            var sword = state.Items[248]; var axe = state.Items[242];
            if (sword.FriendlyName != "屠龙" || sword.Stats[Stat.MinDC] != 5 || sword.Stats[Stat.MaxDC] != 35 || sword.RequiredAmount != 34 ||
                sword.Weight != 99 || axe.FriendlyName != "炼狱" || axe.Stats[Stat.MaxDC] != 25 || axe.Durability != 28000 ||
                state.Items[247].RequiredType != RequiredType.MaxDC || state.Items[337].RequiredType != RequiredType.MaxSC ||
                state.Items[262].Stats[Stat.MaxMC] != 8) throw new Exception("原TCP定义或微端状态归约不符。");
            if (Assets() != assets) throw new Exception("只读装备目录改变金币或物品。");
        }
        finally
        {
            var current = (await http.GetFromJsonAsync<PublicShopDocument>("management/shop"))!;
            using var response = await http.PutAsJsonAsync("management/shop", new PublicShopEdit(original.Catalog, current.Version)); response.EnsureSuccessStatusCode();
        }
        await connection.Send(new C.LogOut()); await Until(() => packets.OfType<S.LogOutSuccess>().Any());
        File.WriteAllText(record, JsonSerializer.Serialize(new Dictionary<string, string> { ["account"] = account, ["assets"] = assets }));
        Console.WriteLine("PASS 经典装备原TCP注册/登录/定义接收/状态归约/资产保持及正常退出" + (saved != null ? "，完整重启保持。" : "。"));
    }
}
