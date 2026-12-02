using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using Mir2.Management;
using C = ClientPackets;
using S = ServerPackets;

internal static class ClassAvailabilitySession
{
    public static async Task Run(string[] args)
    {
        var paths = new ProjectPaths();
        if (!paths.Data.Contains("mir2-class-availability-", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离职业联动版本。");
        var port = int.Parse(args[Array.IndexOf(args, "--class-availability-session") + 1]);
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(paths.Data, "class-items.json")));
        int Id(string name) => fixture.RootElement.GetProperty(name).GetInt32();
        var owned = fixture.RootElement.GetProperty("Owned").GetUInt64();
        Packet.IsServer = false;
        using var connection = new GameConnection(); var state = new GameState(); var packets = new List<Packet>();
        async Task Until(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                if (condition()) return;
                if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                if (timer.ElapsedMilliseconds > 15000) throw new TimeoutException("职业联动TCP超时：" + string.Join('/', packets.TakeLast(8).Select(packet => packet.GetType().Name)) + (state.User == null ? "" : " 资产=" + Assets() + " 已完成=" + string.Join(',', state.CompletedQuests)));
                await Task.Delay(20);
            } while (true);
        }
        void Check(bool value, string message) { if (!value) throw new Exception(message); }
        int Count(int id) => state.User!.Inventory.Where(item => item?.ItemIndex == id).Sum(item => item.Count);
        string Assets() => JsonSerializer.Serialize(new { state.User!.Gold,
            Items = state.User.Inventory.Concat(state.User.QuestInventory).Where(item => item != null).Select(item => new { item.UniqueID, item.ItemIndex, item.Count }) });
        async Task<T> Send<T>(Packet packet) where T : Packet
        { packets.Clear(); await connection.Send(packet); await Until(() => packets.OfType<T>().Any()); return packets.OfType<T>().Last(); }
        await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
        await Send<S.ClientVersion>(new C.ClientVersion { VersionHash = [] });
        await Send<S.LoginSuccess>(new C.Login { AccountID = "NativeGM", Password = "Native123" });
        await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index });
        await Until(() => state.User != null && state.Map != null && state.QuestDefinitions.Count >= 3 && state.Actors.Values.Any(actor => actor.Kind == ObjectType.Merchant));
        if (args.Contains("--verify-save"))
        {
            Check(state.User!.Inventory.Any(item => item?.UniqueID == owned && item.ItemIndex == Id("Blade")) &&
                Count(Id("Blade")) == 1 && Count(Id("Ring")) == 1 && Count(Id("Common")) == 4 &&
                state.CompletedQuests.Contains(1) && state.CompletedQuests.Contains(2), "重启后原资产或任务奖励丢失/复制");
            await Send<S.PublicShop>(new C.PublicShopRequest());
            Check(state.PublicShop!.Items.Any(offer => offer.ItemIndex == Id("Book")), "重启后职业开关没有恢复");
            await Send<S.LogOutSuccess>(new C.LogOut());
            Console.WriteLine("PASS 职业联动原TCP重启：原装备编号、奖励数量和完成任务持久保留。"); return;
        }
        using var http = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("MIR2_SERVER")!) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", File.ReadAllText(paths.AdminKeyFile).Trim());
        http.DefaultRequestHeaders.Add("X-Mir2-Version", paths.VersionId);
        async Task Enable(bool value)
        {
            var settings = (await http.GetFromJsonAsync<ServerSettingsDocument>("/management/settings"))!;
            using var response = await http.PutAsJsonAsync("/management/settings", new ServerSettingsEdit(settings.Values with { AllowCreateAssassin = value }, settings.Version));
            Check(response.IsSuccessStatusCode, "职业设置保存失败：" + await response.Content.ReadAsStringAsync());
        }
        var npc = state.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant).Id;
        Check(state.User!.Gold == 10000 && state.User.Inventory.Any(item => item?.UniqueID == owned && item.ItemIndex == Id("Blade")), "隔离账户初始资产未正确保存");
        async Task Main() => _ = await Send<S.NPCResponse>(new C.CallNPC { ObjectID = npc, Key = "[@MAIN]" });
        await Send<S.PublicShop>(new C.PublicShopRequest());
        var oldOffer = state.PublicShop!.Items.Single(offer => offer.ItemIndex == Id("Book"));
        await Main();
        var goods = await Send<S.NPCGoods>(new C.CallNPC { ObjectID = npc, Key = "[@BUY]" });
        var oldGoods = goods.List.Single(item => item.ItemIndex == Id("Blade"));
        await connection.Send(new C.AcceptQuest { NPCIndex = npc, QuestIndex = 1 }); await Until(() => state.Quests.ContainsKey(1));
        var original = Assets();
        await Enable(false);
        await Until(() => state.PublicShop!.Items.All(offer => offer.ItemIndex != Id("Book")) && state.QuestDefinitions[1].RewardsSelectItem.Count == 1);
        Check(state.QuestDefinitions[1].RewardsSelectItem.Single().Item.Index == Id("Ring") &&
            state.QuestDefinitions[1].RewardsFixedItem.Single().Item.Index == Id("Common") && Assets() == original,
            "热禁用未同步筛选任务或修改了已有资产");
        var rejected = await Send<S.PublicShopResult>(new C.PublicShopBuy { RequestId = 1, ItemIndex = oldOffer.ItemIndex, Count = 1, UnitPrice = oldOffer.Price });
        Check(!rejected.Success && Assets() == original, "旧商城报价买到禁用品或扣款");
        await Main(); goods = await Send<S.NPCGoods>(new C.CallNPC { ObjectID = npc, Key = "[@BUY]" });
        Check(goods.List.All(item => item.ItemIndex != Id("Blade") && item.ItemIndex != Id("Book")), "NPC货架没有隐藏禁用品");
        await Send<S.Chat>(new C.BuyItem { ItemIndex = oldGoods.UniqueID, Count = 1, Type = PanelType.Buy });
        Check(Assets() == original, "旧NPC商品请求改变资产");
        await Main();
        await Send<S.Chat>(new C.FinishQuest { QuestIndex = 1, SelectedItemIndex = 0 });
        Check(state.Quests.ContainsKey(1) && Assets() == original, "热切换后旧奖励下标被直接交付或扣任务物品");
        await connection.Send(new C.FinishQuest { QuestIndex = 1, SelectedItemIndex = 0 }); await Until(() => state.CompletedQuests.Contains(1) && state.User!.Gold == 10077 && Count(Id("Ring")) == 1 && Count(Id("Common")) == 2);
        Check(Count(Id("Blade")) == 1 && Count(Id("Ring")) == 1 && Count(Id("Common")) == 2 && state.User!.Gold == 10077,
            "过滤后选择了错误奖励、发出禁用品或金币不守恒");
        await Main(); await connection.Send(new C.AcceptQuest { NPCIndex = npc, QuestIndex = 2 }); await Until(() => state.Quests.ContainsKey(2));
        await Send<S.Chat>(new C.FinishQuest { QuestIndex = 2, SelectedItemIndex = -1 });
        await connection.Send(new C.FinishQuest { QuestIndex = 2, SelectedItemIndex = -1 }); await Until(() => state.CompletedQuests.Contains(2) && state.User!.Gold == 10154 && Count(Id("Common")) == 4);
        Check(Count(Id("Common")) == 4 && Count(Id("Blade")) == 1 && state.User!.Gold == 10154, "全选奖隐藏后的交付错误");
        await Main();
        var hero = await Send<S.HeroCreateRequest>(new C.CallNPC { ObjectID = npc, Key = "[@CREATEHERO]" });
        Check(!hero.CanCreateClass[(int)MirClass.Assassin], "英雄创建仍允许全局禁用职业");
        await Enable(true); await Until(() => state.PublicShop!.Items.Any(offer => offer.ItemIndex == Id("Book")) && state.QuestDefinitions[1].RewardsSelectItem.Count == 2);
        Check(state.User!.Inventory.Any(item => item?.UniqueID == owned && item.ItemIndex == Id("Blade")), "重新启用时原装备编号改变");
        await Send<S.LogOutSuccess>(new C.LogOut());
        Console.WriteLine("PASS 职业联动原TCP：热开关、商城/NPC旧请求拒绝、任务选奖防错位、全隐藏交付、英雄交集和已有装备保护。");
    }
}
