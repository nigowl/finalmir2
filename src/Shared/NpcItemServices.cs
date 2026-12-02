namespace ClientPackets
{
    public sealed class NpcItemService : Packet
    {
        public override short Index => (short)ClientPacketIds.NpcItemService;
        public int RequestId;
        public uint NpcID;
        public ulong UniqueID;
        public PanelType Service;
        public AwakeType AwakeType;
        public ulong[] Materials = [];
        protected override void ReadPacket(BinaryReader reader)
        { RequestId = reader.ReadInt32(); NpcID = reader.ReadUInt32(); UniqueID = reader.ReadUInt64(); Service = (PanelType)reader.ReadByte(); AwakeType = (AwakeType)reader.ReadByte();
            var count = reader.ReadByte(); if (count > 16) throw new InvalidDataException("升级材料不能超过16格。");
            Materials = new ulong[count]; for (var i = 0; i < count; i++) Materials[i] = reader.ReadUInt64(); }
        protected override void WritePacket(BinaryWriter writer)
        { writer.Write(RequestId); writer.Write(NpcID); writer.Write(UniqueID); writer.Write((byte)Service); writer.Write((byte)AwakeType);
            if (Materials.Length > 16) throw new InvalidDataException("升级材料不能超过16格。");
            writer.Write((byte)Materials.Length); foreach (var id in Materials) writer.Write(id); }
    }
}
namespace ServerPackets
{
    // 表示原引擎已完成本次请求处理，不代替原物品/金币/成败回执。
    public sealed class NpcItemServiceResult : Packet
    {
        public override short Index => (short)ServerPacketIds.NpcItemServiceResult;
        public int RequestId;
        public ulong UniqueID;
        public string Message = "";
        protected override void ReadPacket(BinaryReader reader)
        { RequestId = reader.ReadInt32(); UniqueID = reader.ReadUInt64(); Message = reader.ReadString(); }
        protected override void WritePacket(BinaryWriter writer)
        { writer.Write(RequestId); writer.Write(UniqueID); writer.Write(Message); }
    }
}
