using System.Text.Json;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyNpcCommerce()
    {
        await EnterUiFixture("TradeRight", "TradeRight");
        stage = "原TCP制造、寄售及资产回执";
        var record = Argument("--commerce-record");
        string Snapshot() => JsonSerializer.Serialize(new { State.User!.Gold,
            Items = State.User.Inventory.Concat(State.User.QuestInventory).Select(item => item == null ? "-" : $"{item.UniqueID}:{item.ItemIndex}:{item.Count}:{item.CurrentDura}") });
        if (OS.GetCmdlineUserArgs().Contains("--verify-commerce-saved"))
        {
            if (Snapshot() != File.ReadAllText(record)) throw new Exception("制作/寄售资产在正常重启后未完整保留。");
            GD.Print("PASS native commerce saved: exact IDs/counts/durability/materials/gold after server restart."); await Client.Quit(); return;
        }
        var npc = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant);
        packets.Clear(); Client.SelectTarget(npc.Id); await Packet<S.NPCResponse>();
        Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@CRAFT]" }); var goods = await Packet<S.NPCGoods>();
        if (goods.Type != PanelType.Craft || goods.List.Count != 2 || State.Recipes.Count < 2) throw new Exception("原配方或制造列表未送达。");
        var made = goods.List.Single(item => item.Info.Name == "制作回归成品");
        var failed = goods.List.Single(item => item.Info.Name == "制作回归失败品");
        var dialog = WindowField<ConfirmationDialog>("npcTransaction"); var quantity = WindowField<SpinBox>("npcTransactionCount");
        void SelectRecipe(UserItem item)
        {
            var rows = (VBoxContainer)Client.FindChild("NpcGoods", true, false);
            rows.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().Single(button => button.Text.StartsWith(item.Info.FriendlyName, StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            if (!dialog.Visible || !WindowField<Label>("npcTransactionText").Text.Contains("37") || dialog.GetOkButton().Text != "制作") throw new Exception("制造确认仍显示购买价格或按钮。");
        }
        SelectRecipe(made); var original = Snapshot(); dialog.EmitSignal(ConfirmationDialog.SignalName.Canceled); dialog.Hide();
        if (Snapshot() != original) throw new Exception("取消制作改变资产。");
        var gold = State.User!.Gold; SelectRecipe(made); quantity.Value = 2;
        dialog.FindChildren("CraftSlot*", "CheckBox", true, false).OfType<CheckBox>().Single().ButtonPressed = true;
        packets.Clear(); dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); dialog.Hide();
        if (!(await Packet<S.CraftItem>()).Success || State.User.Gold != gold - 74 || State.User.QuestInventory.Where(item => item != null).Sum(item => item.Count) != 8 ||
            State.User.Inventory.Single(item => item?.Info.Type == ItemType.Weapon).CurrentDura != 8000 || State.User.Inventory.Where(item => item?.ItemIndex == made.ItemIndex).Sum(item => item.Count) != 5)
            throw new Exception("制作未按原配方消耗或重复提交。");
        gold = State.User.Gold; SelectRecipe(failed);
        dialog.FindChildren("CraftSlot*", "CheckBox", true, false).OfType<CheckBox>().Single().ButtonPressed = true;
        packets.Clear(); dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); dialog.Hide();
        if (!(await Packet<S.CraftItem>()).Success || State.User.Gold != gold - 37 || State.User.Inventory.Any(item => item?.ItemIndex == failed.ItemIndex) ||
            State.User.QuestInventory.Where(item => item != null).Sum(item => item.Count) != 6) throw new Exception("随机失败语义错误。");
        await CombatScreenshot("craft-original-receipt");
        packets.Clear(); Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@MAIN]" }); await Packet<S.NPCResponse>();
        var link = Client.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().Single(button => button.HasMeta("npc_caption") && button.GetMeta("npc_caption").AsString() == "寄售物品");
        packets.Clear(); link.EmitSignal(BaseButton.SignalName.Pressed); await Packet<S.NPCMarket>();
        var confirmation = WindowField<ConfirmationDialog>("marketConfirmation");
        if (!confirmation.Visible) throw new Exception("寄售入口没有沿实际MARKET链接打开上架确认。");
        original = Snapshot(); confirmation.EmitSignal(ConfirmationDialog.SignalName.Canceled); confirmation.Hide();
        if (Snapshot() != original) throw new Exception("取消寄售改变资产。");
        WindowField<Control>("market").GetChildren().OfType<Button>().Single(button => button.Text == "上架物品").EmitSignal(BaseButton.SignalName.Pressed);
        var choice = WindowField<OptionButton>("marketItemChoice");
        choice.Select(Enumerable.Range(0, choice.ItemCount).Single(index => choice.GetItemText(index).Contains(made.Info.FriendlyName, StringComparison.Ordinal)));
        WindowField<SpinBox>("marketPrice").Value = 8000;
        var listed = State.User.Inventory.Single(item => item?.ItemIndex == made.ItemIndex); gold = State.User.Gold;
        packets.Clear(); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.Hide();
        if (!(await Packet<S.ConsignItem>()).Success) throw new Exception("原寄售上架拒绝。");
        await Until(() => State.User.Gold == gold - Globals.ConsignmentCost);
        if (State.User.Inventory.Any(item => item?.UniqueID == listed.UniqueID)) throw new Exception("整叠上架后仍保留旧物品。");
        await Packet<S.NPCMarket>(); await MarketDelay(); packets.Clear(); WindowField<CheckBox>("marketMine").ButtonPressed = true;
        if (!(await Packet<S.NPCMarket>()).UserMode) throw new Exception("我的寄售没有按原协议查询。");
        Button MarketAction(string text) => WindowField<VBoxContainer>("marketRows").FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == text);
        MarketAction("取消 / 取回").EmitSignal(BaseButton.SignalName.Pressed);
        packets.Clear(); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.Hide(); await Packet<S.GainedItem>();
        await Until(() => State.User.Inventory.Any(item => item?.UniqueID == listed.UniqueID)); await Packet<S.NPCMarket>();
        if (State.User.Gold != gold - Globals.ConsignmentCost) throw new Exception("取回退还了不应退的手续费。");
        MarketAction("领取售款").EmitSignal(BaseButton.SignalName.Pressed); gold = State.User.Gold;
        packets.Clear(); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.Hide(); await Packet<S.MarketSuccess>();
        if (State.User.Gold != gold + 5700) throw new Exception("原售款佣金或金币回执错误。"); await Packet<S.NPCMarket>();
        await MarketDelay(); packets.Clear(); WindowField<CheckBox>("marketMine").ButtonPressed = false; var market = await Packet<S.NPCMarket>();
        if (market.Pages != 2 || market.Listings.Count != 10) throw new Exception("原市场分页夹具未命中。");
        await MarketDelay(); packets.Clear(); WindowField<Button>("marketNext").EmitSignal(BaseButton.SignalName.Pressed);
        if ((await Packet<S.NPCMarketPage>()).Listings.Count != 3) throw new Exception("寄售后页未加载。");
        WindowField<Button>("marketPrevious").EmitSignal(BaseButton.SignalName.Pressed);
        if (!WindowField<Label>("marketPageLabel").Text.StartsWith("第 1")) throw new Exception("寄售上一页未使用缓存。");
        var buy = WindowField<VBoxContainer>("marketRows").FindChildren("*", "Button", true, false).OfType<Button>().First(button => button.Text == "购买");
        original = Snapshot(); buy.EmitSignal(BaseButton.SignalName.Pressed); confirmation.EmitSignal(ConfirmationDialog.SignalName.Canceled); confirmation.Hide();
        if (Snapshot() != original) throw new Exception("取消寄售购买改变资产。");
        gold = State.User.Gold; buy.EmitSignal(BaseButton.SignalName.Pressed); packets.Clear(); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.EmitSignal(ConfirmationDialog.SignalName.Confirmed); confirmation.Hide();
        await Packet<S.MarketSuccess>(); if (State.User.Gold != gold - market.Listings[0].Price) throw new Exception("寄售购买价格或重复保护错误。");
        await CombatScreenshot("market-original-receipt");
        var snapshot = Snapshot(); packets.Clear(); Client.Send(new C.LogOut()); await Packet<S.LogOutSuccess>(); await MarketDelay();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index }); await Until(() => State.User != null && !Client.World.Loading);
        if (Snapshot() != snapshot || !State.Recipes.ContainsKey(made.UniqueID)) throw new Exception("重进角色丢失资产或原配方。");
        File.WriteAllText(record, snapshot);
        GD.Print("PASS native commerce: correct craft request/cost/tools/materials, canceled/duplicate attempts, random failure, legal consign entry, whole-stack receipt, cached pages, buy/getback/commission and relog.");
        await Client.Quit();
    }

    private async Task MarketDelay() => await ToSignal(GetTree().CreateTimer(.7), SceneTreeTimer.SignalName.Timeout);
}
