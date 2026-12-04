using Godot;
using C = ClientPackets;

public partial class Main
{
    private Button companionPetSlot = null!;
    private HudShortcutButton mountShortcut = null!;
    private long mountToggleAt;
    private void BuildCompanionPetSlot()
    {
        companionPetSlot = new ItemTipButton { Name = "CompanionPetSlot", Position = new Vector2(16, 224), Size = new Vector2(36, 32), ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, Text = "宠", FocusMode = FocusModeEnum.None };
        ItemCellStyle(companionPetSlot); equipmentSlots.AddChild(companionPetSlot);
        // 该空格底图带旧占位图，只盖内部，复用周围原装备框。
        var background = new StyleBoxFlat { BgColor = new Color("080805"), ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 };
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" }) companionPetSlot.AddThemeStyleboxOverride(state, background);
        companionPetSlot.Pressed += () =>
        {
            var user = State.User;
            var pet = user?.IntelligentCreatures.FirstOrDefault(pet => user.CreatureSummoned && pet.PetType == user.SummonedCreatureType);
            if (pet != null) Send(new C.UpdateIntelligentCreature { Creature = pet, UnSummonMe = true });
            else ToggleSocial(2);
        };
        companionPetSlot.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            { ToggleSocial(2); companionPetSlot.AcceptEvent(); }
        };
        equipmentButtons[(int)EquipmentSlot.Mount].GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } && !HeroInventoryContext)
            { ToggleMount(); equipmentButtons[(int)EquipmentSlot.Mount].AcceptEvent(); }
        };
    }
    private void RefreshCompanionPetSlot()
    {
        if (companionPetSlot == null || State.User is not { } user) return;
        companionPetSlot.Visible = !HeroInventoryContext;
        var pet = user.IntelligentCreatures.FirstOrDefault(pet => user.CreatureSummoned && pet.PetType == user.SummonedCreatureType);
        companionPetSlot.Icon = null; companionPetSlot.Text = pet == null ? "宠" : "";
        if (pet != null)
        {
            var actor = State.Actors.Values.FirstOrDefault(actor => actor.AI == 64 && actor.MasterObjectId == user.ObjectID && !actor.Dead);
            companionPetSlot.Icon = PetCompanions.IsPet(pet.PetType) ? Assets.PetIcon(pet.PetType) : (actor == null ? null : SummonPortrait(actor))?.Texture ?? Assets.Sprite("Prguse2", pet.Icon)?.Texture;
        }
        companionPetSlot.TooltipText = pet == null ? "宠物：点击选择并装备。可向盟重灵兽商人购买灵契。" : pet.CustomName + "\n" + PetCompanions.Description(pet.PetType) + "\n左键卸下，右键选择其他宠物。";
        ((ItemTipButton)companionPetSlot).TooltipBuilder = pet == null ? null : () => BuildCompanionPetTooltip(PetCompanions.Family(pet.PetType));
        if (!equipmentButtons[(int)EquipmentSlot.Mount].TooltipText.EndsWith("右键骑乘/下马，左键卸下。", StringComparison.Ordinal)) equipmentButtons[(int)EquipmentSlot.Mount].TooltipText += "\n右键骑乘/下马，左键卸下。";
    }

    private Control BuildCompanionPetTooltip(int family)
    {
        var scroll = new ItemTooltip { Name = "ItemTooltipScroll", Theme = Theme };
        var columns = new HBoxContainer(); scroll.AddChild(columns);
        void Populate()
        {
            foreach (var child in columns.GetChildren()) { columns.RemoveChild(child); child.QueueFree(); }
            var pet = State.User?.IntelligentCreatures.FirstOrDefault(pet => PetCompanions.Family(pet.PetType) == family);
            if (pet == null) { scroll.Hide(); return; }
            // 只构造详情投影，真实宠物仍保存于原拥有列表，不制造可交易的背包实物。
            var info = new ItemInfo { Name = $"{pet.CustomName}·{PetCompanions.Level(pet.PetType)}级", Type = ItemType.Pets,
                Shape = (short)pet.PetType, Weight = 1, RequiredClass = (RequiredClass)31, RequiredGender = RequiredGender.Male | RequiredGender.Female,
                ToolTip = "随行拾物的伙伴，装备后生效。" };
            AddItemTooltipColumn(columns, new UserItem(info), "宠物详情");
        }
        scroll.ContentRevision = () => State.SocialRevision; scroll.RefreshContent = Populate; Populate(); return scroll;
    }

}

public partial class Main
{
    private void ToggleMount()
    {
        if (State.Me?.Dead != false || Environment.TickCount64 < mountToggleAt) return;
        mountToggleAt = Environment.TickCount64 + 800;
        Send(new C.Chat { Message = "@骑乘" });
    }
    private void RefreshMountShortcut()
    {
        if (mountShortcut == null) return;
        var riding = State.Me?.RidingMount == true;
        mountShortcut.Disabled = State.Me?.Dead != false || State.User?.Equipment.ElementAtOrDefault((int)EquipmentSlot.Mount) == null;
        mountShortcut.TooltipText = mountShortcut.Disabled ? "骑乘：请先装备坐骑。" : riding ? "下马" : "骑乘";
        mountShortcut.SetPressedNoSignal(riding);
    }
}
