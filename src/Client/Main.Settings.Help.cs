using Crystal.Native;
using Godot;

public partial class Main
{
    private AcceptDialog settingsHelp = null!;
    private Texture2D? settingHelpIcon;

    private void BuildSettingsHelp()
    {
        settingsHelp = new AcceptDialog { Name = "SettingDescription", Title = "功能说明", MinSize = new Vector2I(360, 180), DialogAutowrap = true };
        game.AddChild(settingsHelp); settingsHelp.GetOkButton().Text = "知道了";
    }

    private void AddSettingHelp(CheckBox control, string title, string? description = null)
    {
        if (description != null) control.TooltipText = description;
        if (settingHelpIcon == null)
        {
            using var icon = new Image();
            icon.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='12' height='12'><circle cx='6' cy='6' r='5' fill='#211c14' stroke='#a58e5b' stroke-width='1'/><path d='M6 2.8V6.5' stroke='#e6cd8e' stroke-width='1.2' stroke-linecap='round'/><circle cx='6' cy='8.6' r='.7' fill='#e6cd8e'/></svg>");
            settingHelpIcon = ImageTexture.CreateFromImage(icon);
        }
        // 独立图标不继承文字按钮的字体高度和主题内边距。
        var button = new TextureButton { Name = "SettingHelp", TextureNormal = settingHelpIcon, TooltipText = "查看功能说明", FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop, IgnoreTextureSize = true, StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(12, 12), Size = new Vector2(12, 12) };
        button.MouseEntered += () => button.Modulate = new Color(1.3f, 1.3f, 1.3f);
        button.MouseExited += () => button.Modulate = Colors.White;
        control.AddChild(button);
        void Place()
        {
            var x = Math.Min(control.Size.X - 15, 29 + control.GetThemeFont("font").GetStringSize(control.Text, fontSize: ClientUi.Body).X);
            button.Position = new Vector2(Math.Max(0, x), Math.Max(0, (control.Size.Y - 12) / 2));
        }
        control.Resized += Place; Place();
        button.Pressed += () =>
        {
            settingsHelp.Title = title;
            settingsHelp.DialogText = string.IsNullOrWhiteSpace(control.TooltipText) ? SettingDescription(title, title) : control.TooltipText;
            settingsHelp.PopupCentered();
        };
    }

    private static string SettingDescription(string title, string original) => title switch
    {
        "透视舞台" => "试验性2.5D透视：整张地图连续透视，人物绕脚点近大远小，鼠标选格同步换算。保留原素材拼接；可叠加“物件视觉高度”让已核对的树木/棚屋按整组脚点立起，未核对素材仍保持连续平面。默认关闭，可随时恢复。",
        "物件视觉高度" => "需开启透视舞台。已核对的原树木、茶棚和草屋共用整组脚点及视觉高度，素材自带阴影保持在地面。只匹配完整原切片布局和素材指纹，不修改碰撞或遮挡权限；其他素材保持原连续平面。默认关闭。",
        "接触阴影" => "在可见人物、怪物和NPC脚下增加柔和阴影，增强落地感。保留素材原有投影；关闭立即恢复。",
        "远景空气感" => "远处轻微偏冷、降低对比，近处保留暖色；只影响场景，名称、血条和界面保持清晰。默认关闭。",
        "移轴景深" => "轻微虚化画面远端和近端，人物附近保持清晰，营造微缩场景的空间感。名称、血条和界面不参与虚化。默认关闭。",
        "显示玩家名称" => "持续显示本人、其他玩家及英雄名称；关闭后仅悬停或选中时显示，不影响血条。",
        "显示 NPC 名称" => "持续显示可见NPC的名称和功能分类；关闭后仍可通过鼠标悬停查看。",
        "显示怪物名称" => "持续显示可见怪物名称；关闭后仅悬停或选中时显示。",
        "显示物品名称" => "持续显示地面物品名称；关闭后鼠标悬停仍可查看，不影响物品页的逐项显示规则。",
        "自动喝红" => "生命不高于所设最大生命百分比时，从共用背包使用普通恢复药。按实际缺血选择合适药品；原冷却和禁药规则保持。",
        "自动喝蓝" => "魔力不高于所设最大魔力百分比时，从共用背包使用普通恢复药。按实际缺蓝选择合适药品；原冷却和禁药规则保持。",
        "自动随机" => "低血达到阈值时使用一张随机卷轴；同次低血仅触发一次，实际恢复后重新布防。拒绝或回执未知后暂停，不自动重发。",
        "自动回城" => "低血达到阈值时优先使用回城卷轴；同次低血仅触发一次。地图权限、背包及原回执保护保持。",
        "无怪随机" => "挂机连续3秒无可选目标时尝试使用随机卷轴；没有卷轴时按跑图设置继续。",
        "智能组合" => "手动打怪与挂机共用。根据职业、已学技能、蓝量、耗材、冷却和目标范围，选择可执行的技能组合，并按真实状态补充增益。",
        "自动穿戴装备" => "默认关闭。角色或当前英雄可穿且职业综合评分更高时弹窗，5秒后自动确认。取消后本次登录不再提示该件；主属性优先计分，并计入防御、生命、准确、攻速等附属属性；同分不换，双槽优先空位或弱侧，不因已穿装备损坏而降级，不自动替换已有特殊或套装装备，服务器回执决定是否成功。",
        "自动反击" => "仅挂机时生效。优先反击最近10秒内攻击本人或英雄的目标；玩家反击仍须当前攻击模式、服务器权限和安全区允许，不自动切换攻击模式。",
        "主动攻击玩家" => "仅挂机时优先主动选择当前攻击模式允许的其他玩家或英雄。不会绕过安全区、队伍、行会及服务器PK保护，也不会自动切换攻击模式。默认关闭。",
        "不打已归属怪" => "挂机选怪时跳过已有其他玩家或其他队伍经验归属的怪物，自己和同队归属仍可攻击。已发出的攻击和范围伤害仍会正常结算。",
        _ => original != title ? original : "开启后自动维持对应功能；需已学习相关技能，并满足真实冷却、魔力、耗材及服务器权限。"
    };
}
