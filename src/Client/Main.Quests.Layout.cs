using Godot;
using Crystal.Native;

public partial class Main
{
    private static Button QuestTextStyle(Button button, float inset = 4)
    {
        button.SetMeta("text_link", true);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            button.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = new Color("e9c76f"),
                BorderWidthBottom = 0,
                ContentMarginLeft = inset, ContentMarginRight = 4, ContentMarginTop = 0, ContentMarginBottom = 0 });
        button.AddThemeFontSizeOverride("font_size", ClientUi.Body);
        button.AddThemeColorOverride("font_color", new Color("e9c76f"));
        button.AddThemeColorOverride("font_hover_color", new Color("fff1ad"));
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", new Color("867c68"));
        button.Draw += () =>
        {
            if (!button.IsHovered() || button.Disabled) return;
            var font = button.GetThemeFont("font"); var size = button.GetThemeFontSize("font_size");
            var width = Math.Min(font.GetStringSize(button.Text, fontSize: size).X, button.Size.X - inset - 4);
            var y = (button.Size.Y + font.GetAscent(size) - font.GetDescent(size)) / 2 + 2;
            if (width > 0) button.DrawLine(new Vector2(inset, y), new Vector2(inset + width, y), button.GetThemeColor("font_hover_color"));
        };
        return button;
    }

    private Button QuestRow(ClientQuestInfo quest, string state)
    {
        var title = TownBounty.Is(quest.Group) ? $"{quest.Group[TownBounty.Prefix.Length..]} · {quest.Name}" :
            string.IsNullOrWhiteSpace(quest.Group) ? quest.Name : $"{quest.Group} · {quest.Name}";
        var row = QuestTextStyle(new Button { Text = title, TooltipText = $"{title}\n{state}", Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 19), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, ToggleMode = true,
            ButtonPressed = quest.Index == selectedQuest, FocusMode = FocusModeEnum.None }, 57);
        // NPC列表的底图每行19px：状态保留在固定窄列，名称只用文字色和悬停下划线反馈。
        var status = new Label { Name = "QuestStatus", Text = state switch { "可接受" => "可接", "可交付" => "交付", "进行中" => "进行", "不可接" => "锁定", _ => "完成" },
            Position = new Vector2(23, 0), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        status.AddThemeFontSizeOverride("font_size", ClientUi.Small);
        if (state == "可接受") status.AddThemeColorOverride("font_color", new Color("78d888"));
        row.AddChild(status);
        // 字体最小尺寸入树后才刷新，延后定行高以免默认字号撑高Label导致基线下沉。
        status.SetDeferred(Control.PropertyName.Size, new Vector2(32, 19)); return row;
    }
}
