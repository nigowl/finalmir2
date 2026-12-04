using Godot;
using Crystal.Native;

public partial class Main
{
    private bool originalButtonThemeReady;
    private readonly List<Panel> skinnedPanels = new();
    private StyleBoxTexture? originalPanelSkin;

    private void PrepareButtonTheme()
    {
        if (originalButtonThemeReady) return;
        var normal = Assets.Sprite("Title", 276);
        var roleTab = Assets.Sprite("Title", 500);
        var window = Assets.Sprite("Prguse", 995);
        var close = Assets.Sprite("Prguse2", 360); var closePressed = Assets.Sprite("Prguse2", 362);
        if (normal == null || roleTab == null || window == null || close == null || closePressed == null) return;
        var buttonNormal = OriginalArt.ButtonSkin(normal);
        foreach (var type in new[] { "Button", "OptionButton" })
        {
            Theme.SetFontSize("font_size", type, ClientUi.Body);
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            {
                Theme.SetStylebox(state, type, new StyleBoxTexture { Texture = buttonNormal,
                    TextureMarginLeft = 8, TextureMarginRight = 8, TextureMarginTop = 5, TextureMarginBottom = 5,
                    ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 3, ContentMarginBottom = 3,
                    ModulateColor = state == "disabled" ? new Color(1, 1, 1, .4f) : Colors.White });
            }
            Theme.SetStylebox("focus", type, new StyleBoxEmpty());
            Theme.SetColor("font_color", type, new Color("eadbb6"));
            Theme.SetColor("font_hover_color", type, new Color("fff1ad"));
            Theme.SetColor("font_pressed_color", type, Colors.White);
        }
        foreach (var (type, parent) in new[] { ("HeroHudButton", "Button"), ("HeroHudMode", "OptionButton") })
        {
            Theme.SetTypeVariation(type, parent);
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            {
                Theme.SetStylebox(state, type, new StyleBoxTexture { Texture = HeroArt.Button(state),
                    ContentMarginTop = 1, ContentMarginBottom = 1, ContentMarginLeft = 4, ContentMarginRight = 4 });
            }
        }
        using (var originalArrow = hudHeroMode.GetThemeIcon("arrow").GetImage())
        using (var arrow = originalArrow.GetRegion(originalArrow.GetUsedRect()))
        {
            arrow.Resize(6, 4, Image.Interpolation.Lanczos);
            Theme.SetIcon("arrow", "HeroHudMode", ImageTexture.CreateFromImage(arrow));
        }
        Theme.SetConstant("arrow_margin", "HeroHudMode", 6);
        Theme.SetConstant("modulate_arrow", "HeroHudMode", 1);
        Theme.SetTypeVariation("GamePercent", "LineEdit");
        Theme.SetStylebox("normal", "GamePercent", Theme.GetStylebox("normal", "OptionButton"));
        Theme.SetStylebox("focus", "GamePercent", Theme.GetStylebox("hover", "OptionButton"));
        foreach (var state in new[] { "normal", "hover", "pressed" })
            Theme.SetStylebox("title_button_" + state, "Tree", Theme.GetStylebox(state, "Button"));
        var selectedCell = new StyleBoxEmpty();
        Theme.SetStylebox("selected", "Tree", selectedCell); Theme.SetStylebox("selected_focus", "Tree", selectedCell);
        Theme.SetStylebox("selected", "ItemList", selectedCell); Theme.SetStylebox("selected_focus", "ItemList", selectedCell);
        foreach (var type in new[] { "Tree", "ItemList" })
            foreach (var state in new[] { "cursor", "cursor_unfocused", "hovered", "hovered_dimmed", "hovered_selected", "hovered_selected_focus" })
                Theme.SetStylebox(state, type, selectedCell);
        Theme.SetColor("font_color", "Tree", new Color("eadbb6"));
        PrepareWindowTheme(window, close.Texture, closePressed.Texture);
        PrepareTabTheme(roleTab);
        originalButtonThemeReady = true;
    }

