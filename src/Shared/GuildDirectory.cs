namespace Mir2;

public sealed record GuildListing(int Id, string Name, int Level, int Members, int Capacity, string Leader, string Recruiter);
public sealed record GuildDirectory(GuildListing[] Items, int Total, int Page, int PageSize, int RequiredLevel, string[] CreationCosts);

public static class GuildRecruitment
{
    public static string Application(string name) => $"申请加入「{name}」。";
    public static bool IsApplication(string text, string name) => string.Equals(text.Trim(), Application(name), StringComparison.Ordinal);
}
