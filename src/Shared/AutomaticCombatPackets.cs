public readonly record struct AutomaticCombatTarget(uint ObjectID, uint ControllerID, bool CanAttack, bool OwnedByOthers);

namespace ClientPackets
{
    public sealed class AutomaticCombatRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.AutomaticCombatRequest;
        public override bool Observable => false;
        public bool Enabled;
        protected override void ReadPacket(BinaryReader reader) => Enabled = reader.ReadBoolean();
        protected override void WritePacket(BinaryWriter writer) => writer.Write(Enabled);
    }
}

namespace ServerPackets
{
    public sealed class AutomaticCombatTargets : Packet
    {
        public const int Limit = 512;
        public override short Index => (short)ServerPacketIds.AutomaticCombatTargets;
        public override bool Observable => false;
        public int MapIndex;
        public List<AutomaticCombatTarget> Targets = new();
        protected override void ReadPacket(BinaryReader reader)
        {
            MapIndex = reader.ReadInt32(); var count = reader.ReadUInt16();
            if (count > Limit) throw new InvalidDataException("挂机目标信息超限。");
            Targets = new(count);
            for (var i = 0; i < count; i++) Targets.Add(new(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadBoolean(), reader.ReadBoolean()));
        }
        protected override void WritePacket(BinaryWriter writer)
        {
            if (Targets.Count > Limit) throw new InvalidDataException("挂机目标信息超限。");
            writer.Write(MapIndex); writer.Write((ushort)Targets.Count);
            foreach (var target in Targets) { writer.Write(target.ObjectID); writer.Write(target.ControllerID); writer.Write(target.CanAttack); writer.Write(target.OwnedByOthers); }
        }
    }
}
