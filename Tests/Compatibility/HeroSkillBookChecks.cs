using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

internal static class HeroSkillBookChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
    }
    private sealed class Hero(HeroInfo info, Player owner) : HeroObject(info, owner)
    {
        protected override void Load(CharacterInfo value, MirConnection connection)
        { Info = value; HInfo = (HeroInfo)value; Info.Mount = new MountInfo(this); Stats = new Stats(); }
        public override void Broadcast(Packet packet) { }
    }
    internal static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var items = world.ItemInfoList; var magics = world.MagicInfoList;
        var previous = DatabaseStorage.Current; var enabled = Settings.AutoLearnSkills; var cwd = Directory.GetCurrentDirectory();
        var paths = new ProjectPaths(data: Path.Combine(Path.GetTempPath(), "mir2-hero-books-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            DatabaseStorage.Current = storage; Directory.SetCurrentDirectory(paths.World); Settings.AutoLearnSkills = false;
            var spells = new[] { Spell.Fencing, Spell.FireBall, Spell.SummonSkeleton, Spell.FatalSword, Spell.Focus };
            world.ItemInfoList = []; world.MagicInfoList = [];
            foreach (var job in Enum.GetValues<MirClass>())
            {
                var spell = spells[(int)job];
                world.MagicInfoList.Add(new MagicInfo { Spell = spell, Name = spell.ToLocalizedString(), Level1 = 19 });
                world.ItemInfoList.Add(new ItemInfo { Index = 100 + (int)spell, Name = spell.ToLocalizedString(), Type = ItemType.Book,
                    Shape = (short)spell, RequiredAmount = 19, RequiredClass = (RequiredClass)(1 << (int)job),
                    RequiredGender = RequiredGender.Male | RequiredGender.Female, Bind = BindMode.NoHero | BindMode.DontSell });
            }
            var unknown = new ItemInfo { Index = 800, Type = ItemType.Book, Shape = 250, Bind = BindMode.NoHero };
            var missing = new ItemInfo { Index = 801, Type = ItemType.Book, Shape = (short)Spell.Slaying, Bind = BindMode.NoHero };
            var potion = new ItemInfo { Index = 802, Type = ItemType.Potion, Shape = (short)Spell.Fencing, Bind = BindMode.NoHero };
            world.ItemInfoList.AddRange([unknown, missing, potion]); world.MagicInfoList.Add(new MagicInfo { Spell = (Spell)250, Name = "未知技能" });
            var definitions = new WorldDefinitions(paths, null!);
            check(definitions.PrepareHeroSkillBooks() == 5, "英雄技能书修复未覆盖五职业实际实现");
            check(world.ItemInfoList.Take(5).All(book => book.Bind == BindMode.DontSell), "修复英雄限制改动了其他绑定位");
            check(new[] { unknown, missing, potion }.All(book => book.Bind == BindMode.NoHero), "放开未知技能、缺失定义或非书籍物品");
            var backupCount = Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length;
            check(definitions.PrepareHeroSkillBooks() == 0 && Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length == backupCount,
                "重复修复仍写入或产生新备份");
            foreach (var job in Enum.GetValues<MirClass>())
            {
                var owner = new Player { Info = new CharacterInfo { Level = 60 }, Account = new AccountInfo { Gold = 123 }, Stats = new Stats() };
                owner.Info.Mount = new MountInfo(owner);
                var hero = new Hero(new HeroInfo(new ClientPackets.NewHero { Class = job, Gender = MirGender.Male, Name = "手动学书验证" })
                    { Level = 18, HP = 100, MP = 100, Inventory = [] }, owner) { CurrentMap = new Map(new MapInfo()) };
                owner.Hero = hero;
                var book = world.ItemInfoList[(int)job];
                var item = owner.Info.Inventory[6] = new UserItem(book) { UniqueID = (ulong)(500 + (int)job), Count = 2 };
                hero.UseItem(item.UniqueID);
                check(hero.Info.Magics.Count == 0 && item.Count == 2 && !owner.Packets.OfType<S.UseItem>().Last().Success, "英雄学书绕过等级：" + job);
                hero.Level = 19; hero.UseItem(item.UniqueID);
                check(hero.Info.Magics.Single().Spell == spells[(int)job] && item.Count == 1 && owner.Packets.OfType<S.UseItem>().Last().Success &&
                    owner.Packets.OfType<S.NewMagic>().Last().Hero && owner.Info.Magics.Count == 0 && owner.Account.Gold == 123,
                    "五职业英雄手动学书未通过原共用背包/技能回执：" + job);
                hero.UseItem(item.UniqueID);
                check(item.Count == 1 && !owner.Packets.OfType<S.UseItem>().Last().Success, "英雄重复学书消耗资产：" + job);
            }
        }
        finally
        {
            world.ItemInfoList = items; world.MagicInfoList = magics; DatabaseStorage.Current = previous;
            Settings.AutoLearnSkills = enabled; Directory.SetCurrentDirectory(cwd);
        }
    }
}
