using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyListPolish()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-quest-progression.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("列表检查只能使用隔离任务版本。");
        stage = "bounty list login";
        await Until(() => Client.HandshakeReady); Client.Login(Argument("--list-account"), "Native123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single().Index });
        await Until(() => State.User != null && State.BountyBoard != null && !Client.World.Loading);
        var assets = WindowAssets(); WindowField<ClientPreferences>("preferences").CrtFilter = false;
        var quest = State.QuestDefinitions.Values.First(info => TownBounty.Is(info.Group));
        Client.OpenQuestJournal(quest.NPCIndex);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (State.BountyBoard!.Offers.Length != 10 || WindowField<VBoxContainer>("questRows").GetChildCount() < 10)
            throw new Exception("原生榜单没有保留10张悬赏。");
        if (State.BountyBoard.ActiveQuest != 0 && !WindowField<RichTextLabel>("questDescription").Text.Contains("截止"))
            throw new Exception("已接悬赏未显示固定交付期限。");
        await Screenshot("bounty-board-ten-offers"); WindowCall("CloseQuests");
        stage = "fixed NPC icon frames and trailing expansion symbols";
        var samples = State.Items.Values.Where(info => info.Image > 0).DistinctBy(info => info.Image).Take(6)
            .Select((info, i) => new UserItem(info) { UniqueID = (ulong)(900000 + i), Count = 1, CurrentDura = info.Durability, MaxDura = info.Durability }).ToList();
        if (samples.Count < 4) throw new Exception("隔离角色缺少商品图标元数据。");
        Client.RenderGoods(new S.NPCGoods { List = samples.Concat(samples.Select(sample => sample.Clone())).ToList(), Rate = 1, Type = PanelType.Buy });
        var goods = WindowField<VBoxContainer>("npcGoods");
        foreach (var group in goods.GetChildren().OfType<ShopItemButton>()) group.ButtonPressed = true;
        await Until(() => goods.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().All(button => button.ItemIcon != null));
        void CheckRows(IEnumerable<ShopItemButton> rows)
        {
            foreach (var button in rows)
                if (button.Size.Y < 28 || button.GetThemeStylebox("normal").ContentMarginLeft != button.TextInset ||
                    button.GetThemeStylebox("normal").ContentMarginRight != 4 || button.Icon != null)
                    throw new Exception("商品图标仍参与原按钮排版或固定图标框越界。");
        }
        CheckRows(goods.FindChildren("*", "Button", true, false).OfType<ShopItemButton>());
        if (goods.GetChildren().OfType<ShopItemButton>().Any(button => !button.Expandable || button.DisclosureRect.Position.X <= button.IconFrame.End.X)) throw new Exception("NPC展开符号未放到图标后。");
        await Screenshot("npc-fixed-icon-frames"); WindowField<Control>("npc").Hide();
        stage = "fixed public shop icon frames";
        WindowCall("TogglePublicShop");
        await Until(() => WindowField<VBoxContainer>("publicShopRows").GetChildCount() > 0);
        var shop = WindowField<VBoxContainer>("publicShopRows");
        foreach (var group in shop.GetChildren().OfType<ShopItemButton>().Take(3)) group.ButtonPressed = true;
        await Until(() => shop.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().Where(button => button.IsVisibleInTree()).All(button => button.ItemIcon != null));
        CheckRows(shop.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().Where(button => button.IsVisibleInTree()));
        await Screenshot("public-shop-fixed-icon-frames"); WindowCall("ClosePublicShop");
        if (WindowAssets() != assets) throw new Exception("只读列表检查改变了个人资产。");
        GD.Print("PASS native list polish: 10 bounty cards/deadline, fixed NPC/public shop icon frames, trailing expansion and unchanged assets.");
        await Client.Quit();
    }
}
