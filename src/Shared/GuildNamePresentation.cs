public static class GuildNamePresentation
{
    public const int NameSize = 11, GuildSize = 9;
    public static string Colour(int level) => level switch
    {
        2 => "a7cb8a", 3 => "58c885", 4 => "4fc6c3", 5 => "6faeff", 6 => "b08bff",
        7 => "d888ef", 8 => "f3ad57", 9 => "ffd56b", _ => "c0c0c0"
    };
}
namespace ClientPackets
{
    public sealed class GuildLevelPresentationRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.GuildLevelPresentationRequest;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) { }
        protected override void WritePacket(BinaryWriter writer) { }
    }
}
namespace ServerPackets
{
    public sealed class ObjectGuildLevel : Packet
    {
        public override short Index => (short)ServerPacketIds.ObjectGuildLevel;
        public override bool Observable => false;
        public uint ObjectID;
        public byte Level;
        protected override void ReadPacket(BinaryReader reader) { ObjectID = reader.ReadUInt32(); Level = reader.ReadByte(); }
        protected override void WritePacket(BinaryWriter writer) { writer.Write(ObjectID); writer.Write(Level); }
    }
}
