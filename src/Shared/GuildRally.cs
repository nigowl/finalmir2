public static class GuildRally
{
    public const short Shape = 1001;
    public const uint Price = 50000;
    public const int Lifetime = 30000, Cooldown = 60000;
    public const string Name = "穿云箭";
    public const string Description = "一支穿云，千军来会。使用后升空绽放烟花，邀请在线行会成员在30秒内确认传送到身旁。全会共用60秒冷却，禁传地图不可使用。";
    public static bool IsItem(ItemInfo item) => item?.Type == ItemType.Scroll && item.Shape == Shape;
}
