using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private readonly Dictionary<int, (int ItemIndex, ushort Count)[]> sentQuestRewards = new();

    internal bool TrySelectQuestReward(QuestInfo quest, int index, out QuestItemReward reward)
    {
        reward = null;
        var current = quest.EnabledSelectRewardsFor(this).ToArray();
        if (!sentQuestRewards.TryGetValue(quest.Index, out var sent) ||
            !sent.SequenceEqual(current.Select(item => (item.Item.Index, item.Count))))
        {
            // 原包只有选项下标，旧列表失效后必须先刷新，不能将旧下标映射到另一件奖励。
            Connection.SentQuestInfo.Remove(quest);
            CheckQuestInfo(quest);
            ReceiveChat("职业设置或任务奖励已更新，请重新确认奖励。", ChatType.System);
            return false;
        }
        if (current.Length == 0) return index == -1;
        if (index < 0 || index >= sent.Length) return false;
        reward = current[index];
        return true;
    }

    public void RefreshClassAvailability()
    {
        InvalidatePublicShop();
        ReadPublicShop();
        // 即时更新展示，但保留旧选择映射，让已经发出的交付请求先安全失败。
        foreach (var quest in Connection.SentQuestInfo.ToArray())
            Enqueue(new S.NewQuestInfo { Info = quest.CreateClientQuestInfo(this) });
        ResetStorageUnlock();
        NPCPage = null;
        NPCSuccess.Clear();
        CanCreateHero = false;
        Enqueue(new S.NPCResponse { Page = new List<string>() });
    }

    internal void RefreshQuestRewardAvailability(Spell spell)
    {
        if (Connection == null) return;

        // 先发新展示但保留旧下标映射；旧奖励点击到达时会被拒绝并触发一次安全刷新。
        foreach (var quest in Connection.SentQuestInfo.Where(quest => quest.FixedRewards.Concat(quest.SelectRewards)
            .Any(reward => reward.Item.Type == ItemType.Book && reward.Item.Shape == (short)spell)))
            Enqueue(new S.NewQuestInfo { Info = quest.CreateClientQuestInfo(this) });
    }
}
