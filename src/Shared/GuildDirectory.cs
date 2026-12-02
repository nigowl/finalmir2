namespace Mir2;

public sealed record GuildListing(int Id, string Name, int Level, int Members, int Capacity, string Leader, string Recruiter);
public sealed record GuildDirectory(GuildListing[] Items, int Total, int Page, int PageSize, int RequiredLevel, string[] CreationCosts);
