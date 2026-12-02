namespace ClientPackets
{
    public sealed class OfflineHostingRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.OfflineHostingRequest;
        public override bool Observable => false;
        public bool Enabled;
        protected override void ReadPacket(BinaryReader reader) => Enabled = reader.ReadBoolean();
        protected override void WritePacket(BinaryWriter writer) => writer.Write(Enabled);
    }
    public sealed class OfflineHostingClaim : Packet
    {
        public override short Index => (short)ClientPacketIds.OfflineHostingClaim;
        public override bool Observable => false;
        public string Account = "", Token = "";
        protected override void ReadPacket(BinaryReader reader) { Account = reader.ReadString(); Token = reader.ReadString(); }
        protected override void WritePacket(BinaryWriter writer) { writer.Write(Account); writer.Write(Token); }
    }
}
namespace ServerPackets
{
    public sealed class OfflineHostingStatus : Packet
    {
        public override short Index => (short)ServerPacketIds.OfflineHostingStatus;
        public override bool Observable => false;
        public bool Enabled;
        public bool CanEnable;
        public int MaxHours, MaxOnline;
        public string Reason = "";
        protected override void ReadPacket(BinaryReader reader) { Enabled = reader.ReadBoolean(); CanEnable = reader.ReadBoolean(); MaxHours = reader.ReadInt32(); MaxOnline = reader.ReadInt32(); Reason = reader.ReadString(); }
        protected override void WritePacket(BinaryWriter writer) { writer.Write(Enabled); writer.Write(CanEnable); writer.Write(MaxHours); writer.Write(MaxOnline); writer.Write(Reason); }
    }
}
