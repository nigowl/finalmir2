using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyRecycleAndHeroEquipment()
    {
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var options = new ClientPreferences { SmartBattle = false, AutoRoam = false };
        var before = ServiceAssets();
        WindowCall("StopAutoBattle"); ClosePolishWindows(); WindowCall("PersistSettings", options);
        try
        {
            await VerifyEquipmentRecycleSettings();
            stage = "explicit item quality protection and pending settings";
            var high = State.User!.Inventory.FirstOrDefault(item => item?.Identified == true && item.EquipmentQuality > EquipmentGrade.Normal &&
                ItemRecycling.Rejection(item, true, null).Length == 0) ?? throw new Exception("隔离夹具缺少可用于品质保护检查的已鉴定高品质装备。");
            options.AutoSell = true; options.RecycleEquipmentQualityProtection = false; options.RecycleEquipmentProtectAboveQuality = EquipmentGrade.Normal;
            options.ItemRules[ItemNames.RuleKey(high.Info.Name)] = ItemActions.Recycle;
            WindowCall("PersistSettings", options); WindowCall("OpenSettings"); WindowField<TabContainer>("settingsTabs").CurrentTab = 5;
            ((CheckBox)Client.FindChild("RecycleEquipmentQualityProtection", true, false)).ButtonPressed = true;
            SetWindowField("nextRecycleScan", 0L); WindowCall("ProcessAutoRecycle", Environment.TickCount64);
            if (WindowField<Packet?>("recyclePending") != null) throw new Exception("品质保护尚在保存时仍使用旧规则发送回收。");
            await Until(() => WindowField<ClientPreferences>("preferences").RecycleEquipmentQualityProtection);
            await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
            if (ClientAutoSell.Allowed(State, WindowField<ClientPreferences>("preferences"), high) || ServiceAssets() != before)
                throw new Exception("指定物品名单覆盖了品质保护或改变资产。");
            options.AutoSell = false; options.RecycleEquipmentQualityProtection = true; WindowCall("PersistSettings", options); WindowCall("CloseSettings");
            packets.RemoveAll(packet => packet is S.RecycleItemResult);
            var requestId = WindowField<int>("recycleSequence") + 1; SetWindowField("recycleSequence", requestId);
            Client.Send(new C.RecycleItem { RequestId = requestId, UniqueID = high.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Fine });
            var refused = await Packet<S.RecycleItemResult>();
            if (refused.Success || !refused.Message.Contains("品质") || ServiceAssets() != before)
                throw new Exception("原TCP服务端未拒绝超过品质门槛的装备或拒绝改变了资产。");
            GD.Print("PASS native recycle protection: explicit item rule cannot override quality, pending settings prevent stale requests, actual TCP rejection preserves identities and gold.");

            stage = "inventory and character icons survive continuous refresh";
            WindowCall("ShowEquipmentPage", 0); WindowField<Control>("inventory").Show();
            await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
            var icons = WindowField<List<(Button button, UserItem item)>>("icons").Where(pair => pair.button.IsVisibleInTree() &&
                Client.Assets.Sprite("Items", pair.item.Info.Image) != null).ToArray();
            if (icons.Length < 3) throw new Exception("没有足够真实已缓存图标验证连续刷新。");
            for (var frame = 0; frame < 60; frame++)
            {
                State.InventoryRevision++;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                foreach (var (button, item) in icons)
                {
                    var texture = button is OriginalItemButton { SlotAssets: not null } slot ? slot.SlotIcon : button.Icon;
                    if (texture == null || texture != Client.Assets.Sprite("Items", item.Info.Image)!.Texture)
                        throw new Exception($"第{frame}帧库存刷新后出现空白或错误图标：{button.Name}。");
                }
            }
            await Screenshot("inventory-character-no-blank-refresh"); ClosePolishWindows();
            GD.Print("PASS native UI refresh: 60 consecutive inventory revisions preserve every visible cached bag/character item icon before drawing.");

            foreach (var hero in new[] { false, true })
            {
                stage = hero ? "hero confirmed automatic equipment" : "player confirmed automatic equipment";
                var candidate = ClientAutoEquip.Next(State, new HashSet<ulong>(), hero) ?? throw new Exception($"隔离夹具缺少{(hero ? "英雄" : "人物")}可升级装备，英雄状态={State.HeroState}。");
                var sourceSlot = Array.FindIndex(State.User.Inventory, item => item?.UniqueID == candidate.Item.UniqueID);
                var subject = hero ? State.Hero! : State.User;
                var worn = subject.Equipment[candidate.Slot]?.UniqueID ?? 0;
                var grid = hero ? MirGridType.HeroInventory : MirGridType.Inventory;
                var actorName = subject.Name;
                void LimitCandidate()
                {
                    foreach (var forHero in new[] { false, true })
                    {
                        var excluded = WindowField<HashSet<ulong>>(forHero ? "autoEquipHeroDismissed" : "autoEquipDismissed"); excluded.Clear();
                        excluded.UnionWith(State.User.Inventory.Where(item => item != null && (forHero != hero || item.UniqueID != candidate.Item.UniqueID)).Select(item => item.UniqueID));
                    }
                }
                options.AutoEquip = true; WindowCall("PersistSettings", options); LimitCandidate();
                var dialog = WindowField<ConfirmationDialog>("autoEquipDialog"); await Until(() => dialog.Visible);
                if (!dialog.DialogText.Contains((hero ? "英雄" : "角色") + "「" + actorName + "」") || WindowField<bool>("autoEquipForHero") != hero)
                    throw new Exception("穿戴提示对象或英雄身份不正确。");
                await VerifyDialogSections(dialog, hero ? "hero-auto-equip-countdown" : "player-auto-equip-countdown");
                dialog.EmitSignal(ConfirmationDialog.SignalName.Canceled);
                await ToSignal(GetTree().CreateTimer(5.3), SceneTreeTimer.SignalName.Timeout);
                if (dialog.Visible || ServiceAssets() != before) throw new Exception("取消后仍穿戴或对同一对象反复提示。");
                options.AutoEquip = false; WindowCall("PersistSettings", options);
                options.AutoEquip = true; WindowCall("PersistSettings", options); LimitCandidate(); await Until(() => dialog.Visible);
                packets.RemoveAll(packet => packet is S.EquipItem);
                await Until(() => subject.Equipment[candidate.Slot]?.UniqueID == candidate.Item.UniqueID);
                if (packets.OfType<S.EquipItem>().Count(packet => packet.Success && packet.Grid == grid && packet.UniqueID == candidate.Item.UniqueID) != 1)
                    throw new Exception("5秒自动确认没有通过正确对象的原TCP恰好穿戴一次。");
                await Until(() => WindowField<Packet?>("heroItemPending") == null);
                options.AutoEquip = false; WindowCall("PersistSettings", options);
                packets.RemoveAll(packet => packet is S.EquipItem or S.RemoveItem);
                if (worn != 0)
                {
                    Client.Send(new C.EquipItem { Grid = grid, UniqueID = worn, To = candidate.Slot });
                    if (!(await Packet<S.EquipItem>()).Success) throw new Exception("无法恢复原穿戴装备。");
                }
                else
                {
                    Client.Send(new C.RemoveItem { Grid = grid, UniqueID = candidate.Item.UniqueID, To = sourceSlot });
                    if (!(await Packet<S.RemoveItem>()).Success) throw new Exception("无法恢复原空装备槽。");
                }
                if (ServiceAssets() != before) throw new Exception("穿戴恢复后人物、英雄、背包或金币不一致。");
                GD.Print("PASS native automatic equipment target: " + (hero ? "hero" : "player") + "; cancel/no repeat, 5-second original TCP equip once and exact assets restored.");
            }
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
        }
        finally
        {
            ClosePolishWindows(); WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original);
        }
    }
}
