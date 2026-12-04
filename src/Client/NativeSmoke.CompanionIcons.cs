using Godot;
using System.Text.Json;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyCompanionIcons(ItemInfo[] goods)
    {
        stage = "all 20 pet and 47 mount icon sizes";
        if (goods.Length != 67) throw new Exception("图标检查未覆盖全部67种。");
        await Until(() => goods.All(info => Client.Assets.ItemIcon(info) != null));
        using var padded = Image.CreateFromData(64, 64, false, Image.Format.Rgba8, new byte[64 * 64 * 4]);
        padded.FillRect(new Rect2I(20, 10, 8, 12), Colors.Red);
        using var source = ImageTexture.CreateFromImage(padded);
        var probe = new SpriteImage(source, new Vector2(7, -9), new Vector2(64, 64));
        if (probe.IconTexture.GetSize() != new Vector2(8, 12) || probe.Texture.GetSize() != new Vector2(64, 64) || probe.Offset != new Vector2(7, -9))
            throw new Exception("图标透明边未裁切，或改变了原场景纹理/偏移。");
        var panel = new PanelContainer { Position = new Vector2(8, 8), ZIndex = 4000, Theme = Client.Theme };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("161719"), ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8 });
        var grid = new GridContainer { Columns = 7 }; grid.AddThemeConstantOverride("h_separation", 4); grid.AddThemeConstantOverride("v_separation", 4); panel.AddChild(grid);
        var audit = new List<object>();
        foreach (var info in goods)
        {
            var texture = Client.Assets.ItemIcon(info)!; using var pixels = texture.GetImage();
            var used = pixels.GetUsedRect(); var size = texture.GetSize();
            if (used.Position != Vector2I.Zero || used.Size != (Vector2I)size || size.X <= 0 || size.Y <= 0 || !ReferenceEquals(texture, Client.Assets.ItemIcon(info)))
                throw new Exception("空图标、透明留白或重复生成：" + info.Name);
            var atlas = texture as AtlasTexture;
            audit.Add(new { info.Name, info.Shape, Width = size.X, Height = size.Y, OriginalWidth = atlas?.Atlas.GetWidth(), OriginalHeight = atlas?.Atlas.GetHeight() });
            var tile = new VBoxContainer { CustomMinimumSize = new Vector2(135, 58) }; grid.AddChild(tile);
            var title = new Label { Text = info.FriendlyName, ClipText = true, MouseFilter = Control.MouseFilterEnum.Ignore };
            title.AddThemeFontSizeOverride("font_size", 9); tile.AddChild(title);
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 3); tile.AddChild(row);
            row.AddChild(new ShopItemButton { ItemIcon = texture, CustomMinimumSize = new Vector2(49, 32), Text = "", FocusMode = Control.FocusModeEnum.None });
            row.AddChild(new OriginalItemButton { SlotAssets = Client.Assets, SlotIcon = texture, CustomMinimumSize = new Vector2(36, 32), FocusMode = Control.FocusModeEnum.None });
            row.AddChild(new ItemTipButton { Icon = texture, ExpandIcon = true, CustomMinimumSize = new Vector2(32, 32), FocusMode = Control.FocusModeEnum.None });
        }
        Client.AddChild(panel); await Screenshot("all-pet-mount-icons");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Argument("--pet-record"))!, "companion-icon-audit.json"), JsonSerializer.Serialize(audit));
        panel.QueueFree(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("PASS all 67 actual pet/mount icons: no transparent padding, cached side view, real shop/bag/equipment cells, source pixels/offsets unchanged.");
    }
}
