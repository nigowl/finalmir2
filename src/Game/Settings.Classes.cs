namespace Server;

public static partial class Settings
{
    public static RequiredClass EnabledClasses =>
        (AllowCreateWarrior ? RequiredClass.Warrior : 0) |
        (AllowCreateWizard ? RequiredClass.Wizard : 0) |
        (AllowCreateTaoist ? RequiredClass.Taoist : 0) |
        (AllowCreateAssassin ? RequiredClass.Assassin : 0) |
        (AllowCreateArcher ? RequiredClass.Archer : 0);

    public static bool IsItemEnabled(ItemInfo item) => item != null &&
        (item.RequiredClass == RequiredClass.None || (item.RequiredClass & EnabledClasses) != 0);

    public static bool CanCreateHeroClass(MirClass role) => CanCreateClass(role) &&
        (byte)role < Hero_CanCreateClass.Length && Hero_CanCreateClass[(byte)role];

    public static bool CanCreateClass(MirClass role) => role switch
    {
        MirClass.Warrior => AllowCreateWarrior,
        MirClass.Wizard => AllowCreateWizard,
        MirClass.Taoist => AllowCreateTaoist,
        MirClass.Assassin => AllowCreateAssassin,
        MirClass.Archer => AllowCreateArcher,
        _ => false
    };
}
