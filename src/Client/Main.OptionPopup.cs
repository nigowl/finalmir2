using Godot;

public partial class Main
{
    private void StyleOptionPopup(Node node)
    {
        if (IsAncestorOf(node)) selectionOutlines.Register(node);
        if (node is PopupMenu menu && IsAncestorOf(menu)) menu.TransparentBg = true;
        if (node is AcceptDialog dialog && IsAncestorOf(dialog))
        {
            dialog.TransparentBg = true;
            dialog.AddThemeFontSizeOverride("title_font_size", Crystal.Native.ClientUi.Title + 1);
            dialog.CallDeferred(Node.MethodName.AddChild, new Crystal.Native.FloatingDialogSections { Name = "FloatingDialogSections" });
        }
        if (node is not OptionButton option || !IsAncestorOf(option)) return;
        var popup = option.GetPopup();
        popup.ThemeTypeVariation = "GameOptionPopup";
        popup.TransparentBg = true;
    }
}
