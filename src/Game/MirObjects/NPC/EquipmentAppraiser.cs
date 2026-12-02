using S = ServerPackets;

namespace Server.MirObjects;

public static class EquipmentAppraiser
{
    public const string AllSelect = "[@APPRAISEALLSELECT]", AllConfirm = "[@APPRAISEALLCONFIRM]";
    private const string SelectPrefix = "[@APPRAISESELECT_", ConfirmPrefix = "[@APPRAISECONFIRM_", QuoteKey = "EquipmentAppraisalQuote";
    private sealed record Quote(ulong[] Items, byte[][] States, uint Cost, long Expires, bool All);

    public static bool TryCall(PlayerObject player, uint npc, string key)
    {
        var all = key is AllSelect or AllConfirm;
        var selecting = key == AllSelect || key.StartsWith(SelectPrefix, StringComparison.Ordinal);
        if (!all && !selecting && !key.StartsWith(ConfirmPrefix, StringComparison.Ordinal)) return false;
        ulong id = 0;
        if (!all && (!key.EndsWith(']') || !ulong.TryParse(key[(selecting ? SelectPrefix.Length : ConfirmPrefix.Length)..^1], out id))) return true;
        void Reply(bool success, string message) { if (!selecting) player.Enqueue(new S.EquipmentAppraisalResult { UniqueID = id, Success = success, Message = message }); }
        if (player.NPCObjectID != npc || player.NPCPage?.Key != EquipmentAppraisal.Page || player.Dead ||
            player.TradePartner != null || player.ItemRentalPartner != null || player.Fishing)
        { Reply(false, "当前状态不能鉴定，请重新与鉴定大师交谈。"); return true; }
        if (selecting)
        {
            var items = player.Info.Inventory.Where(item => Allowed(player, item) && (all || item.UniqueID == id)).ToArray();
            if (items.Length == 0) { Show(player, "背包中没有符合条件的待鉴定装备。"); return true; }
            var cost = items.Aggregate(0UL, (sum, item) => sum + EquipmentAppraisal.Price(item));
            if (cost > uint.MaxValue || items.Any(item => !CanIdentify(player, item, out _)))
            { Show(player, "装备属性或合计费用异常，本次未鉴定。"); return true; }
            player.NPCData[QuoteKey] = new Quote(items.Select(item => item.UniqueID).ToArray(), items.Select(State).ToArray(), (uint)cost,
                Server.MirEnvir.Envir.Main.Time + 30000, all);
            Page(player, [all ? $"确定鉴定背包内全部{items.Length}件装备？" : $"确定鉴定{items[0].Info.FriendlyName}？",
                $"合计费用：{cost:N0}金币。鉴定结果固定，每件仅可鉴定一次。",
                "确认后整批处理；装备或费用变动时不执行、不扣款。",
                all ? "<确认全部鉴定/@APPRAISEALLCONFIRM>" : $"<确认鉴定/@APPRAISECONFIRM_{id}>", "<取消/@APPRAISE>"]);
            return true;
        }
        if (!player.NPCData.Remove(QuoteKey, out var value) || value is not Quote quote || quote.All != all ||
            !all && (quote.Items.Length != 1 || quote.Items[0] != id) || quote.Expires < Server.MirEnvir.Envir.Main.Time)
        { Reply(false, "鉴定确认已失效。"); Show(player, "鉴定确认已失效，请重新放入装备。"); return true; }
        var targets = quote.Items.Select(itemId => player.Info.Inventory.FirstOrDefault(item => item?.UniqueID == itemId)).ToArray();
        if (targets.Where((item, index) => !CanIdentify(player, item, out _) || !State(item).SequenceEqual(quote.States[index])).Any() ||
            targets.Aggregate(0UL, (sum, item) => sum + EquipmentAppraisal.Price(item)) != quote.Cost)
        { Reply(false, "装备或价格已变化，本次未鉴定。"); Show(player, "装备或价格已变化，请重新确认；未扣款。"); return true; }
        if (player.Account.Gold < quote.Cost)
        { Reply(false, "金币不足，本次未鉴定。"); Show(player, "金币不足，本次未鉴定。"); return true; }
        // 原游戏线程先完整预检，再一次处理报价快照；不对后到背包的新装备追加扣款。
        foreach (var item in targets)
        { item.AddedStats.Add(EquipmentAppraisal.Bonuses(item)); item.Identified = true; player.Enqueue(new S.RefreshItem { Item = item }); }
        player.Account.Gold -= quote.Cost; player.Enqueue(new S.LoseGold { Gold = quote.Cost });
        var message = all ? $"全部鉴定完成：{targets.Length}件装备，花费{quote.Cost:N0}金币。" :
            $"鉴定成功：{targets[0].Info.FriendlyName} · {EquipmentAppraisal.Name(targets[0])}，花费{quote.Cost:N0}金币。";
        Reply(true, message); player.ReceiveChat(message, ChatType.System); Show(player, message);
        return true;
    }

