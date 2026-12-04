#nullable enable
namespace Mir2.Companions;

public sealed record CompanionGuildPreferences
{
    public string Mode { get; set; } = "off";
    public string Name { get; set; } = "";
    public string RankTemplate { get; set; } = "guild";
    public bool Siege { get; set; }
}

public sealed record KnownGuildPlan(string Action, string Name, string Member, string Reason,
    bool InvitationsEnabled, KnownGoal? Goal = null, uint[]? Targets = null, KnownGuildMaintenance? Maintenance = null);
public sealed record KnownGuildMaintenance(string Guild, string Template, string[] Notice, string[] Remove);
