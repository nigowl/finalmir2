using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyNpcGoods(S.NPCGoods goods)
    {
        stage = "grouped original goods, item icons and inline quest link";
        var panel = (Control)Client.FindChild("NpcDialog", true, false);
        var scroll = (ScrollContainer)Client.FindChild("NpcScroll", true, false);
        var rows = (VBoxContainer)Client.FindChild("NpcGoods", true, false);
        var groups = rows.GetChildren().OfType<Button>().ToArray();
        if (groups.Length != goods.List.GroupBy(item => (item.Info.Type, item.Info.FriendlyName)).Count() ||
            groups.Any(button => button.CustomMinimumSize.Y != 30 || button.GetThemeFontSize("font_size") != ClientUi.Body ||
                button.GetThemeColor("font_color") != Colors.White || button.GetThemeColor("font_hover_color") != new Color(NpcDialoguePresentation.Accent) ||
                button.GetThemeColor("font_pressed_color") != new Color(NpcDialoguePresentation.Accent)) ||
            panel.GetChildren().OfType<Button>().Any(button => button.Text is "返回" or "任务") ||
            !panel.ClipContents || scroll.GetRect().End.Y > 190 || scroll.GetRect().End.X > 428)
            throw new Exception("商品分组密度、对白字号、移除底部任务/返回按钮或内容裁剪不正确。");
        var entries = rows.FindChildren("GoodsItem", "Button", true, false).OfType<Button>().ToArray();
        if (entries.Length == 0 || entries.Any(button => button.CustomMinimumSize.Y != 30 || button.GetThemeFontSize("font_size") != ClientUi.Body) ||
            rows.GetThemeConstant("separation") != 0)
            throw new Exception("商品行没有采用紧凑高度、统一正文字号和分组间距。");
        groups[0].ButtonPressed = true;
        var first = rows.FindChildren("GoodsItem", "Button", true, false).OfType<ShopItemButton>().First();
        await Until(() => first.ItemIcon != null);
        if (new[] { "normal", "hover", "pressed" }.Any(state => first.GetThemeStylebox(state).ContentMarginLeft != first.TextInset) ||
            first.GetThemeColor("font_color") != Colors.White ||
            first.GetThemeColor("font_hover_color") != new Color(NpcDialoguePresentation.Accent))
            throw new Exception("商品图标内边距或对白统一文字颜色错误。");
        await Screenshot("npc-grouped-goods");
        var longDetail = string.Concat(Enumerable.Repeat("普通说明", 24));
        WindowCall("RenderNpc", new List<string> { "普通问候。", "<查看 商店/@BUYSELL>", "<卖出 物品/@SELL>",
            "<了解 {比奇令牌/Yellow}/@HELP>", $"<查看 {longDetail}/@HELP>" });
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var samples = Client.FindChild("NpcText", true, false).FindChildren("NpcDialogueChoice", "HBoxContainer", true, false).OfType<HBoxContainer>().ToArray();
        if (samples.Length != 4 || samples[0].GetNode<RichTextLabel>("NpcLinkDetail").Text != "商店" ||
            samples[1].GetNode<RichTextLabel>("NpcLinkDetail").Text != "物品" ||
            !samples[2].GetNode<RichTextLabel>("NpcLinkDetail").Text.Contains("[color=#e9c76f]比奇令牌[/color]") ||
            samples[3].GetNode<RichTextLabel>("NpcLinkDetail").Size.Y <= 17 || samples[3].Size.X > 391)
            throw new Exception("普通说明/关键物品颜色或长说明右侧换行错误。");
        foreach (var sample in samples)
            if (Math.Abs(sample.GetNode<RichTextLabel>("NpcLinkDetail").Position.X - sample.GetChild<Control>(0).GetRect().End.X - 6) > .5f)
                throw new Exception("长短操作与说明之间的间隔不一致。");
        await Screenshot("npc-text-columns");
        WindowCall("RenderNpc", new List<string> {
            "选择目的地。", "<边境村/@CITY0> <比奇城/@CITY1> <沃玛营地/@CITY2> <毒蛇山谷/@CITY3> <盟重土城/@CITY4> <石桥山谷/@CITY5> <般若岛/@CITY6> <雪原山谷/@CITY7> <奇隆城/@CITY8> <昔日比奇/@CITY9> <荒原/@CITY10> <道馆/@CITY11>",
            "<天然洞穴·2,000/@FIELD0> <半兽人古墓·2,000/@FIELD1> <比奇废弃矿洞·5,000/@FIELD2>" });
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var flows = Client.FindChild("NpcText", true, false).GetChildren().OfType<HFlowContainer>().ToArray();
        var cities = flows[0].FindChildren("*", "LinkButton", true, false).Cast<LinkButton>().ToArray();
        var fees = flows[1].FindChildren("NpcLinkDetail", "RichTextLabel", true, false).Cast<RichTextLabel>().ToArray();
        if (cities.Length != 12 || cities.Select(button => button.GlobalPosition.Y).Distinct().Count() < 2 ||
            flows.Any(flow => flow.GetGlobalRect().End.X > scroll.GetGlobalRect().End.X) ||
            fees.Length != 3 || fees.Any(label => !label.Text.StartsWith("[color=#e9c76f]")))
            throw new Exception("多链接传送菜单未自动换行、越界或费用未单独高亮。");
        await Screenshot("npc-travel-text-layout");
        await ClickSelectionControl((LinkButton)Client.FindChild("NpcQuestLink", true, false));
        var questRows = Client.FindChild("QuestRows", true, false).GetChildren().OfType<Button>().ToArray();
        var outlines = (SelectionOutlineOverlay)Client.FindChild("ClientSelectionOutlines", true, false);
        if (questRows.Length == 0 || questRows.Any(button => !button.HasMeta("text_link") || outlines.HasDashedSelection(button)))
            throw new Exception("任务文字链接仍使用边框选中反馈。");
        await MoveMouse(questRows[0].GetGlobalRect().GetCenter()); await Screenshot("npc-quest-text-underline");
        WindowCall("CloseQuests");
        packets.RemoveAll(packet => packet is S.NPCResponse);
        Client.Send(new C.CallNPC { ObjectID = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name == "Native Shop").Id, Key = "[@MAIN]" });
        await Packet<S.NPCResponse>();
        var link = (LinkButton)Client.FindChild("NpcQuestLink", true, false);
        var content = (VBoxContainer)Client.FindChild("NpcText", true, false);
        var npcText = content.FindChildren("NpcDialogueText", "RichTextLabel", true, false).OfType<RichTextLabel>().ToArray();
        var spacer = content.GetNode<Control>("NpcQuestSpacer");
        var questRow = link.GetParent<Control>();
        if (link.Text != "查看" || link.Underline != LinkButton.UnderlineMode.OnHover || questRow.Name != "NpcQuestRow" || questRow.GetParent() != content ||
            questRow.GetNode<RichTextLabel>("NpcLinkDetail").Text != "任务" ||
            !spacer.Visible || spacer.GetIndex() != questRow.GetIndex() - 1 ||
            content.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().Any(button => button.Text == "关闭") ||
            npcText.Any(label => label.Text.Contains("/KHAKI}") || label.Text.Contains("-----")) ||
            !npcText.Any(label => label.Text.Contains("[color=#") && label.Text.Contains("KHAKI") == false))
            throw new Exception("NPC 正文的颜色/高亮、任务分组或关闭链接规范错误。");
        await Screenshot("npc-inline-quest");
        var shopLink = content.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>()
            .FirstOrDefault(button => button.GetMeta("npc_caption", "").AsString().StartsWith("买入 ") || button.Text == "购买") ?? throw new Exception("NPC对白缺少商店入口。");
        var detail = shopLink.GetParent().GetNodeOrNull<RichTextLabel>("NpcLinkDetail");
        if (shopLink.Text == "买入" && (string.IsNullOrWhiteSpace(detail?.Text) || detail.Text == "商店" || detail.GetThemeColor("default_color") != Colors.White))
            throw new Exception("商店说明未分列或非关键信息没有使用正文白字。");
        if (detail != null && (Math.Abs(detail.GetGlobalRect().Position.X - shopLink.GetGlobalRect().End.X - 6) > .5f ||
            shopLink.Size.X > shopLink.GetThemeFont("font").GetStringSize(shopLink.Text, fontSize: ClientUi.Body).X + 1))
            throw new Exception("操作和旁边说明没有保留6px紧凑间距，或透明点击区域撑大间隔。");
        await MoveMouse(new Vector2(680, 400));
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var normal = SelectionPixels(shopLink);
        await MoveMouse(shopLink.GetGlobalRect().GetCenter());
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var hover = SelectionPixels(shopLink);
        var scale = hover.GetWidth() / shopLink.Size.X;
        var textWidth = shopLink.GetThemeFont("font").GetStringSize(shopLink.Text, fontSize: ClientUi.Body).X;
        var changed = 0;
        for (var y = 0; y < hover.GetHeight(); y++)
        for (var x = 0; x < hover.GetWidth(); x++)
        {
            if (normal.GetPixel(x, y) == hover.GetPixel(x, y)) continue;
            changed++;
            if (x > (textWidth + 5) * scale) throw new Exception("对白文字链接悬停仍绘制边框或改变空白底色。");
        }
        if (changed == 0 || !shopLink.IsHovered() || shopLink.Underline != LinkButton.UnderlineMode.OnHover)
            throw new Exception("对白文字链接没有实际悬停反馈。");
        await Screenshot("npc-link-underline");
        await ClickSelectionControl(shopLink); await Packet<S.NPCGoods>();
        GD.Print("PASS native NPC goods: deduplicated expandable groups, real item icons, fixed hover inset, clipped scroll and inline task link; no back/footer actions.");
    }

    private async Task VerifyNpcRepair()
    {
        stage = "visible repair slot and inventory-only original repair protocol";
        var npc = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant);
        packets.RemoveAll(packet => packet is S.NPCResponse or S.NPCRepair or S.RepairItem or S.ItemRepaired or S.RemoveItem);
        Client.SelectTarget(npc.Id); await Packet<S.NPCResponse>();
        Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@REPAIR]" }); await Packet<S.NPCRepair>();
        var panel = (Control)Client.FindChild("ItemServiceWindow", true, false);
        var cell = (Button)Client.FindChild("RepairCell", true, false);
        var confirm = panel.FindChildren("*", "Button", true, false).Cast<Button>().Single(button => button.Text == "装备修理");
        if (!panel.IsVisibleInTree() || !confirm.Disabled) throw new Exception("Repair did not reveal an empty placement slot and disabled submit button.");
        var item = State.User!.Equipment.FirstOrDefault(item => item?.Info != null && item.CurrentDura < item.MaxDura && item.MaxDura > 0)
            ?? throw new Exception("The isolated danger monster did not damage any equipment for repair testing.");
        var index = Array.IndexOf(State.User.Equipment, item);
        using var equipment = new InputEventKey { PhysicalKeycode = Key.C, Pressed = true }; Client._UnhandledInput(equipment);
        var equipmentPanel = Client.FindChild("PlayerAttributes", true, false).GetParent<Control>();
        var origin = new Vector2[] { new(123,7),new(163,7),new(203,7),new(203,134),new(203,98),new(8,170),new(203,170),new(8,206),new(203,206),new(8,242),new(48,242),new(88,242),new(128,242),new(203,62) }[index] + new Vector2(8,90);
        equipmentPanel.FindChildren("*", "Button", true, false).Cast<Button>().Single(button => button.Position == origin).EmitSignal(BaseButton.SignalName.Pressed);
        if (!(await Packet<S.RemoveItem>()).Success || State.User.Equipment[index] != null || packets.OfType<S.RepairItem>().Any())
            throw new Exception("Repair mode bypassed inventory unequip or sent an invalid equipped-item repair.");
        Client._UnhandledInput(equipment);
        var slot = Array.FindIndex(State.User.Inventory, value => value?.UniqueID == item.UniqueID);
        var source = await VisibleBagCell(slot);
        await MoveMouse(source.GetGlobalRect().GetCenter()); MouseButtonAt(source.GetGlobalRect().GetCenter(), true);
        await MoveMouse(cell.GetGlobalRect().GetCenter(), true); MouseButtonAt(cell.GetGlobalRect().GetCenter(), false);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (confirm.Disabled || cell.Icon == null) throw new Exception("Dragging the backpack item did not populate the repair slot and price.");
        await Screenshot("npc-repair");
        var gold = State.User.Gold; var durability = item.CurrentDura;
        confirm.EmitSignal(BaseButton.SignalName.Pressed);
        var approval = (ConfirmationDialog)Client.FindChild("ItemServiceConfirmation", true, false); await Until(() => approval.Visible);
        await ClickSelectionControl(approval.GetOkButton());
        var repaired = await Packet<S.ItemRepaired>();
        if (repaired.UniqueID != item.UniqueID || item.CurrentDura != item.MaxDura || item.CurrentDura < durability || State.User.Gold > gold)
            throw new Exception("Repair failed to apply server durability/gold results.");
        packets.RemoveAll(packet => packet is S.NPCResponse);
        Client.Send(new C.CallNPC { ObjectID = npc.Id, Key = "[@MAIN]" }); await Packet<S.NPCResponse>();
        Client.UseItem(item.UniqueID); if (!(await Packet<S.EquipItem>()).Success) throw new Exception("Repaired equipment failed to re-equip.");
        using var close = new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true }; Client._UnhandledInput(close);
        using var inventory = new InputEventKey { PhysicalKeycode = Key.I, Pressed = true }; Client._UnhandledInput(inventory);
        GD.Print("PASS native repair: visible placement/price, original unequip then drag, acknowledged inventory repair, authoritative durability/gold and re-equip.");
    }
}