    private static byte[] State(UserItem item)
    { using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) { item.Info.Save(writer); item.Save(writer); } return stream.ToArray(); }

    private static bool Allowed(PlayerObject player, UserItem item) => EquipmentAppraisal.Pending(item) && item.Count == 1 &&
        (item.SoulBoundId < 0 || item.SoulBoundId == player.Info.Index) && item.RentalInformation == null && item.SealedInfo == null &&
        (item.ExpireInfo == null || item.ExpireInfo.ExpiryDate > Server.MirEnvir.Envir.Main.Now);

    private static bool CanIdentify(PlayerObject player, UserItem item, out string error)
    {
        error = "装备已变动或不能鉴定。";
        if (!Allowed(player, item)) return false;
        if (!EquipmentAppraisal.CanIdentify(item))
        { error = "装备属性异常，未消耗物品或金币。"; return false; }
        error = ""; return true;
    }

    public static bool Identify(PlayerObject player, UserItem item, out string error)
    {
        if (!CanIdentify(player, item, out error)) return false;
        item.AddedStats.Add(EquipmentAppraisal.Bonuses(item)); item.Identified = true; return true;
    }

    public static void Show(PlayerObject player, string notice = "")
    {
        player.NPCData.Remove(QuoteKey);
        var lines = new List<string> { notice, "老夫玄鉴，专辨兵甲灵性。请将背包中的装备拖入鉴定框。", "已穿戴装备请先卸下；也可一次鉴定背包内全部符合条件的装备。" };
        lines.AddRange(player.Info.Inventory.Where(item => Allowed(player, item))
            .Select(item => $"<{item.Info.FriendlyName} · {EquipmentAppraisal.Price(item):N0}金币/@APPRAISESELECT_{item.UniqueID}>"));
        if (lines.Count == 3) lines.Add("背包中没有可鉴定的装备。");
        lines.Add("<刷新/@APPRAISE>"); lines.Add("<全部鉴定/@APPRAISEALLSELECT>"); lines.Add("<返回/@MAIN>"); Page(player, lines);
    }

    private static void Page(PlayerObject player, List<string> lines)
    {
        var page = new NPCPage(EquipmentAppraisal.Page);
        var buttons = lines.SelectMany(line => System.Text.RegularExpressions.Regex.Matches(line, @"<[^<>]+/(@[^<>/]+)>")
            .Select(match => "[" + match.Groups[1].Value.ToUpperInvariant() + "]")).ToList();
        var segment = new NPCSegment(page, lines, buttons, [], [], []);
        page.SegmentList.Add(segment); player.NPCPage = page;
        player.NPCSuccess.Clear(); player.NPCSuccess.Add(segment, true); player.NPCSpeech = lines;
        player.Enqueue(new S.NPCResponse { Page = lines });
    }
}
