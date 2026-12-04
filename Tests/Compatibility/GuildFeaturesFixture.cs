using Server;
using Mir2.Hosting;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class GuildFeaturesFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-heroes.presentation.", StringComparison.Ordinal)) throw new InvalidOperationException("行会验证仅允许隔离版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            var world = Envir.Main;
            if (!world.LoadDB()) throw new InvalidDataException("无法读取隔离行会版本。"); world.LoadAccounts(); world.LoadGuilds();
            var arrow = world.ItemInfoList.Single(GuildRally.IsItem);
            var caller = world.CharacterList.Single(character => character.Name == "NativeGuildLead");
            caller.Inventory[6] = world.CreateFreshItem(arrow); caller.Inventory[6].Count = 5;
            foreach (var name in new[] { "NativeGuildLead", "TradeRight" }) world.CharacterList.Single(character => character.Name == name).AccountInfo.Gold = 500000;
            world.SaveAccounts();
            Console.WriteLine("PASS 隔离行会夹具：原账号和行会保留，测试会长准备5支穿云箭，两角各50万金币。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
