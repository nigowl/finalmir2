using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

// 每张委托独立编号；任务目标和奖励仍只引用原QuestInfo，进度和期限仍由角色原存档保存。
public sealed class TownBountyBoard(Envir world)
{
    public const string SnapshotPath = "Server.TownBountyBoard";
    private readonly List<BountyOffer> offers = new();
    private long nextSerial = 1, nextProcess;
    public IReadOnlyList<BountyOffer> Offers => offers;
    public bool Enabled => world.QuestInfoList.Any(quest => quest.TownBounty);

    public void Load()
    {
        offers.Clear(); nextSerial = 1;
        if (!Enabled)
        {
            if (DatabaseStorage.Exists(SnapshotPath)) throw new InvalidDataException("土城悬赏榜存在存档但缺少任务定义，未重置榜单。");
            return;
        }
        if (world.QuestInfoList.Any(quest => quest.TownBounty && (quest.TimeLimitInSeconds != TownBounty.LifetimeSeconds ||
            quest.KillTasks.Count != 1 || quest.KillTasks[0].Monster == null || quest.KillTasks[0].Count == 0 ||
            quest.CarryItems.Count != 0 || quest.ItemTasks.Count != 0 || quest.FlagTasks.Count != 0)))
            throw new InvalidDataException("土城悬赏必须有有效击杀目标及24小时交付期限。");
        foreach (var difficulty in TownBounty.Difficulties.Select((name, i) => (name, Count: TownBounty.OfferCounts[i])))
            if (world.QuestInfoList.Count(quest => quest.TownBounty && quest.Group == TownBounty.Prefix + difficulty.name) <= difficulty.Count)
                throw new InvalidDataException("土城悬赏每档必须保留足够的轮换任务。");
        if (!DatabaseStorage.Exists(SnapshotPath)) { Refill(); return; }
        using var reader = new BinaryReader(DatabaseStorage.OpenRead(SnapshotPath));
        if (reader.ReadInt32() != 1) throw new InvalidDataException("未知的土城悬赏存档格式。");
        nextSerial = reader.ReadInt64(); var count = reader.ReadInt32();
        if (count != TownBounty.OfferCount) throw new InvalidDataException("土城悬赏存档数量不完整。");
        for (var i = 0; i < count; i++) offers.Add(new(reader.ReadInt64(), reader.ReadInt32()));
        if (reader.BaseStream.Position != reader.BaseStream.Length || nextSerial < 1 ||
            offers.Any(offer => offer.Serial <= 0 || offer.Serial >= nextSerial || !world.QuestInfoList.Any(quest => quest.Index == offer.QuestIndex && quest.TownBounty)) ||
            offers.Select(offer => offer.Serial).Distinct().Count() != count || offers.Select(offer => offer.QuestIndex).Distinct().Count() != count)
            throw new InvalidDataException("土城悬赏存档编号或任务引用无效。");
    }

    public byte[] Save()
    {
        if (offers.Count != TownBounty.OfferCount) throw new InvalidDataException("土城悬赏榜单不完整，拒绝保存。");
        using var memory = new MemoryStream();
        using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
        {
            writer.Write(1); writer.Write(nextSerial); writer.Write(offers.Count);
            foreach (var offer in offers) { writer.Write(offer.Serial); writer.Write(offer.QuestIndex); }
        }
        return memory.ToArray();
    }

    private void Refill(int excludedQuest = 0)
    {
        for (var i = 0; i < TownBounty.Difficulties.Length; i++)
        {
            var group = TownBounty.Prefix + TownBounty.Difficulties[i];
            var remaining = TownBounty.OfferCounts[i] - offers.Count(offer => world.QuestInfoList.Single(quest => quest.Index == offer.QuestIndex).Group == group);
            while (remaining-- > 0)
            {
                var candidates = world.QuestInfoList.Where(quest => quest.TownBounty && quest.Group == group && quest.Index != excludedQuest && offers.All(offer => offer.QuestIndex != quest.Index)).ToArray();
                if (candidates.Length == 0) throw new InvalidDataException("土城悬赏缺少可轮换任务。");
                var selected = candidates[world.Random.Next(candidates.Length)];
                offers.Add(new(nextSerial, selected.Index)); nextSerial = checked(nextSerial + 1);
            }
        }
    }

    public bool CanAccept(PlayerObject player, QuestInfo quest) =>
        !player.CurrentQuests.Any(progress => (progress.Info.TownBounty || progress.Info.LegacyTownBounty)) && offers.Any(offer => offer.QuestIndex == quest.Index);

    public bool CheckOffer(PlayerObject player, QuestInfo quest, long serial)
    {
        Expire(player);
        if (player.CurrentQuests.Any(progress => (progress.Info.TownBounty || progress.Info.LegacyTownBounty)))
            player.ReceiveChat("每人同时只能接取一张土城悬赏，请先交付或放弃当前悬赏。", ChatType.System);
        else if (offers.Any(offer => offer.Serial == serial && offer.QuestIndex == quest.Index)) return true;
        else player.ReceiveChat("这张悬赏已被其他玩家接走，榜单已刷新，请重新选择。", ChatType.System);
        Send(player); return false;
    }

    public void Claim(int questIndex, long serial)
    {
        var offer = offers.Single(offer => offer.Serial == serial && offer.QuestIndex == questIndex);
        var before = offers.ToArray(); var priorSerial = nextSerial;
        try { offers.Remove(offer); Refill(questIndex); }
        catch { offers.Clear(); offers.AddRange(before); nextSerial = priorSerial; throw; }
    }

    public void Send(PlayerObject player)
    {
        if (!player.BountyBoardSubscribed) return;
        var active = player.CurrentQuests.FirstOrDefault(quest => quest.Info.TownBounty || quest.Info.LegacyTownBounty);
        player.Enqueue(new ServerPackets.BountyBoardState { Offers = offers.ToArray(), ActiveQuest = active?.Index ?? 0,
            DeadlineUtcTicks = active?.Info.TownBounty != true ? 0 : TownBounty.Deadline(active.StartDateTime).Ticks });
    }

    public void Broadcast()
    {
        foreach (var player in world.Players) Send(player);
    }

    public void Expire(PlayerObject player)
    {
        foreach (var quest in player.CurrentQuests.Where(quest => quest.Info.TownBounty && TownBounty.Deadline(quest.StartDateTime) <= world.Now).ToArray())
        {
            player.AbandonQuest(quest.Index);
            player.ReceiveChat("土城悬赏已超过24小时，委托失效，可重新接取。", ChatType.System);
        }
    }

    public void Process()
    {
        if (!Enabled || world.Time < nextProcess) return;
        nextProcess = world.Time + 1000;
        foreach (var player in world.Players) Expire(player);
    }
}
