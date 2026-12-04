using Godot;
using C = ClientPackets;

public partial class Main
{
    private OptionButton guildTemplateSelect = null!;
    private Button guildApplyTemplate = null!, guildRenameRank = null!;
    private HBoxContainer guildRankTools = null!, guildRankNames = null!, guildTemplateTools = null!;
    private GridContainer guildPermissionEditor = null!, guildPermissionReadOnly = null!;
    private Label guildRankAccess = null!;
    private readonly List<Label> guildPermissionLabels = new();
    private string guildRankContext = "";

    private void BuildGuildRankEditor()
    {
        var editor = new VBoxContainer { Position = new Vector2(2, 0), Size = new Vector2(326, 330) };
        editor.AddThemeConstantOverride("separation", 4); guildRanksPage.AddChild(editor);
        HBoxContainer Row()
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(326, 28) };
            row.AddThemeConstantOverride("separation", 8); editor.AddChild(row); return row;
        }
        Button Action(HBoxContainer row, string title, System.Action action)
        {
            var button = Button(row, title, 0, 0, 96, action);
            button.CustomMinimumSize = new Vector2(96, 26); button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter; return button;
        }
        var ranks = guildRankTools = Row(); guildRankSelect = new OptionButton { CustomMinimumSize = new Vector2(222, 28), FitToLongestItem = false, ClipText = true }; ranks.AddChild(guildRankSelect);
        guildRankSelect.ItemSelected += i => { guildSelectedRank = guildRankSelect.GetItemId((int)i); RenderGuildRanks(); };
        Action(ranks, "新增职位", () => { if (State.HasGuildPermission(GuildRankOptions.CanChangeRank)) Send(new C.EditGuildMember { ChangeType = 4 }); });
        var names = guildRankNames = Row(); guildRankName = Edit(names, 0, 0, 222, "职位名称（2–20字符）"); guildRankName.MaxLength = 20; guildRankName.CustomMinimumSize = new Vector2(222, 28);
        guildRenameRank = Action(names, "改名", RenameGuildRank);
        var templates = guildTemplateTools = Row(); guildTemplateSelect = new OptionButton { Name = "GuildRankTemplates", CustomMinimumSize = new Vector2(222, 28) }; templates.AddChild(guildTemplateSelect);
        foreach (var template in Mir2.GuildRankTemplates.All) guildTemplateSelect.AddItem(template.Name + "职位模板");
        guildApplyTemplate = Action(templates, "应用模板", ApplyGuildTemplate);
        guildApplyTemplate.TooltipText = "仅会长可应用；更新职位名称及权限，普通成员保持普通身份。";
        guildRankAccess = new Label { Name = "GuildRankAccess", CustomMinimumSize = new Vector2(326, 32), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        guildRankAccess.AddThemeFontSizeOverride("font_size", 10); editor.AddChild(guildRankAccess);
        var grid = guildPermissionEditor = new GridContainer { Name = "GuildPermissionGrid", Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 12); grid.AddThemeConstantOverride("v_separation", 2); editor.AddChild(grid);
        for (var i = 0; i < GuildPermissionNames.Length; i++)
        {
            var option = i;
            var button = new CheckButton { Text = GuildPermissionNames[i], CustomMinimumSize = new Vector2(157, 24), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            grid.AddChild(button); guildRankOptions.Add(button);
            button.Toggled += enabled => { if (!renderingGuildRanks) SetGuildRankPermission(guildSelectedRank, option, enabled); };
        }
        guildPermissionReadOnly = new GridContainer { Name = "GuildPermissionReadOnly", Columns = 2 };
        guildPermissionReadOnly.AddThemeConstantOverride("h_separation", 12); guildPermissionReadOnly.AddThemeConstantOverride("v_separation", 2); editor.AddChild(guildPermissionReadOnly);
        for (var i = 0; i < GuildPermissionNames.Length; i++)
        {
            var label = new Label { CustomMinimumSize = new Vector2(157, 22), VerticalAlignment = VerticalAlignment.Center };
            label.AddThemeFontSizeOverride("font_size", 11); guildPermissionReadOnly.AddChild(label); guildPermissionLabels.Add(label);
        }
    }

    private void RenderGuildPermissionAccess()
    {
        var manage = State.HasGuildPermission(GuildRankOptions.CanChangeRank);
        var context = State.Guild?.GuildName + "/" + State.Guild?.MyRankId;
        if (guildRankContext != context || !manage) guildSelectedRank = State.Guild?.MyRankId ?? -1;
        guildRankContext = context;
        guildRankTools.Visible = guildRankNames.Visible = manage;
        guildTemplateTools.Visible = State.Guild?.MyRankId == 0;
        guildApplyTemplate.Disabled = State.Guild?.MyRankId != 0;
        guildRankSelect.Clear();
        foreach (var rank in State.GuildRanks.OrderBy(rank => rank.Index)) guildRankSelect.AddItem(rank.Name, rank.Index);
        var selected = State.GuildRanks.FirstOrDefault(rank => rank.Index == guildSelectedRank) ?? State.GuildRanks.FirstOrDefault(rank => rank.Index == State.Guild?.MyRankId);
        if (selected == null) { guildRankAccess.Text = "正在读取当前职位权限…"; guildPermissionEditor.Hide(); guildPermissionReadOnly.Hide(); return; }
        guildSelectedRank = selected.Index; guildRankSelect.Selected = guildRankSelect.GetItemIndex(selected.Index);
        var edit = CanEditGuildRank();
        guildPermissionEditor.Visible = edit; guildPermissionReadOnly.Visible = !edit;
        guildRenameRank.Disabled = !manage || selected.Index < State.Guild!.MyRankId;
        guildRankName.Editable = !guildRenameRank.Disabled;
        if (!guildRankName.HasFocus()) guildRankName.Text = selected.Name;
        guildRankAccess.Text = !manage ? $"我的权限 · {selected.Name}\n浅金为已授权，灰色为未授权；管理权限请联系会长。" :
            edit ? $"正在编辑：{selected.Name}\n仅可授予自己已有权限；会长可配置全部权限。" : $"职位：{selected.Name} · 仅查看\n不能修改自己或更高职位的权限。";
        for (var i = 0; i < 8; i++)
        {
            var permission = (GuildRankOptions)(1 << i); var granted = selected.Options.HasFlag(permission);
            guildRankOptions[i].SetPressedNoSignal(granted);
            guildRankOptions[i].Disabled = !edit || State.Guild!.MyRankId != 0 && !State.HasGuildPermission(permission) && !granted;
            guildRankOptions[i].TooltipText = guildRankOptions[i].Disabled && edit ? "你没有此项权限，不能向下级授予。" : granted ? "已授权；点击可取消。" : "未授权；点击可授予。";
            guildPermissionLabels[i].Text = GuildPermissionNames[i] + (granted ? "：已授权" : "：未授权");
            guildPermissionLabels[i].AddThemeColorOverride("font_color", new Color(granted ? "eadbb6" : "857f74"));
        }
    }

    private void ApplyGuildTemplate()
    {
        if (State.Guild?.MyRankId != 0) { Log("只有会长可以应用职位模板。"); return; }
        var template = Mir2.GuildRankTemplates.All[guildTemplateSelect.Selected];
        ConfirmGuild($"应用“{template.Name}”职位模板？\n将更新五级职位名称和权限；普通成员保持普通身份。\n普通成员可存入仓库，取出需授权的高级职位。", () =>
        {
            if (State.Guild?.MyRankId == 0) Send(new C.Chat { Message = "@GUILDTEMPLATE " + template.Key });
        });
    }
}
