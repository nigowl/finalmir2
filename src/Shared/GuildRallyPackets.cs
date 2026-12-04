namespace ClientPackets
{
    public sealed class GuildRallyRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.GuildRallyRequest;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) { }
        protected override void WritePacket(BinaryWriter writer) { }
    }
    public sealed class GuildRallyResponse : Packet
    {
        public override short Index => (short)ClientPacketIds.GuildRallyResponse;
        public override bool Observable => false;
        public Guid Token;
        public bool Accept;
        protected override void ReadPacket(BinaryReader reader) { Token = new Guid(reader.ReadBytes(16)); Accept = reader.ReadBoolean(); }
        protected override void WritePacket(BinaryWriter writer) { writer.Write(Token.ToByteArray()); writer.Write(Accept); }
    }
}
namespace ServerPackets
{
    public sealed class GuildRallyInvitation : Packet
    {
        public override short Index => (short)ServerPacketIds.GuildRallyInvitation;
        public override bool Observable => false;
        public Guid Token;
        public string Caller = "", Guild = "", MapTitle = "";
        public int MapIndex, RemainingMilliseconds;
        protected override void ReadPacket(BinaryReader reader)
        { Token = new Guid(reader.ReadBytes(16)); Caller = reader.ReadString(); Guild = reader.ReadString(); MapTitle = reader.ReadString(); MapIndex = reader.ReadInt32(); RemainingMilliseconds = reader.ReadInt32(); }
        protected override void WritePacket(BinaryWriter writer)
        { writer.Write(Token.ToByteArray()); writer.Write(Caller); writer.Write(Guild); writer.Write(MapTitle); writer.Write(MapIndex); writer.Write(RemainingMilliseconds); }
    }
}
