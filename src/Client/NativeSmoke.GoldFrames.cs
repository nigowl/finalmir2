using Godot;
using System.Text.Json;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private static bool FrameHasOpacity(StyleBox box, float opacity = .8f)
    {
        if (box is StyleBoxFlat flat)
            return Math.Abs(1 - (1 - flat.BgColor.A) * (flat.DrawCenter ? 1 - flat.ShadowColor.A : 1) - opacity) < .005f;
        if (box is not StyleBoxTexture style) return false;
        using var pixels = style.Texture.GetImage();
        return Math.Abs(pixels.GetPixel(12, 12).A - opacity) < .005f;
    }

    private void VerifyGoldFrameStyles()
    {
        using var originalTexture = OriginalArt.InventorySkin(Client.Assets.Sprite("Title", 196)!);
        using var original = originalTexture.GetImage();
        foreach (var (name, type) in new[] { ("embedded_border", "Window"), ("embedded_unfocused_border", "Window"),
            ("panel", "GameMiniMap"), ("panel", "GameExpandedMap") })
        {
            if (Client.Theme.GetStylebox(name, type) is not StyleBoxTexture style ||
                style.TextureMarginLeft != 7 || style.TextureMarginRight != 7 || style.TextureMarginTop != 7 || style.TextureMarginBottom != 7 ||
                !FrameHasOpacity(style, type == "GameExpandedMap" ? 1 : .8f) || style.DrawCenter == (type == "GameMiniMap"))
                throw new Exception(type + "未使用4px原金边、正确背景透明度及框外轻阴影。");
            using var pixels = style.Texture.GetImage();
            for (var inset = 0; inset < 4; inset++)
                if (pixels.GetPixel(inset + 3, 12) != original.GetPixel(inset, 70))
                    throw new Exception(type + "没有复用背包原外沿的四像素明暗层次。");
            if (type == "Window" && pixels.GetPixel(3, 3) != original.GetPixel(0, 70))
                throw new Exception("提示/确认窗的实际外角仍是圆角或缺角。");
            if (pixels.GetPixel(2, 12).A > .15f || pixels.GetPixel(0, 0).A != 0)
                throw new Exception("阴影过重或扩展区存在黑色实底。");
        }
        foreach (var type in new[] { "TooltipPanel", "GameItemTooltip" })
            if (Client.Theme.GetStylebox("panel", type) is not StyleBoxFlat { BorderWidthLeft: 1, BorderWidthTop: 1, BorderWidthRight: 1, BorderWidthBottom: 1,
                ContentMarginLeft: 8, CornerRadiusTopLeft: 4, ShadowSize: 3 } || !FrameHasOpacity(Client.Theme.GetStylebox("panel", type)))
                throw new Exception(type + "没有保留原1px细边、圆角及20%透明背景。");
        foreach (var type in new[] { "PopupMenu", "GameOptionPopup" })
            if (Client.Theme.GetStylebox("panel", type) is not StyleBoxFlat { BorderWidthLeft: 1, CornerRadiusTopLeft: 4, ShadowSize: 3 } || !FrameHasOpacity(Client.Theme.GetStylebox("panel", type)))
                throw new Exception(type + "没有保留原细边样式或背景透明度不是20%。");
    }

    private async Task VerifyGoldFrames()
    {
        stage = "simple gold frames and 20-percent transparent backgrounds";
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var options = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(original))!;
        options.AutoSell = options.AutoPickup = options.AutoRoam = options.NoMonsterRandom = options.SmartBattle = options.CrtFilter = false;
        options.AutoHp = options.AutoMp = options.AutoRandom = options.AutoTown = options.AutoEquip = false;
        WindowCall("PersistSettings", options);
        var before = ServiceAssets();
        using var referenceTexture = OriginalArt.InventorySkin(Client.Assets.Sprite("Title", 196)!);
        using var reference = referenceTexture.GetImage();
        try
        {
            ClosePolishWindows(); VerifyGoldFrameStyles(); await VerifyFloatingOpacity(); await VerifyMapFrameFill();
            foreach (var confirmation in new[] { false, true })
            {
                AcceptDialog dialog = confirmation ? new ConfirmationDialog() : new AcceptDialog();
                dialog.Title = confirmation ? "确认操作" : "提示";
                dialog.DialogText = confirmation ? "是否继续本次操作？" : "物品与操作结果会在这里提示。";
                dialog.Size = new Vector2I(320, 130); dialog.Transient = true;
                dialog.GetOkButton().Text = "确定";
                if (dialog is ConfirmationDialog choice) choice.GetCancelButton().Text = "取消";
                var backdrop = new ColorRect { Size = new Vector2(1024, 768), ZIndex = 4090, MouseFilter = Control.MouseFilterEnum.Ignore };
                Client.AddChild(backdrop); Client.AddChild(dialog);
                try
                {
                    dialog.PopupCentered(); await MoveMouse(new Vector2(80, 80));
                    await VerifyDialogSections(dialog, confirmation ? "gold-confirmation" : "gold-prompt");
                    using var first = await Pixels(Colors.Magenta);
                    using var second = await Pixels(Colors.Cyan);
                    var sections = dialog.GetNode<FloatingDialogSections>("FloatingDialogSections");
                    var point = new Vector2(dialog.Size.X - 24, sections.Position.Y + sections.FooterY - 12);
                    var a = Sample(first, point); var b = Sample(second, point);
                    if (Math.Abs(a.R - b.R - .2f) > .025f || Math.Abs(b.G - a.G - .2f) > .025f)
                        throw new Exception($"提示/确认窗实际背景透明度不是20%：{a}/{b}。");
                    foreach (var solid in new[] { new Vector2(dialog.Size.X - 24, -14), new Vector2(dialog.Size.X - 24, dialog.Size.Y - 12) })
                        if ((new Vector3(Sample(first, solid).R, Sample(first, solid).G, Sample(first, solid).B) -
                            new Vector3(Sample(second, solid).R, Sample(second, solid).G, Sample(second, solid).B)).Length() > .015f)
                            throw new Exception("提示/确认窗头部或底部仍透出背景。" + solid);
                    for (var inset = 0; inset < 4; inset++)
                        foreach (var pointOnEdge in new[] { new Vector2(-8 + inset + .5f, dialog.Size.Y / 2f),
                            new Vector2(dialog.Size.X + 8 - inset - .5f, dialog.Size.Y / 2f), new Vector2(dialog.Size.X / 2f, -32 + inset + .5f),
                            new Vector2(dialog.Size.X / 2f, dialog.Size.Y + 8 - inset - .5f),
                            new Vector2(-8 + inset + .5f, -32 + inset + .5f), new Vector2(dialog.Size.X + 8 - inset - .5f, -32 + inset + .5f),
                            new Vector2(-8 + inset + .5f, dialog.Size.Y + 8 - inset - .5f), new Vector2(dialog.Size.X + 8 - inset - .5f, dialog.Size.Y + 8 - inset - .5f) })
                            foreach (var image in new[] { first, second })
                            {
                                var pixel = Sample(image, pointOnEdge); var gold = reference.GetPixel(inset, 70);
                                if (Math.Abs(pixel.R - gold.R) + Math.Abs(pixel.G - gold.G) + Math.Abs(pixel.B - gold.B) > .035f)
                                    throw new Exception($"提示/确认窗实际金边不足4px或被背景透明度影响：{pointOnEdge}={pixel}，应为{gold}。");
                            }
                    backdrop.Hide(); await Screenshot(confirmation ? "gold-confirmation" : "gold-prompt");
                }
                finally { dialog.Hide(); dialog.QueueFree(); backdrop.Hide(); backdrop.QueueFree(); }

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
                    var at = (Vector2I)(((Vector2)dialog.Position + local) * scale).Floor();
                    return frame.GetPixel(at.X, at.Y);
                }
            }
            WindowCall("ShowEquipmentPage", 0); WindowField<Control>("inventory").Show(); await Screenshot("gold-main-width-reference");
            WindowCall("CloseEquipment");
            var worn = State.User!.Equipment[0];
            try
            {
                State.User.Equipment[0] = State.User.Inventory[8];
                await CheckTip((ItemTipButton)await VisibleBagCell(34), "gold-independent-comparison");
            }
            finally { State.User.Equipment[0] = worn; }
            await VerifyItemTooltipScroll(State.User.Inventory[34].Clone());
            if (ServiceAssets() != before) throw new Exception("金边/透明度检查改变了真实资产。");
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
            GD.Print("PASS native gold frames: actual prompt/confirmation 20-percent transparency, square original 4px dialog edges, original menu/tooltip borders with 20-percent transparent backgrounds, title/content/footer separators, map pixels/click geometry, independent tooltips and actual scroll to both ends; assets unchanged.");
        }
        finally { ClosePolishWindows(); WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original); }
    }
}
