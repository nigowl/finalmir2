using Mir2.Hosting;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class HeroSkillReloadFixture
{
    internal static readonly Spell[] Selected = [Spell.Fencing, Spell.FireBall, Spell.SummonSkeleton, Spell.FatalSword, Spell.Focus];
    internal static readonly Spell[] Existing = [Spell.Slaying, Spell.GreatFireBall, Spell.Poisoning, Spell.DoubleSlash, Spell.DoubleShot];
    internal static string Account(MirClass job) => "Reload" + job;
    internal static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-adventure.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离英雄技能版本。");
        using var gate = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new Server.ConsoleHost.SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Settings.Load(); var world = Envir.Main;
        if (!world.LoadDB()) throw new InvalidDataException("隔离版本读取失败。");
        world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
        var map = world.MapInfoList.Single(map => map.FileName == "3");
        var point = map.SafeZones.First().Location;
        foreach (var job in Enum.GetValues<MirClass>())
        {
            if (world.AccountList.Any(account => account.AccountID == Account(job))) throw new InvalidDataException("英雄夹具已存在。");
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = Account(job), Password = "Native123", Gold = 12345,
                CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "补学验证" + job.ToLocalizedString(), AccountInfo = account,
                Class = job, Gender = MirGender.Male, Level = 55, HP = 10000, MP = 10000, Inventory = new UserItem[80],
                CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow,
                CurrentMapIndex = map.Index, BindMapIndex = map.Index, CurrentLocation = point, BindLocation = point,
                Heroes = new HeroInfo[5], MaximumHeroCount = 5, HeroSpawned = true, PMode = PetMode.MoveOnly };
            var hero = new HeroInfo(new ClientPackets.NewHero { Name = "补学英雄" + job.ToLocalizedString(), Class = job, Gender = MirGender.Male })
                { Index = ++world.NextHeroID, Level = 55, HP = 10000, MP = 10000, Inventory = [], CurrentMapIndex = map.Index, CurrentLocation = point };
            hero.Magics.Add(new UserMagic(Existing[(int)job]) { Level = 2, Experience = 123, Key = 20 });
            var book = world.ItemInfoList.First(item => item.Type == ItemType.Book && item.Shape == (short)Selected[(int)job]);
            role.Inventory[6] = world.CreateFreshItem(book); role.Inventory[6].Count = 2;
            role.Heroes[0] = hero; role.CurrentHeroIndex = hero.Index;
            account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role); world.HeroList.Add(hero);
        }
        Settings.AutoLearnSkills = true;
        Settings.AutoLearnWarriorSkills = [Selected[0]]; Settings.AutoLearnWizardSkills = [Selected[1]]; Settings.AutoLearnTaoistSkills = [Selected[2]];
        Settings.AutoLearnAssassinSkills = [Selected[3]]; Settings.AutoLearnArcherSkills = [Selected[4]]; Settings.Save();
        world.SaveDB(); world.SaveAccounts(); DatabaseStorage.Current = null;
        Console.WriteLine("PASS isolated five-class hero reload fixture using actual version skill books and definitions.");
    }
}
