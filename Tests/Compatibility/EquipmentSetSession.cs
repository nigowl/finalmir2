using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using Mir2.Management;
using C = ClientPackets;
using S = ServerPackets;

internal static class EquipmentSetSession
{
    internal static async Task Run(string[] args)
    {
        var paths = new ProjectPaths();
        if (!paths.Data.Contains("/mir2-sets-", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离套装版本。");
        var at = Array.IndexOf(args, "--equipment-set-session"); var port = int.Parse(args[at + 1]); var record = args[at + 2];
        Packet.IsServer = false; using var connection = new GameConnection(); var state = new GameState(); var packets = new List<Packet>();
        async Task Until(Func<bool> ready)
        {
            var timer = Stopwatch.StartNew();
            while (true)
            {
                while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                if (ready()) return;
                if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                if (timer.ElapsedMilliseconds > 15000) throw new TimeoutException("套装原TCP等待超时：" + string.Join('|', packets.OfType<S.Chat>().Select(chat => chat.Message)));
                await Task.Delay(20);
            }
        }
        void Check(bool success, string message) { if (!success) throw new Exception(message); }
        string Assets() => JsonSerializer.Serialize(new { state.User!.Gold,
            Player = state.User.Equipment.Select(item => item == null ? "" : $"{item.UniqueID}:{item.ItemIndex}:{item.Count}:{item.CurrentDura}"),
            Hero = state.Hero!.Equipment.Select(item => item == null ? "" : $"{item.UniqueID}:{item.ItemIndex}:{item.Count}:{item.CurrentDura}"),
            Bag = state.User.Inventory.Where(item => item != null).Select(item => $"{item.UniqueID}:{item.ItemIndex}:{item.Count}") });
        await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
        await connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => packets.OfType<S.ClientVersion>().Any());
        await connection.Send(new C.Login { AccountID = "NativeGM", Password = "Native123" }); await Until(() => state.Characters.Count > 0);
        await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index }); await Until(() => state.User != null && state.Hero != null);
        await connection.Send(new C.EquipmentSetsRequest()); await Until(() => state.EquipmentSets.Sets.Length == 1);
        var set = state.EquipmentSets.Sets.Single();
        Check(EquipmentSets.Active(set, 6, state.User!.Equipment) && EquipmentSets.Active(set, 6, state.Hero!.Equipment), "人物或英雄的真实装备未激活全套");
        Check(set.Items.All(state.Items.ContainsKey), "套装成员定义未随能力请求同步");
        if (args.Contains("--verify-save")) Check(Assets() == File.ReadAllText(record), "套装或人物/英雄编号、数量、耐久、金币没有完整重启保存");
        else
        {
            var assets = Assets();
            using var http = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("MIR2_SERVER")!) };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", File.ReadAllText(paths.AdminKeyFile).Trim());
            http.DefaultRequestHeaders.Add("X-Mir2-Version", paths.VersionId);
            var document = (await http.GetFromJsonAsync<EquipmentSetDocument>("management/equipment-sets"))!;
            async Task Save()
            {
                using var response = await http.PutAsJsonAsync("management/equipment-sets", new EquipmentSetEdit(document.Catalog, document.Version));
                Check(response.IsSuccessStatusCode, "套装在线保存失败：" + await response.Content.ReadAsStringAsync());
                document = (await response.Content.ReadFromJsonAsync<EquipmentSetDocument>())!;
            }
            document.Catalog.Sets[0].Bonuses[0].Stats[Stat.HP] = 25; await Save();
            await Until(() => state.EquipmentSets.Sets[0].Bonuses[0].Stats[Stat.HP] == 25);
            document.Catalog.Sets[0].Enabled = false; await Save();
            await Until(() => !state.EquipmentSets.Sets[0].Enabled);
            Check(!EquipmentSets.Active(state.EquipmentSets.Sets[0], 4, state.User.Equipment), "在线停用仍激活套装");
            var destination = new System.Drawing.Point(state.User.Location.X + 2, state.User.Location.Y + 2);
            packets.Clear(); await connection.Send(new C.Chat { Message = $"@移动 {destination.X} {destination.Y}" });
            await Until(() => packets.OfType<S.Chat>().Any(chat => chat.Message.Contains("无权限", StringComparison.Ordinal)));
            Check(state.User.Location != destination, "停用套装后仍可传送");
            document.Catalog.Sets[0].Enabled = true; document.Catalog.Sets[0].Bonuses[0].Stats[Stat.HP] = 20; await Save();
            await Until(() => state.EquipmentSets.Sets[0].Enabled && state.EquipmentSets.Sets[0].Bonuses[0].Stats[Stat.HP] == 20);
            packets.Clear(); await connection.Send(new C.Chat { Message = $"@移动 {destination.X} {destination.Y}" });
            await Until(() => state.User.Location == destination);
            Check(packets.OfType<S.Chat>().Any(chat => chat.Message.Contains("坐标传送成功", StringComparison.Ordinal)), "套装传送未走实际命令与位置回执");
            set = state.EquipmentSets.Sets[0];
            foreach (var hero in new[] { false, true })
            {
                var subject = hero ? state.Hero! : state.User; var grid = hero ? MirGridType.HeroInventory : MirGridType.Inventory;
                var fullHp = hero ? state.CalculateHeroStats()[Stat.HP] : state.CalculateStats()[Stat.HP];
                foreach (var slot in new[] { EquipmentSlot.Weapon, EquipmentSlot.Helmet, EquipmentSlot.RingL })
                {
                    var item = subject.Equipment[(int)slot]; var to = Array.FindIndex(state.User.Inventory, 6, item => item == null);
                    packets.Clear(); await connection.Send(new C.RemoveItem { Grid = grid, UniqueID = item.UniqueID, To = to });
                    await Until(() => packets.OfType<S.RemoveItem>().Any(packet => packet.UniqueID == item.UniqueID));
                    Check(packets.OfType<S.RemoveItem>().Last().Success && subject.Equipment[(int)slot] == null, "原TCP套装卸装失败");
                    Check((slot == EquipmentSlot.Weapon ? EquipmentSets.Active(set, 6, subject.Equipment) && (hero ? state.CalculateHeroStats()[Stat.HP] : state.CalculateStats()[Stat.HP]) == fullHp : !EquipmentSets.Active(set, 6, subject.Equipment) && (hero ? state.CalculateHeroStats()[Stat.HP] : state.CalculateStats()[Stat.HP]) < fullHp), "卸装没有撤回套装属性");
                    Check(EquipmentSets.Active(set, 4, (hero ? state.User : state.Hero)!.Equipment), "主人与英雄错误共用套装进度");
                    packets.Clear(); await connection.Send(new C.EquipItem { Grid = grid, UniqueID = item.UniqueID, To = (int)slot });
                    await Until(() => packets.OfType<S.EquipItem>().Any(packet => packet.UniqueID == item.UniqueID));
                    Check(packets.OfType<S.EquipItem>().Last().Success && EquipmentSets.Active(set, 6, subject.Equipment), "原TCP重穿未恢复全套");
                }
            }
            Check(Assets() == assets, "套装穿脱改变金币、数量、唯一编号或耐久");
            File.WriteAllText(record, Assets());
        }
        packets.Clear(); await connection.Send(new C.LogOut()); await Until(() => packets.OfType<S.LogOutSuccess>().Any());
        Console.WriteLine(args.Contains("--verify-save") ? "PASS 套装原TCP完整重启：目录/人物与英雄装备编号/数量/耐久/金币保持。" : "PASS 套装原TCP：完整成员定义、人物与英雄分别卸武器/头盔/戒指、奖励撤回恢复及资产守恒。");
    }
}
