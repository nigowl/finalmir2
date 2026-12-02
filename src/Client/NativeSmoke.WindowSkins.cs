using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyWindowSkinPixels()
    {
        using (var sample = Image.CreateEmpty(11, 11, false, Image.Format.Rgba8))
        {
            sample.Fill(new Color("30251b"));
            foreach (var at in new[] { new Vector2I(0, 0), new Vector2I(0, 1), new Vector2I(1, 0), new Vector2I(3, 3), new Vector2I(3, 4), new Vector2I(4, 4) })
                sample.SetPixelv(at, Colors.Transparent);
            using var texture = ImageTexture.CreateFromImage(sample);
            using var repaired = OriginalArt.InterfaceTexture("Prguse", 960, new SpriteImage(texture, Vector2.Zero, texture.GetSize()));
            using var pixels = repaired.GetImage();
            for (var y = 0; y < 11; y++)
            for (var x = 0; x < 11; x++)
            {
                if (pixels.GetPixel(x, y) != new Color("30251b")) throw new Exception("窗口直角或内部孔洞未补齐，或破坏已有底图。");
            }

        }
        foreach (var (library, index) in new[] { ("Title", 196), ("Title", 504), ("Prguse", 950), ("Prguse", 960), ("Prguse", 961), ("Prguse", 995) })
        {
            var original = Client.Assets.Sprite(library, index)!;
            using var texture = index == 995 ? OriginalArt.DialogSkin(original) : OriginalArt.InterfaceTexture(library, index, original);
            using var pixels = texture.GetImage();
            for (var y = 0; y < pixels.GetHeight(); y++)
            for (var x = 0; x < pixels.GetWidth(); x++)
                if (pixels.GetPixel(x, y).A != 1) throw new Exception($"窗口{library}/{index}仍有缺角或透明漏缝：{x},{y}。");
            // 对话框右上花角会镜像左角，底边和左右直边仍须全程平直。
            for (var y = 32; y < pixels.GetHeight(); y++)
            for (var x = 0; x < pixels.GetWidth(); x++)
            {
                var dx = Math.Min(x, pixels.GetWidth() - 1 - x); var dy = pixels.GetHeight() - 1 - y;
                if (dx >= 4 && dy >= 4) continue;
                var expected = dx < dy ? pixels.GetPixel(x, pixels.GetHeight() / 2) : pixels.GetPixel(pixels.GetWidth() / 2, y);
                if (pixels.GetPixel(x, y) != expected) throw new Exception($"窗口{library}/{index}外边线仍不平直：{x},{y}。");
            }
        }
        foreach (var name in new[] { "inventory", "questBag", "equipment", "questList", "questDetail" })
        {
            var panel = WindowField<Control>(name);
            var textures = panel.GetChildren().OfType<TextureRect>().Where(rect => rect.Texture != null).ToArray();
            if (textures.Length == 0 || textures.Any(rect => rect.Position != Vector2.Zero || rect.Size != panel.Size))
                throw new Exception(name + "声明边界与真实背景不一致，阴影或关闭区域可能错位。");
        }
        var shortcuts = Client.FindChildren("*", "Button", true, false).OfType<OriginalButton>()
            .Where(button => button.TooltipText is "组队 P" or "行会 H" or "好友" or "消息 / 邮件" or "角色 C" or "背包 I" or "技能 K" or "任务 Q").ToArray();
        if (shortcuts.Length != 8 || shortcuts.Any(button => button.Position.Y != 692 || button.Size != new Vector2(20, 20)))
            throw new Exception("底部左右按钮未保持一致的水平基线和图标尺寸。");
        WindowCall("ShowEquipmentPage", 0);
        var tabs = WindowField<List<OriginalButton>>("equipmentTabs").Cast<Button>().ToArray();
        await VerifyTabMouseStates(tabs);
        CheckOriginalTabArtwork(WindowField<Control>("equipment"), tabs[0]);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using (var selected = SelectionPixels(tabs[0]))
        {
            WindowCall("ShowEquipmentPage", 1);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var normal = SelectionPixels(tabs[0]);
            var longest = 0; var scale = selected.GetWidth() / tabs[0].Size.X;
            for (var y = (int)(selected.GetHeight() - 10 * scale); y < selected.GetHeight(); y++)
            {
                var run = 0;
                for (var x = 0; x < selected.GetWidth(); x++)
                { run = selected.GetPixel(x, y) != normal.GetPixel(x, y) ? run + 1 : 0; longest = Math.Max(longest, run); }
            }
            if (longest < 16 * scale) throw new Exception("文字页签选中后没有连续下划线高亮。");
            WindowCall("ShowEquipmentPage", 0);
        }
        var window = GetWindow(); var size = window.Size;
        try
        {
            window.Size = new Vector2I(1280, 960);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await VerifyTabMouseStates(tabs); await Screenshot("polish-character-compact");
        }
        finally { window.Size = size; }
        WindowCall("CloseEquipment");
        await VerifyCrtPixels();
        GD.Print("PASS native pixel backgrounds: square corners/holes repaired, six fully opaque window skins, exact frame geometry, eight HUD baselines, eight tab round trips and CRT complete edges.");
    }
}