    private void PrepareTabTheme(SpriteImage selectedTab)
    {
        Theme.SetTypeVariation("GameTab", "Button");
        Theme.SetTypeVariation("GameChatTab", "Button");
        var plain = OriginalArt.TabSkin(selectedTab, inactive: true);
        var active = OriginalArt.TabSkin(selectedTab);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            Theme.SetStylebox(state, "GameChatTab", new StyleBoxTexture { Texture = state is "pressed" or "hover_pressed" ? active : plain,
                TextureMarginLeft = 8, TextureMarginRight = 8, TextureMarginTop = 5, TextureMarginBottom = 3,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 1, ContentMarginBottom = 1,
                ModulateColor = state == "disabled" ? new Color(1, 1, 1, .4f) : Colors.White });
            Theme.SetStylebox(state, "GameTab", new StyleBoxEmpty { ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 1, ContentMarginBottom = 6 });
        }
        Theme.SetColor("font_color", "GameChatTab", new Color("b9aa89"));
        Theme.SetColor("font_pressed_color", "GameChatTab", new Color("ffe3a1"));
        Theme.SetColor("font_hover_pressed_color", "GameChatTab", new Color("ffe3a1"));
        Theme.SetColor("font_color", "GameTab", new Color("b9aa89"));
        Theme.SetColor("font_pressed_color", "GameTab", new Color("ffe3a1"));
        Theme.SetColor("font_hover_pressed_color", "GameTab", new Color("ffe3a1"));
        foreach (var type in new[] { "TabContainer", "TabBar" })
        {
            Theme.SetFontSize("font_size", type, ClientUi.Body);
            foreach (var state in new[] { "tab_selected", "tab_unselected", "tab_hovered", "tab_disabled" })
                Theme.SetStylebox(state, type, Theme.GetStylebox(state == "tab_selected" ? "pressed" : state == "tab_hovered" ? "hover" : state == "tab_disabled" ? "disabled" : "normal", "GameTab"));
            Theme.SetConstant("tab_separation", type, ClientUi.Gap);
            Theme.SetColor("font_selected_color", type, new Color("ffe3a1"));
            Theme.SetColor("font_unselected_color", type, new Color("b9aa89"));
        }
        // 启动时旧主题会临时撑大页签，原素材主题就绪后恢复声明的尺寸。
        foreach (var tab in game.FindChildren("*", "Button", true, false).OfType<Button>().Where(button => button.ThemeTypeVariation.ToString() is "GameTab" or "GameChatTab"))
            tab.SetDeferred(Control.PropertyName.Size, tab.CustomMinimumSize);
    }

    private void PrepareWindowTheme(Crystal.Native.SpriteImage window, Texture2D close, Texture2D closePressed)
    {
        originalPanelSkin = WindowStyle(OriginalArt.DialogSkin(window), 24);
        originalPanelSkin.TextureMarginTop = 33; originalPanelSkin.TextureMarginBottom = 34;
        var simpleFrameSource = Assets.Sprite("Title", 196) ?? window;
        var itemTooltip = FloatingStyle.Frame(8);
        Theme.SetStylebox("panel", "GameItemTooltip", itemTooltip);
        var textTooltip = (StyleBoxFlat)Theme.GetStylebox("panel", "GameItemTooltip").Duplicate();
        Theme.SetStylebox("panel", "TooltipPanel", textTooltip);
        Theme.SetFontSize("font_size", "TooltipLabel", ClientUi.Body);
        Theme.SetColor("font_color", "TooltipLabel", new Color("eadbb6"));
        foreach (var panel in skinnedPanels.Where(panel => panel != chatFrame)) panel.AddThemeStyleboxOverride("panel", originalPanelSkin);
        // 高清面板整张缩放到原尺寸，九宫格不能把素材像素当成逻辑边距。
        heroHudFrame.AddThemeStyleboxOverride("panel", new StyleBoxTexture { Texture = HeroArt.Panel,
            ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4 });
        var dialog = originalPanelSkin;
        settingsDialog.AddThemeStyleboxOverride("panel", dialog);
        publicShop.AddThemeStyleboxOverride("panel", dialog);
        var menuFrame = FloatingStyle.Frame(8);
        Theme.SetStylebox("panel", "PopupMenu", menuFrame);
        var gameMenuFrame = (StyleBoxFlat)menuFrame.Duplicate(); gameMenuFrame.ContentMarginTop = 32;
        gameMenu.AddThemeStyleboxOverride("panel", gameMenuFrame);
        var menuSelection = SelectionOutlineOverlay.MenuStyle();
        Theme.SetStylebox("hover", "PopupMenu", menuSelection);
        Theme.SetColor("font_color", "PopupMenu", new Color("eadbb6"));
        Theme.SetColor("font_hover_color", "PopupMenu", new Color("fff1ad"));
        Theme.SetConstant("v_separation", "PopupMenu", 6);
        Theme.SetConstant("h_separation", "PopupMenu", 8);
        Theme.SetTypeVariation("GameOptionPopup", "PopupMenu");
        var optionFrame = FloatingStyle.Frame(); optionFrame.ContentMarginTop = optionFrame.ContentMarginBottom = 4;
        Theme.SetStylebox("panel", "GameOptionPopup", optionFrame);
        Theme.SetStylebox("hover", "GameOptionPopup", menuSelection);
        Theme.SetFontSize("font_size", "GameOptionPopup", ClientUi.Body);
        Theme.SetConstant("v_separation", "GameOptionPopup", 4);
        Theme.SetStylebox("panel", "GameMiniMap", FloatingStyle.GameFrame(simpleFrameSource, 8, false));
        Theme.SetStylebox("panel", "GameExpandedMap", FloatingStyle.GameFrame(simpleFrameSource, 8, opacity: 1));
        var embedded = FloatingStyle.GameFrame(simpleFrameSource, 8, square: true); embedded.ContentMarginTop = 28;
        embedded.ExpandMarginLeft = embedded.ExpandMarginRight = 11; embedded.ExpandMarginTop = 35; embedded.ExpandMarginBottom = 11;
        Theme.SetStylebox("embedded_border", "Window", embedded); Theme.SetStylebox("embedded_unfocused_border", "Window", embedded);
        Theme.SetColor("title_color", "Window", new Color("eadbb6")); Theme.SetFontSize("title_font_size", "Window", 12);
        Theme.SetIcon("close", "Window", close); Theme.SetIcon("close_pressed", "Window", closePressed);
        // 嵌入窗口已绘制完整边框，内容面板只保留内边距，避免重复套框。
        Theme.SetStylebox("panel", "AcceptDialog", new StyleBoxEmpty
        { ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 0 });
        foreach (var confirmation in FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>())
        {
            confirmation.TransparentBg = true;
            confirmation.GetOkButton().CustomMinimumSize = new Vector2(80, ClientUi.ButtonHeight);
            if (confirmation is ConfirmationDialog choice) choice.GetCancelButton().CustomMinimumSize = new Vector2(80, ClientUi.ButtonHeight);
        }
    }

    private static StyleBoxTexture WindowStyle(Texture2D texture, int edge, bool centre = true) => new()
    {
        Texture = texture, DrawCenter = centre, TextureMarginLeft = edge, TextureMarginRight = edge,
        TextureMarginTop = edge, TextureMarginBottom = edge, ContentMarginLeft = edge, ContentMarginRight = edge,
        ContentMarginTop = edge, ContentMarginBottom = edge
    };

}
