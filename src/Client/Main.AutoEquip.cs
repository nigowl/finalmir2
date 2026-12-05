using Crystal.Native;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private ConfirmationDialog autoEquipDialog = null!;
    private readonly HashSet<ulong> autoEquipDismissed = new(), autoEquipHeroDismissed = new();
    private bool autoEquipForHero;
    private int autoEquipHeroIndex;
    private uint autoEquipHeroObject;
    private ulong autoEquipItem;
    private int autoEquipSlot;
    private uint autoEquipCharacter;
    private long autoEquipDeadline, nextEquipScan;
    private bool AutoEquipBusy => autoEquipItem != 0;

    private void BuildAutoEquip()
    {
        autoEquipDialog = new ConfirmationDialog { Name = "AutoEquipConfirmation", Title = "发现更好的装备", MinSize = new Vector2I(380, 190) };
        game.AddChild(autoEquipDialog);
        autoEquipDialog.GetLabel().AutowrapMode = TextServer.AutowrapMode.WordSmart;
        autoEquipDialog.GetLabel().CustomMinimumSize = new Vector2(344, 100);
        autoEquipDialog.GetCancelButton().Text = "取消";
        autoEquipDialog.Confirmed += ConfirmAutoEquip;
        autoEquipDialog.Canceled += () => CancelAutoEquip(true);
        autoEquipDialog.CloseRequested += () => CancelAutoEquip(true);
    }

    private bool AutoEquipBlocked => !HandshakeReady || World.Loading || State.User == null || State.Me?.Dead != false || State.Trading ||
        InventoryTransferPending || inventoryOrganizer.Pending != null || ActiveItemServiceRequest != null ||
        ItemServiceOpen || appraisalPending != null || selectingAppraisalScroll != 0 || recyclePending != null || heroItemPending != null ||
        SkillPreparationBusy || automation.PendingItem != 0 || pendingDrop != 0 || draggedItem != 0 || publicPurchases.Pending || npcTransactionPending ||
        autoEquipForHero && (State.StorageActive || GuildStorageOpen || shopMode != null);

    private bool AutoEquipIdentityMatches => State.User?.RealId == autoEquipCharacter && (!autoEquipForHero ||
        State.ActiveHero?.Index == autoEquipHeroIndex && State.Hero?.ObjectID == autoEquipHeroObject);

    private void ProcessAutoEquip(long now)
    {
        if (!preferences.AutoEquip || scene != "game") { CancelAutoEquip(false); return; }
        if (autoEquipItem != 0)
        {
            var item = State.User?.Inventory.FirstOrDefault(item => item?.UniqueID == autoEquipItem);
            if (!AutoEquipIdentityMatches || State.Me?.Dead != false || item == null || !ClientAutoEquip.IsUpgrade(State, item, autoEquipSlot, autoEquipForHero))
            { CancelAutoEquip(false); return; }
            var seconds = Math.Max(0, (autoEquipDeadline - now + 999) / 1000);
            autoEquipDialog.GetOkButton().Text = seconds > 0 ? $"穿戴（{seconds}秒）" : AutoEquipBlocked ? "等待物品回执…" : "穿戴";
            autoEquipDialog.GetOkButton().Disabled = AutoEquipBlocked;
            if (seconds == 0 && !AutoEquipBlocked) ConfirmAutoEquip();
            return;
        }
        if (AutoEquipBlocked || now < nextEquipScan) return;
        nextEquipScan = now + 500;
        if (FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>().Any(dialog => dialog.Visible)) return;
        autoEquipDismissed.IntersectWith(State.User!.Inventory.Where(item => item != null).Select(item => item.UniqueID));
        autoEquipHeroDismissed.IntersectWith(State.User.Inventory.Where(item => item != null).Select(item => item.UniqueID));
        var candidate = ClientAutoEquip.Next(State, autoEquipDismissed);
        autoEquipForHero = false;
        if (candidate == null && !State.StorageActive && !GuildStorageOpen && shopMode == null)
        { candidate = ClientAutoEquip.Next(State, autoEquipHeroDismissed, hero: true); autoEquipForHero = candidate != null; }
        if (candidate is not { } next) return;
        autoEquipItem = next.Item.UniqueID; autoEquipSlot = next.Slot; autoEquipCharacter = State.User.RealId; autoEquipDeadline = now + 5000;
        autoEquipHeroIndex = State.ActiveHero?.Index ?? 0; autoEquipHeroObject = State.Hero?.ObjectID ?? 0;
        var subject = autoEquipForHero ? State.Hero! : State.User;
        var worn = subject.Equipment.ElementAtOrDefault(next.Slot);
        IEnumerable<string> changes = worn == null ? ItemPresentation.Stats(next.Item) : ItemPresentation.Comparison(next.Item, worn).Select(line => line.text);
        autoEquipDialog.DialogText = $"{(autoEquipForHero ? "英雄" : "角色")}「{subject.Name}」发现更好的「{next.Item.Info.FriendlyName}」。\n" +
             $"{subject.Class.ToLocalizedString()}评分：{EquipmentScoring.Value(worn, subject.Class):0.##} → {EquipmentScoring.Value(next.Item, subject.Class):0.##}\n" + string.Join("\n", changes.Take(5)) + "\n确认后穿戴，替下的装备放回背包。\n5秒后自动确认；取消后本次登录不再向此对象提示该件。";
        autoEquipDialog.GetOkButton().Disabled = false; autoEquipDialog.GetOkButton().Text = "穿戴（5秒）";
        autoEquipDialog.PopupCentered();
    }

    private void ConfirmAutoEquip()
    {
        var id = autoEquipItem; var slot = autoEquipSlot; var forHero = autoEquipForHero;
        var item = State.User?.Inventory.FirstOrDefault(item => item?.UniqueID == id);
        if (id == 0 || !preferences.AutoEquip || AutoEquipBlocked || !AutoEquipIdentityMatches || item == null ||
            !ClientAutoEquip.IsUpgrade(State, item, slot, forHero)) { CancelAutoEquip(false); return; }
        CancelAutoEquip(true);
        SendSubjectItem(new C.EquipItem { Grid = forHero ? MirGridType.HeroInventory : MirGridType.Inventory, UniqueID = id, To = slot }, forHero);
    }

    private void CancelAutoEquip(bool dismissed)
    {
        if (dismissed && autoEquipItem != 0) (autoEquipForHero ? autoEquipHeroDismissed : autoEquipDismissed).Add(autoEquipItem);
        autoEquipItem = 0; autoEquipForHero = false; autoEquipDialog?.Hide();
    }

    private void AutoEquipPacket(Packet packet)
    {
        if (packet is S.HeroInformation) return;
        if (packet is S.ChangeHero || packet is S.ManageHeroes && State.ActiveHero?.Index != autoEquipHeroIndex)
        {
            if (autoEquipForHero) CancelAutoEquip(false);
            autoEquipHeroDismissed.Clear();
        }
        if (packet is S.UserInformation or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin)
        { CancelAutoEquip(false); autoEquipDismissed.Clear(); autoEquipHeroDismissed.Clear(); }
        else if (packet is S.MapChanged or S.Death) CancelAutoEquip(false);
    }
}
