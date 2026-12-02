using Crystal.Native;
using Godot;

public partial class Main
{
    private Control guildBrowser = null!;
    private VBoxContainer guildListings = null!;
    private Label guildBrowserHint = null!, guildBrowserPage = null!;
    private Button guildPrevious = null!, guildNext = null!, guildRefresh = null!, guildBrowserInvites = null!;
    private AcceptDialog guildCreationGuide = null!;
    private Mir2.GuildDirectory? guildDirectory;
    private CancellationTokenSource? guildDirectoryRequest;
    private bool GuildWindowVisible => guild.Visible || guildBrowser.Visible;

    private void BuildGuildDirectory()
    {
        guildBrowser = Panel(game, 100, 60, 590, 432); guildBrowser.Name = "GuildDirectory"; guildBrowser.Hide();
        WindowTitle(guildBrowser, "行会列表", 520);
        ArtButton(guildBrowser, "Prguse2", 360, 565, 4, "关闭行会列表 H", CloseGuild);
        Text(guildBrowser, "选择行会，联系在线招募成员；接受邀请后进入本会界面。", 12, 36, 566);
        var scroll = new ScrollContainer { Position = new Vector2(12, 68), Size = new Vector2(566, 276), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        guildBrowser.AddChild(scroll); guildListings = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(guildListings);
        guildListings.AddThemeConstantOverride("separation", 4);
        guildBrowserHint = Text(guildBrowser, "", 12, 350, 566); guildBrowserHint.ClipText = true;
        guildBrowserHint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        guildPrevious = Button(guildBrowser, "上一页", 12, 390, 60, () => _ = RefreshGuildDirectory((guildDirectory?.Page ?? 0) - 1));
        guildBrowserPage = Text(guildBrowser, "", 76, 390, 64); guildBrowserPage.HorizontalAlignment = HorizontalAlignment.Center;
        guildNext = Button(guildBrowser, "下一页", 144, 390, 60, () => _ = RefreshGuildDirectory((guildDirectory?.Page ?? 0) + 1));
        guildRefresh = Button(guildBrowser, "刷新", 216, 390, 60, () => _ = RefreshGuildDirectory(guildDirectory?.Page ?? 0));
        guildBrowserInvites = Button(guildBrowser, "", 288, 390, 130, ToggleGuildInvitations);
        Button(guildBrowser, "创建行会指引", 430, 390, 148, ShowGuildCreationGuide);
        guildCreationGuide = new AcceptDialog { Name = "GuildCreationGuide", Title = "创建行会指引", MinSize = new Vector2I(390, 200) };
        game.AddChild(guildCreationGuide); guildCreationGuide.GetOkButton().Text = "知道了";
        Draggable(guildBrowser);
    }

    private async Task RefreshGuildDirectory(int page)
    {
        CancelGuildDirectoryRequest();
        var request = new CancellationTokenSource(); guildDirectoryRequest = request;
        guildBrowserHint.Text = "正在读取行会列表…"; UpdateGuildBrowserControls();
        try
        {
            var result = await Assets.LoadGuildDirectory(page, request.Token);
            if (guildDirectoryRequest != request || !guildBrowser.Visible || State.InGuild) return;
            guildDirectory = result; RenderGuildDirectory();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or IOException or System.Text.Json.JsonException or InvalidOperationException or OperationCanceledException)
        {
            if (guildDirectoryRequest == request && guildBrowser.Visible)
            { guildBrowserHint.Text = "读取失败，可点击刷新重试。"; guildBrowserHint.TooltipText = error.Message; }
        }
        finally
        {
            if (guildDirectoryRequest == request) { guildDirectoryRequest = null; UpdateGuildBrowserControls(); }
            request.Dispose();
        }
    }

    private void CancelGuildDirectoryRequest()
    { guildDirectoryRequest?.Cancel(); guildDirectoryRequest = null; }

    private void UpdateGuildBrowserControls()
    {
        var loading = guildDirectoryRequest != null;
        guildRefresh.Disabled = loading;
        guildPrevious.Disabled = loading || guildDirectory == null || guildDirectory.Page <= 0;
        guildNext.Disabled = loading || guildDirectory == null || (long)(guildDirectory.Page + 1) * guildDirectory.PageSize >= guildDirectory.Total;
        guildBrowserInvites.Text = State.AllowGuildInvitations ? "拒绝行会邀请" : "允许行会邀请";
    }

    private void RenderGuildDirectory()
    {
        Clear(guildListings);
        if (guildDirectory is not { } directory) { UpdateGuildBrowserControls(); return; }
        foreach (var entry in directory.Items)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(544, 30) }; row.AddThemeConstantOverride("separation", 6); guildListings.AddChild(row);
            var name = new Label { Text = entry.Name, CustomMinimumSize = new Vector2(150, 30), ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = entry.Name };
            row.AddChild(name);
            row.AddChild(new Label { Text = $"{entry.Level}级", CustomMinimumSize = new Vector2(32, 30) });
            row.AddChild(new Label { Text = $"{entry.Members}/{(entry.Capacity == 0 ? "不限" : entry.Capacity)}人", CustomMinimumSize = new Vector2(72, 30) });
            row.AddChild(new Label { Text = entry.Leader, CustomMinimumSize = new Vector2(125, 30), ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = "会长：" + entry.Leader });
            var contact = new Button { Text = entry.Recruiter.Length == 0 ? "暂无招募" : "联系招募", Disabled = entry.Recruiter.Length == 0, CustomMinimumSize = new Vector2(112, ClientUi.ButtonHeight), TooltipText = "通过私信申请加入，仍需有权限的成员邀请并由本人确认。" };
            row.AddChild(contact);
            contact.Pressed += () => { if (!State.InGuild) { OpenWhisper(entry.Recruiter); chat.Text = $"你好，我想加入「{entry.Name}」。"; } };
        }
        guildBrowserHint.Text = directory.Total == 0 ? "当前暂无行会，也可以查看创建行会指引。" : "联系招募成员后，请开启行会邀请并等待对方邀请。";
        guildBrowserHint.TooltipText = guildBrowserHint.Text;
        guildBrowserPage.Text = $"{directory.Page + 1}/{Math.Max(1, (directory.Total + directory.PageSize - 1) / directory.PageSize)}";
        UpdateGuildBrowserControls();
    }

    private void ShowGuildCreationGuide()
    {
        guildCreationGuide.DialogText = guildDirectory is { } directory
            ? $"创建条件：达到{directory.RequiredLevel}级。\n准备：{string.Join("、", directory.CreationCosts.DefaultIfEmpty("按管理员对话要求准备材料"))}。\n\n前往行会管理员，与其对话并选择创建行会，\n按提示输入名称。创建条件和扣费由原引擎确认。"
            : "不加入已有行会，也可以自行创建。\n\n前往行会管理员，与其对话查看当前版本的\n等级、金币和材料要求，准备齐全后申请创建。";
        guildCreationGuide.PopupCentered();
    }
}
