#nullable enable
namespace Mir2;

public sealed record GuildRankTemplate(string Key, string Name, string[] Ranks);

public static class GuildRankTemplates
{
    public static readonly GuildRankTemplate[] All =
    [
        new("guild", "行会", ["会长", "副会长", "长老", "精英", "会员"]),
        new("gang", "帮会", ["帮主", "副帮主", "堂主", "香主", "帮众"]),
        new("legion", "军团", ["军团长", "副团长", "统领", "精兵", "士兵"])
    ];
    public static GuildRankTemplate? Find(string key) => All.FirstOrDefault(template => template.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    public static GuildRankOptions Permissions(int rank) => rank switch
    {
        0 => (GuildRankOptions)255,
        1 => GuildRankOptions.CanChangeRank | GuildRankOptions.CanRecruit | GuildRankOptions.CanKick | GuildRankOptions.CanStoreItem |
             GuildRankOptions.CanRetrieveItem | GuildRankOptions.CanChangeNotice | GuildRankOptions.CanActivateBuff,
        2 => GuildRankOptions.CanRecruit | GuildRankOptions.CanStoreItem | GuildRankOptions.CanRetrieveItem | GuildRankOptions.CanChangeNotice,
        3 => GuildRankOptions.CanStoreItem | GuildRankOptions.CanRetrieveItem,
        _ => GuildRankOptions.CanStoreItem
    };
}
