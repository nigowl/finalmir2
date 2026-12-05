using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyItemTooltipScroll(UserItem item)
    {
        stage = "bounded equipment tooltip and actual mouse wheel";
        var description = item.Info!.ToolTip;
        item.Info!.ToolTip = string.Join('\n', Enumerable.Range(1, 60).Select(index => $"滚动明细 {index:D2}：装备说明与要求。"));
        var button = new ItemTipButton { Position = new Vector2(460, 180), Text = "物品", TooltipText = "装备详情",
            TooltipBuilder = () => Client.BuildItemTooltip(item) };
        Client.AddChild(button); button.Size = new Vector2(40, 32);
        try
        {
            await MoveMouse(button.GetGlobalRect().GetCenter());
            await Until(() => GodotObject.IsInstanceValid(button.OpenTooltip) && button.OpenTooltip!.IsVisibleInTree());
            var tooltip = button.OpenTooltip!;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var bar = tooltip.GetVScrollBar();
            if (bar.GetCombinedMinimumSize().X > 4.1f || bar.Size.X > 4.1f ||
                bar.GetThemeStylebox("grabber") is not StyleBoxFlat { CornerRadiusTopLeft: 2 } ||
                ((StyleBoxFlat)bar.GetThemeStylebox("grabber")).BgColor == ((StyleBoxFlat)bar.GetThemeStylebox("grabber_highlight")).BgColor)
                throw new Exception("装备详情滚动条未缩至4px，或缺少细金色滑块的悬停反馈。");
            if (tooltip.Size.Y > ItemTooltip.MaximumHeight || tooltip.Size.Y < 100 || bar.MaxValue <= bar.Page ||
                ((PanelContainer)tooltip.FindChild("ItemTooltipCard", true, false)).GetThemeStylebox("panel") is not StyleBoxFlat { BorderWidthLeft: 1, ContentMarginLeft: 8 })
                throw new Exception($"长装备详情没有限制高度或使用紧凑细边背景：尺寸={tooltip.Size}，内容={bar.MaxValue}，页高={bar.Page}。");
            await Screenshot("equipment-tooltip-bounded");
            await MoveMouse(bar.GetGlobalRect().GetCenter()); await Screenshot("equipment-tooltip-scrollbar-hover");
            await MoveMouse(button.GetGlobalRect().GetCenter());
            WheelAt(button.GetGlobalRect().GetCenter(), MouseButton.WheelDown);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(tooltip) || !tooltip.IsVisibleInTree() || tooltip.ScrollVertical <= 0)
                throw new Exception("真实滚轮没有滚动装备详情，或滚轮使提示消失。");
            for (var index = 0; index < 50; index++) WheelAt(button.GetGlobalRect().GetCenter(), MouseButton.WheelDown);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (Math.Abs(tooltip.ScrollVertical - (bar.MaxValue - bar.Page)) > 1) throw new Exception("长装备详情无法滚到最后一行。");
            await MoveMouse(tooltip.GetGlobalRect().Position + new Vector2(30, 30));
            await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
            if (!GodotObject.IsInstanceValid(tooltip) || tooltip.Modulate.A < .99f) throw new Exception("鼠标进入长详情时悬浮窗消失。");
            WheelAt(tooltip.GetGlobalRect().Position + new Vector2(30, 30), MouseButton.WheelUp);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (tooltip.ScrollVertical >= bar.MaxValue - bar.Page) throw new Exception("详情内不能直接使用滚轮。");
            await MoveMouse(button.GetGlobalRect().GetCenter());
            await Screenshot("equipment-tooltip-scroll");
            for (var index = 0; index < 50; index++) WheelAt(button.GetGlobalRect().GetCenter(), MouseButton.WheelUp);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (tooltip.ScrollVertical != 0) throw new Exception("装备详情无法向上滚回顶部。");
            await MoveMouse(new Vector2(80, 80));
            await Until(() => !GodotObject.IsInstanceValid(tooltip));
            button.TooltipBuilder = () => Client.BuildItemTooltip(new UserItem(new ItemInfo { Name = "短说明药品", Type = ItemType.Potion }));
            await MoveMouse(button.GetGlobalRect().GetCenter());
            await Until(() => GodotObject.IsInstanceValid(button.OpenTooltip) && button.OpenTooltip!.IsVisibleInTree());
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (button.OpenTooltip!.Size.Y >= 160) throw new Exception($"短物品详情保留了首次富文本换行撑出的空白：{button.OpenTooltip.Size}。");
            await Screenshot("item-tooltip-short");
            await MoveMouse(new Vector2(80, 80));
            await Until(() => !GodotObject.IsInstanceValid(button.OpenTooltip));
            GD.Print("PASS native equipment tooltip: 360px content maximum, compact dark 1px frame, actual wheel to bottom/top, short-content shrink and cleanup on exit.");
        }
        finally { item.Info.ToolTip = description; button.QueueFree(); }
    }

    private void WheelAt(Vector2 point, MouseButton direction)
    {
        using var wheel = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = direction, Pressed = true, Factor = 1 };
        GetViewport().PushInput(wheel, true);
    }

    private async Task VerifyProtectionAlignment(Control page)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var toggles = page.GetChildren().OfType<CheckBox>().OrderBy(toggle => toggle.Position.Y).ToArray();
        var thresholds = page.GetChildren().OfType<SpinBox>().OrderBy(spin => spin.Position.Y).ToArray();
        var labels = page.GetChildren().OfType<Label>().Where(label => label.Text is "生命≤" or "魔力≤").OrderBy(label => label.Position.Y).ToArray();
        if (toggles.Length != 4 || thresholds.Length != 4 || labels.Length != 4) throw new Exception("保护设置缺少四组独立选项或阈值。");
        for (var index = 0; index < 4; index++)
        {
            var toggle = toggles[index]; var spin = thresholds[index]; var label = labels[index]; var edit = spin.GetLineEdit();
            if (toggle.Size.Y != 28 || spin.Size.Y != 28 || label.Size.Y != 28 || toggle.GetRect().GetCenter().Y != spin.GetRect().GetCenter().Y ||
                label.GetRect().GetCenter().Y != spin.GetRect().GetCenter().Y || edit.GetThemeStylebox("normal") is not StyleBoxTexture ||
                spin.Position.X != thresholds[0].Position.X || edit.GetThemeFontSize("font_size") != ClientUi.Body)
                throw new Exception($"保护设置第{index + 1}行没有统一28px高度和中心线：{toggle.GetRect()} / {label.GetRect()} / {spin.GetRect()}。");
        }
    }

    private async Task VerifyMapFrameFill()
    {
        if (DisplayServer.GetName() == "headless") return;
        stage = "4px original gold map borders and actual 20-percent small-map transparency";
        using var borderTexture = OriginalArt.InventorySkin(Client.Assets.Sprite("Title", 196)!);
        using var border = borderTexture.GetImage();
        var map = Client.MiniMap; var parent = map.GetParent(); var index = map.GetIndex(); var expanded = map.Expanded;
        var backdrop = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
        parent.AddChild(backdrop);
        try
        {
            await Until(() => map.Revision.Length > 0);
            await MoveMouse(new Vector2(100, 700));
            foreach (var large in new[] { false, true })
            {
                map.SetExpanded(large); backdrop.Position = map.Position; backdrop.Size = map.Size;
                backdrop.MoveToFront(); map.MoveToFront();
                using var first = await Pixels(Colors.Magenta);
                using var second = await Pixels(Colors.Cyan);
                for (var inset = 0; inset < 4; inset++)
                    foreach (var point in new[] { new Vector2(inset + .5f, map.Size.Y / 2), new Vector2(map.Size.X - inset - .5f, map.Size.Y / 2),
                        new Vector2(map.Size.X / 2, inset + .5f), new Vector2(map.Size.X / 2, map.Size.Y - inset - .5f) })
                        foreach (var image in new[] { first, second })
                        {
                            var colour = Sample(image, point);
                            var gold = border.GetPixel(inset, 70);
                            if (Math.Abs(colour.R - gold.R) + Math.Abs(colour.G - gold.G) + Math.Abs(colour.B - gold.B) > .035f)
                                throw new Exception($"地图{(large ? "大" : "小")}图边框不足4px、仍有黑夹层或地图覆盖金边：{point}={colour}。");
                        }
                var rect = map.ImageRect;
                if (Math.Abs(rect.Position.X - 4) > .01 || Math.Abs(rect.Position.Y - (large ? 26 : 4)) > .01 ||
                    Math.Abs(rect.End.X - map.Size.X + 4) > .01 || Math.Abs(rect.End.Y - map.Size.Y + (large ? 24 : 4)) > .01 ||
                    map.CellAt(new Vector2(2, map.Size.Y / 2)) != null ||
                    map.CellAt(rect.Position + Vector2.One * .01f) != System.Drawing.Point.Empty ||
                    map.CellAt(rect.End - Vector2.One * .01f) != new System.Drawing.Point(Client.World.Map!.Width - 1, Client.World.Map.Height - 1))
                    throw new Exception("地图图片与边框之间有额外留黑、覆盖边框或坐标映射发生偏移。");
                foreach (var fraction in new[] { new Vector2(.18f, .29f), new Vector2(.72f, .31f), new Vector2(.23f, .76f) })
                {
                    var point = rect.Position + rect.Size * fraction;
                    var a = Sample(first, point); var b = Sample(second, point); var expected = large ? 0 : .2f;
                    if (Math.Abs(a.R - b.R - expected) > .025f || Math.Abs(b.G - a.G - expected) > .025f)
                        throw new Exception($"地图透明度错误或叠加了不透明底色：large={large}, first={a}, second={b}。");
                }
                backdrop.Hide(); await Screenshot(large ? "map-gold-large" : "map-gold-small"); backdrop.Show();
            }
        }
        finally
        {
            parent.RemoveChild(backdrop); backdrop.QueueFree(); map.SetExpanded(expanded); parent.MoveChild(map, index);
        }
        GD.Print("PASS native map pixels: all four original 4px gold edges, small-map 20-percent transparency, opaque expanded map, no black inset and correct edge tile mapping.");

        async Task<Image> Pixels(Color background)
        {
            backdrop.Color = background;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        Color Sample(Image frame, Vector2 local)
        {
            var scale = (Vector2)frame.GetSize() / GetWindow().ContentScaleSize;
            var at = (Vector2I)((map.GetGlobalRect().Position + local) * scale).Floor();
            return frame.GetPixel(at.X, at.Y);
        }
    }

    private async Task VerifyTabMouseStates(Button[] tabs)
    {
        var outlines = (SelectionOutlineOverlay)Client.FindChild("ClientSelectionOutlines", true, false);
        var animated = outlines.IsProcessing(); outlines.SetProcess(false);
        await MoveMouse(new Vector2(680, 160));
        var baseline = await TabPixels(tabs, "before");
        foreach (var tab in tabs.Concat(tabs.Reverse()))
        {
            await MoveMouse(tab.GetGlobalRect().GetCenter());
            MouseButtonAt(tab.GetGlobalRect().GetCenter(), true);
            MouseButtonAt(tab.GetGlobalRect().GetCenter(), false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!tab.ButtonPressed || tabs.Count(button => button.ButtonPressed) != 1 || tabs.Any(button => button.Size != new Vector2(57, ClientUi.TabHeight)))
                throw new Exception("真实鼠标往返切换后页签选中状态或尺寸不一致。");
        }
        await MoveMouse(new Vector2(680, 160));
        var restored = await TabPixels(tabs, "restored");
        if (baseline.Where((pixels, index) => !pixels.SequenceEqual(restored[index])).Any())
            throw new Exception("页签往返切换后像素未恢复，存在边线/文字残影或位置漂移。");
        var hover = tabs[0].GetThemeStylebox("hover");
        if (hover is not StyleBoxEmpty || tabs[0].GetThemeStylebox("normal") is not StyleBoxEmpty ||
            tabs.Select(tab => tab.ButtonGroup.GetInstanceId()).Distinct().Count() != 1 ||
            Client.Theme.GetStylebox("panel", "TooltipPanel").GetInstanceId() == Client.Theme.GetStylebox("panel", "GameItemTooltip").GetInstanceId())
            throw new Exception("未选中页签悬停冒充选中底图，或页签没有互斥分组。");
        await MoveMouse(tabs[1].GetGlobalRect().GetCenter());
        var hovered = await TabPixels(tabs, "hover");
        if (baseline.Where((pixels, index) => index != 1 && !pixels.SequenceEqual(hovered[index])).Any())
            throw new Exception("悬停一个页签改变了其他页签的边线或选中像素。");
        MouseButtonAt(tabs[1].GetGlobalRect().GetCenter(), true);
        var pressed = await TabPixels(tabs, "pressed");
        if (!tabs[1].ButtonPressed || tabs.Count(tab => tab.ButtonPressed) != 1) throw new Exception("按下新页签时新旧页面同时高亮，或没有立即切换。");
        MouseButtonAt(tabs[1].GetGlobalRect().GetCenter(), false);
        var selected = await TabPixels(tabs, "selected");
        if (pressed.Where((pixels, index) => !pixels.SequenceEqual(selected[index])).Any()) throw new Exception("页签松开时边线或文字像素跳动。");
        await Screenshot("tabs-after-switching");
        tabs[0].EmitSignal(BaseButton.SignalName.Pressed);
        outlines.SetProcess(animated);
        GD.Print("PASS native tab pixels: eight actual switches restore every tab pixel; hover leaves other tabs unchanged; normal/hover/pressed/selected strips captured.");
    }

    private async Task<byte[][]> TabPixels(Button[] tabs, string state)
    {
        if (DisplayServer.GetName() == "headless") return tabs.Select(_ => Array.Empty<byte>()).ToArray();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var frame = GetViewport().GetTexture().GetImage();
        var scale = (Vector2)frame.GetSize() / GetWindow().ContentScaleSize;
        var pixels = new List<byte[]>();
        foreach (var tab in tabs)
        {
            var rect = tab.GetGlobalRect();
            using var region = frame.GetRegion(new Rect2I((Vector2I)(rect.Position * scale).Round(), (Vector2I)(rect.Size * scale).Round()));
            pixels.Add(region.GetData());
        }
        if (Argument("--screenshot") is { Length: > 0 } path)
        {
            var rect = tabs[0].GetGlobalRect(); rect.Size = new Vector2(tabs[^1].GetGlobalRect().End.X - rect.Position.X, rect.Size.Y);
            using var strip = frame.GetRegion(new Rect2I((Vector2I)(rect.Position * scale).Round(), (Vector2I)(rect.Size * scale).Round()));
            strip.SavePng(Path.ChangeExtension(path, $"tab-pixels-{state}.png"));
        }
        return pixels.ToArray();
    }
}
