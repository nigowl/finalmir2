using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyFloatingOpacity()
    {
        stage = "actual 20-percent tooltip/menu/dropdown transparency";
        var backdrop = new ColorRect { Size = new Vector2(1024, 768), ZIndex = 4090, MouseFilter = Control.MouseFilterEnum.Ignore };
        Client.AddChild(backdrop);
        try
        {
            await MoveMouse(new Vector2(80, 700));
            foreach (var type in new[] { "GameItemTooltip", "TooltipPanel" })
            {
                var panel = new PanelContainer { Position = new Vector2(380, 180), Size = new Vector2(240, 140), ZIndex = 4091,
                    MouseFilter = Control.MouseFilterEnum.Ignore };
                panel.AddThemeStyleboxOverride("panel", Client.Theme.GetStylebox("panel", type));
                panel.AddChild(new Label { Text = "背景透明20%，文字保持清晰", VerticalAlignment = VerticalAlignment.Top });
                Client.AddChild(panel);
                try
                {
                    await Check(() => panel.GetGlobalRect(), type);
                    backdrop.Hide(); await Screenshot("opacity-" + type); backdrop.Show();
                }
                finally { panel.Hide(); panel.QueueFree(); }
            }
            foreach (var name in new[] { "gameMenu", "itemContext" })
            {
                var menu = WindowField<PopupMenu>(name);
                try
                {
                    if (!menu.TransparentBg) throw new Exception(name + "仍有不透明窗口底色。");
                    menu.Popup(new Rect2I(350, 100, 260, 180));
                    await Check(() => MenuRect(menu), name);
                    backdrop.Hide(); await Screenshot("opacity-" + name); backdrop.Show();
                }
                finally { menu.Hide(); }
            }
            var option = new OptionButton { Name = "OverlayOpacityOption", Position = new Vector2(380, 180), Size = new Vector2(160, 28), ZIndex = 4091 };
            option.AddItem("原有细金边"); option.AddItem("背景透明20%"); Client.AddChild(option);
            try
            {
                await ClickSelectionControl(option);
                var popup = option.GetPopup(); await Until(() => popup.Visible);
                if (!popup.TransparentBg || popup.ThemeTypeVariation != "GameOptionPopup") throw new Exception("动态选项下拉没有复用透明细边主题。");
                await MoveMouse(new Vector2(80, 700));
                await Check(() => MenuRect(popup), "dropdown");
                backdrop.Hide(); await Screenshot("opacity-dropdown"); popup.Hide();
            }
            finally { option.GetPopup().Hide(); option.Hide(); option.QueueFree(); }
        }
        finally { backdrop.Hide(); backdrop.QueueFree(); }
        GD.Print("PASS native floating opacity: equipment/text tooltip panels, actual game/context menus and clicked dropdown all reveal 20-percent contrasting background; original opaque 1px borders retained.");

        static Rect2 MenuRect(PopupMenu menu)
        {
            var style = (StyleBoxFlat)menu.GetThemeStylebox("panel");
            var shadow = Vector2.One * style.ShadowSize;
            // PopupMenu的窗口范围包含原生阴影边距，正文/细框采样须扣除这部分。
            return new Rect2((Vector2)menu.Position + shadow - style.ShadowOffset, (Vector2)menu.Size - shadow * 2);
        }

        async Task Check(Func<Rect2> bounds, string name)
        {
            using var first = await Pixels(Colors.Magenta);
            using var second = await Pixels(Colors.Cyan);
            var rect = bounds();
            var point = new Vector2(rect.End.X - 4, rect.GetCenter().Y);
            var a = Sample(first, point); var b = Sample(second, point);
            if (Math.Abs(a.R - b.R - .2f) > .015f || Math.Abs(b.G - a.G - .2f) > .015f)
                throw new Exception($"{name}实际背景透明度不是20%：{a}/{b}，范围{rect}。");
            foreach (var image in new[] { first, second })
            {
                var pixel = Sample(image, new Vector2(rect.End.X - .5f, rect.GetCenter().Y)); var gold = new Color("806c49");
                if (Math.Abs(pixel.R - gold.R) + Math.Abs(pixel.G - gold.G) + Math.Abs(pixel.B - gold.B) > .035f)
                    throw new Exception($"{name}的原1px金边被背景透明度影响：{pixel}。");
            }
        }
        async Task<Image> Pixels(Color colour)
        {
            backdrop.Color = colour;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        Color Sample(Image frame, Vector2 point)
        {
            var scale = (Vector2)frame.GetSize() / GetWindow().ContentScaleSize;
            var at = (Vector2I)(point * scale).Floor();
            return frame.GetPixel(at.X, at.Y);
        }
    }
}
