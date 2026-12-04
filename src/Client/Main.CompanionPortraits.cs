using Crystal.Native;
using Godot;
using C = ClientPackets;

public partial class Main
{
    private HeroPortraitButton heroPortrait = null!;
    internal HeroHudArt HeroArt { get; private set; } = null!;
    private Control heroHudFrame = null!;
    private OptionButton hudHeroMode = null!;
    private Button summonHero = null!;

    private void BuildCompanionPortraits()
    {
        HeroArt = new HeroHudArt();
        heroHudFrame = Panel(game, 902, 512, 116, 90); heroHudFrame.Name = "HeroHudFrame";
        heroHudFrame.TextureFilter = TextureFilterEnum.Linear;
        heroHudFrame.MouseFilter = Control.MouseFilterEnum.Ignore;
        heroPortrait = new HeroPortraitButton { Name = "HeroShortcut", Position = new Vector2(906, 512), Size = new Vector2(108, 90) };
        heroPortrait.SetMeta("no_selection_outline", true);
        heroPortrait.Pressed += () => { ToggleSocial(3); _ = PlaySound(10103); }; game.AddChild(heroPortrait);
        hudHeroMode = HudMode("HeroPortraitMode", 962, 606);
        hudHeroMode.ThemeTypeVariation = "HeroHudMode";
        hudHeroMode.TextureFilter = TextureFilterEnum.Linear;
        hudHeroMode.Alignment = HorizontalAlignment.Center;
        hudHeroMode.SetMeta("no_selection_outline", true);
        foreach (var mode in new[] { HeroBehaviour.Attack, HeroBehaviour.CounterAttack, HeroBehaviour.Follow })
            hudHeroMode.AddItem(mode.ToLocalizedString(), (int)mode);
        hudHeroMode.ItemSelected += index => ChooseHeroBehaviour((HeroBehaviour)hudHeroMode.GetItemId((int)index));
        summonHero = Button(game, "召唤", 906, 606, 52, () => SetHeroSummoned(State.HeroState != HeroSpawnState.Summoned)); summonHero.Name = "SummonHero";
        summonHero.AddThemeFontSizeOverride("font_size", ClientUi.Small); summonHero.Size = new Vector2(52, 21);
        summonHero.ThemeTypeVariation = "HeroHudButton";
        summonHero.TextureFilter = TextureFilterEnum.Linear;
        summonHero.SetMeta("no_selection_outline", true);
        heroHudFrame.Visible = heroPortrait.Visible = summonHero.Visible = hudHeroMode.Visible = false;

    }

    private void SetHeroSummoned(bool summoned)
    {
        if (State.User?.HasHero != true || State.Me?.Dead != false || heroItemPending != null || Environment.TickCount64 < heroToggleAt ||
            summoned == (State.HeroState == HeroSpawnState.Summoned)) return;
        if (summoned && State.HeroState == HeroSpawnState.Dead && (!State.HeroRecoveryKnown || State.HeroRecoverySeconds > 0)) return;
        heroToggleAt = Environment.TickCount64 + 1500; Send(new C.Chat { Message = "@SUMMONHERO" });
    }

    private OptionButton HudMode(string name, int x, int y)
    {
        var button = new OptionButton { Name = name, Position = new Vector2(x, y), FocusMode = FocusModeEnum.None,
            ActionMode = BaseButton.ActionModeEnum.Release, FitToLongestItem = false, ClipText = true };
        button.AddThemeFontSizeOverride("font_size", ClientUi.Small);
        game.AddChild(button); button.Size = new Vector2(ClientUi.CompanionPortraitSize, 21);
        return button;
    }

    private void RefreshCompanionPortraits()
    {
        if (State.User is not { } user) return;
        heroHudFrame.Visible = heroPortrait.Visible = summonHero.Visible = hudHeroMode.Visible = user.HasHero;
        var hero = State.Hero;
        var job = hero?.Class ?? State.ActiveHero?.Class; var gender = hero?.Gender ?? State.ActiveHero?.Gender;
        heroPortrait.Portrait = !user.HasHero || job == null || gender == null ? null : HeroArt.Portrait(job.Value, gender.Value);
        heroPortrait.FrameSource = HeroArt.Frame;
        heroPortrait.ClassName = job?.ToLocalizedString() ?? "";
        heroPortrait.Level = hero?.Level ?? State.ActiveHero?.Level ?? 0; heroPortrait.SpawnState = State.HeroState;
        heroPortrait.TooltipText = hero != null ? $"{hero.Name} · {hero.Level}级{hero.Class.ToLocalizedString()} · 点击查看英雄" :
            State.ActiveHero is { } saved ? $"{saved.Name} · {saved.Level}级{saved.Class.ToLocalizedString()} · 休息中" : "暂无英雄资料 · 前往盟重英雄使者管理英雄";
        var stats = State.CalculateHeroStats(); var active = State.HeroState == HeroSpawnState.Summoned;
        heroPortrait.MaximumHealth = Math.Max(1, stats[Stat.HP]); heroPortrait.Health = active ? hero?.HP ?? 0 : 0;
        heroPortrait.MaximumMana = Math.Max(1, stats[Stat.MP]); heroPortrait.Mana = active ? hero?.MP ?? 0 : 0;
        if (active) heroPortrait.TooltipText += $"\n生命 {heroPortrait.Health}/{heroPortrait.MaximumHealth} · 魔力 {heroPortrait.Mana}/{heroPortrait.MaximumMana}";
        var toggling = Environment.TickCount64 < heroToggleAt;
        var recovering = State.HeroState == HeroSpawnState.Dead;
        var recoveryWait = recovering && (!State.HeroRecoveryKnown || State.HeroRecoverySeconds > 0);
        summonHero.Text = active ? "休息" : recoveryWait ? State.HeroRecoveryKnown ? $"{State.HeroRecoverySeconds}秒" : "恢复中" : "召唤";
        summonHero.TooltipText = recovering ? "英雄已阵亡，死亡后60秒可召唤，恢复10%生命。" : active ? "收回英雄，须脱离战斗。" : "召唤英雄。";
        if (recovering) heroPortrait.TooltipText = $"{State.ActiveHero?.Name ?? hero?.Name} · 已阵亡\n" + (recoveryWait ? "等待恢复后可召唤" : "可重新召唤，恢复10%生命");
        summonHero.Disabled = !user.HasHero || heroItemPending != null || State.Me?.Dead != false || toggling || recoveryWait;
        // 素材主题异步就绪后，收回默认主题曾撑大的按钮高度。
        if (summonHero.Size != hudHeroMode.Size) summonHero.Size = hudHeroMode.Size;
        hudHeroMode.Select(hudHeroMode.GetItemIndex((int)user.HeroBehaviour));
        hudHeroMode.Disabled = State.HeroState != HeroSpawnState.Summoned;
        RefreshCompanionPetSlot();
        if (social.Visible && socialPage == 2) UpdateSocialDetail();
    }

    private SpriteImage? SummonPortrait(Actor actor)
    {
        var library = actor.Image >= 10000 ? $"Pet/{actor.Image - 10000:00}" : $"Monster/{actor.Image:000}";
        var frames = Assets.Frames(library)?.Frames;
        if (frames?.TryGetValue(MirAction.Standing, out var standing) != true) return null;
        return Assets.Sprite(library, standing.Start + (int)MirDirection.Down * (standing.Count + standing.Skip));
    }
}
