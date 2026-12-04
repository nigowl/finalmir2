namespace ClientPackets
{
    public sealed class ItemFailureRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.ItemFailureRequest;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) { }
        protected override void WritePacket(BinaryWriter writer) { }
    }
}
namespace ServerPackets
{
    public sealed class ItemActionFailure : Packet
    {
        public override short Index => (short)ServerPacketIds.ItemActionFailure;
        public override bool Observable => false;
        public MirGridType Grid;
        public ulong UniqueID;
        public string Reason = "";
        protected override void ReadPacket(BinaryReader reader)
        { Grid = (MirGridType)reader.ReadByte(); UniqueID = reader.ReadUInt64(); Reason = reader.ReadString(); }
        protected override void WritePacket(BinaryWriter writer)
        { writer.Write((byte)Grid); writer.Write(UniqueID); writer.Write(Reason); }
    }
}
