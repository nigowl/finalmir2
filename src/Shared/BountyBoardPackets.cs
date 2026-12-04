namespace ClientPackets
{
    public sealed class BountyBoardRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.BountyBoardRequest;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) { }
        protected override void WritePacket(BinaryWriter writer) { }
    }
    public sealed class AcceptBounty : Packet
    {
        public override short Index => (short)ClientPacketIds.AcceptBounty;
        public override bool Observable => false;
        public long Serial;
        public int QuestIndex;
        protected override void ReadPacket(BinaryReader reader) { Serial = reader.ReadInt64(); QuestIndex = reader.ReadInt32(); }
        protected override void WritePacket(BinaryWriter writer) { writer.Write(Serial); writer.Write(QuestIndex); }
    }
}
namespace ServerPackets
{
    public sealed class BountyBoardState : Packet
    {
        public override short Index => (short)ServerPacketIds.BountyBoardState;
        public override bool Observable => false;
        public BountyOffer[] Offers = [];
        public int ActiveQuest;
        public long DeadlineUtcTicks;
        protected override void ReadPacket(BinaryReader reader)
        {
            var count = reader.ReadByte();
            if (count > TownBounty.OfferCount) throw new InvalidDataException("悬赏榜单数量无效。");
            Offers = new BountyOffer[count];
            for (var i = 0; i < count; i++) Offers[i] = new(reader.ReadInt64(), reader.ReadInt32());
            ActiveQuest = reader.ReadInt32(); DeadlineUtcTicks = reader.ReadInt64();
        }
        protected override void WritePacket(BinaryWriter writer)
        {
            if (Offers.Length > TownBounty.OfferCount) throw new InvalidDataException("悬赏榜单数量无效。");
            writer.Write((byte)Offers.Length);
            foreach (var offer in Offers) { writer.Write(offer.Serial); writer.Write(offer.QuestIndex); }
            writer.Write(ActiveQuest); writer.Write(DeadlineUtcTicks);
        }
    }
}
