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
    private long nextGuildApplication;

    private void BuildGuildDirectory()
    {
        guildBrowser = Panel(game, 100, 60, 590, 432); guildBrowser.Name = "GuildDirectory"; guildBrowser.Hide();
        WindowTitle(guildBrowser, "行会列表", 520);
        ArtButton(guildBrowser, "Prguse2", 360, 565, 4, "关闭行会列表 H", CloseGuild);
        Text(guildBrowser, "选择行会申请加入，收到邀请后确认入会。", 12, 36, 566);
        var headings = new HBoxContainer { Position = new Vector2(12, 60), Size = new Vector2(544, 22) };
        headings.AddThemeConstantOverride("separation", 6); guildBrowser.AddChild(headings);
        GuildListingLabels(headings, ["行会", "等级", "成员", "会长"]);
        var scroll = new ScrollContainer { Position = new Vector2(12, 84), Size = new Vector2(566, 260), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        guildBrowser.AddChild(scroll); guildListings = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(guildListings);
        guildListings.AddThemeConstantOverride("separation", 2);
        guildBrowserHint = Text(guildBrowser, "", 12, 350, 566); guildBrowserHint.ClipText = true;
        guildBrowserHint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var footer = new HBoxContainer { Name = "GuildDirectoryFooter", Position = new Vector2(12, 402), Size = new Vector2(566, ClientUi.ButtonHeight) };
        footer.AddThemeConstantOverride("separation", 8); guildBrowser.AddChild(footer);
        guildPrevious = Button(footer, "上一页", 0, 0, 64, () => _ = RefreshGuildDirectory((guildDirectory?.Page ?? 0) - 1));
        guildBrowserPage = Text(footer, "", 0, 0, 48); guildBrowserPage.CustomMinimumSize = new Vector2(48, ClientUi.ButtonHeight); guildBrowserPage.HorizontalAlignment = HorizontalAlignment.Center;
        guildNext = Button(footer, "下一页", 0, 0, 64, () => _ = RefreshGuildDirectory((guildDirectory?.Page ?? 0) + 1));
        guildRefresh = Button(footer, "刷新", 0, 0, 64, () => _ = RefreshGuildDirectory(guildDirectory?.Page ?? 0));
        guildBrowserInvites = Button(footer, "", 0, 0, 136, ToggleGuildInvitations);
        Button(footer, "创建行会指引", 0, 0, 150, ShowGuildCreationGuide);
        foreach (var control in footer.GetChildren().OfType<Control>())
        { control.CustomMinimumSize = new Vector2(control.Size.X, ClientUi.ButtonHeight); control.SizeFlagsVertical = Control.SizeFlags.Fill; }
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
            GuildListingLabels(row, [entry.Name, $"{entry.Level}级", $"{entry.Members}/{entry.Capacity}人", entry.Leader]);
            var full = entry.Members >= entry.Capacity;
            var contact = new Button { Text = full ? "已满员" : entry.Recruiter.Length == 0 ? "暂不可申请" : "申请加入", Disabled = full || entry.Recruiter.Length == 0,
                CustomMinimumSize = new Vector2(110, ClientUi.ButtonHeight), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = "向在线招募成员发送入会申请；陪玩会按原权限邀请，仍由本人确认加入。" };
            row.AddChild(contact);
            contact.Pressed += () => ApplyToGuild(entry);
        }
        guildBrowserHint.Text = directory.Total == 0 ? "当前暂无行会，也可以查看创建行会指引。" : "行会默认开放招募；满员、战争中或无在线招募者时暂不可申请。";
        guildBrowserHint.TooltipText = guildBrowserHint.Text;
        guildBrowserPage.Text = $"{directory.Page + 1}/{Math.Max(1, (directory.Total + directory.PageSize - 1) / directory.PageSize)}";
        UpdateGuildBrowserControls();
    }

    private static void GuildListingLabels(HBoxContainer row, string[] values)
    {
        int[] widths = [170, 36, 90, 114];
        for (var i = 0; i < values.Length; i++)
            row.AddChild(new Label { Text = values[i], TooltipText = values[i], CustomMinimumSize = new Vector2(widths[i], 22),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = i is 1 or 2 ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis });
    }

    private void ApplyToGuild(Mir2.GuildListing entry)
    {
        if (State.User == null || State.InGuild || entry.Recruiter.Length == 0 || entry.Members >= entry.Capacity || Environment.TickCount64 < nextGuildApplication) return;
        nextGuildApplication = Environment.TickCount64 + 5000;
        if (!State.AllowGuildInvitations) ToggleGuildInvitations();
        Send(new ClientPackets.Chat { Message = "/" + entry.Recruiter + " " + Mir2.GuildRecruitment.Application(entry.Name) });
        guildBrowserHint.Text = "已申请加入「" + entry.Name + "」，请等待邀请并确认。";
    }

    private void ShowGuildCreationGuide()
    {
        guildCreationGuide.DialogText = guildDirectory is { } directory
            ? $"创建条件：达到{directory.RequiredLevel}级。\n准备：{string.Join("、", directory.CreationCosts.DefaultIfEmpty("按管理员对话要求准备材料"))}。\n\n前往行会管理员，与其对话并选择创建行会，\n按提示输入名称。创建条件和扣费由原引擎确认。"
            : "不加入已有行会，也可以自行创建。\n\n前往行会管理员，与其对话查看当前版本的\n等级、金币和材料要求，准备齐全后申请创建。";
        guildCreationGuide.PopupCentered();
    }
}
