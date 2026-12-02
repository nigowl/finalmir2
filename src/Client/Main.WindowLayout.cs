using Godot;

public partial class Main
{
    private static Vector2 WindowPosition(Control panel, Vector2 position) => position.Clamp(new Vector2(8, 35),
        new Vector2(Math.Max(8, 1016 - panel.Size.X), Math.Max(35, 648 - panel.Size.Y)));

    private void OpenInventoryPair(Control panel)
    {
        inventory.Position = new Vector2(700, 40);
        panel.Position = WindowPosition(panel, new Vector2(inventory.Position.X - panel.Size.X - 8, 40));
        panel.Show(); panel.MoveToFront(); inventory.Show(); inventory.MoveToFront();
    }

    private void ToggleMaterialBag()
    {
        if (questBag.Visible) { questBag.Hide(); return; }
        if (storage.Visible)
        {
            questBag.Position = WindowPosition(questBag, storage.Position + new Vector2(0, storage.Size.Y + 8));
            questBag.Show(); questBag.MoveToFront();
        }
        else OpenInventoryPair(questBag);
        RenderQuestBag();
    }
}
