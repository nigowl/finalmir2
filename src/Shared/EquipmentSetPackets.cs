namespace ClientPackets
{
    public sealed class EquipmentSetsRequest : Packet
    {
        public override short Index => (short)ClientPacketIds.EquipmentSetsRequest;
        public override bool Observable => false;
        protected override void ReadPacket(BinaryReader reader) { }
        protected override void WritePacket(BinaryWriter writer) { }
    }
}

namespace ServerPackets
{
    public sealed class EquipmentSetsChanged : Packet
    {
        public override short Index => (short)ServerPacketIds.EquipmentSetsChanged;
        public override bool Observable => false;
        public EquipmentSetCatalog Catalog = new();
        protected override void ReadPacket(BinaryReader reader)
        {
            var count = reader.ReadByte();
            if (count > EquipmentSets.MaximumSets) throw new InvalidDataException("套装数量超限。");
            Catalog = new() { Sets = new EquipmentSetDefinition[count] };
            for (var i = 0; i < count; i++)
            {
                var set = new EquipmentSetDefinition { Id = reader.ReadInt32(), Name = reader.ReadString(), Enabled = reader.ReadBoolean() };
                if (set.Name.Length > 32) throw new InvalidDataException("套装名称超限。");
                var items = reader.ReadByte();
                if (items > EquipmentSets.MaximumItems) throw new InvalidDataException("套装成员超限。");
                set.Items = Enumerable.Range(0, items).Select(_ => reader.ReadInt32()).ToArray();
                var bonuses = reader.ReadByte();
                if (bonuses > 3) throw new InvalidDataException("套装奖励超限。");
                set.Bonuses = new EquipmentSetBonus[bonuses];
                for (var j = 0; j < bonuses; j++)
                {
                    var bonus = new EquipmentSetBonus { Pieces = reader.ReadByte(), Effects = (SpecialItemMode)reader.ReadInt16() };
                    var stats = reader.ReadByte();
                    if (stats > EquipmentSets.BasicStats.Length + 1) throw new InvalidDataException("套装属性超限。");
                    for (var k = 0; k < stats; k++) bonus.Stats[(Stat)reader.ReadByte()] = reader.ReadInt32();
                    set.Bonuses[j] = bonus;
                }
                Catalog.Sets[i] = set;
            }
        }
        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(checked((byte)Catalog.Sets.Length));
            foreach (var set in Catalog.Sets)
            {
                writer.Write(set.Id); writer.Write(set.Name); writer.Write(set.Enabled); writer.Write(checked((byte)set.Items.Length));
                foreach (var item in set.Items) writer.Write(item);
                writer.Write(checked((byte)set.Bonuses.Length));
                foreach (var bonus in set.Bonuses)
                {
                    writer.Write(checked((byte)bonus.Pieces)); writer.Write((short)bonus.Effects); writer.Write(checked((byte)bonus.Stats.Values.Count));
                    foreach (var stat in bonus.Stats.Values) { writer.Write((byte)stat.Key); writer.Write(stat.Value); }
                }
            }
        }
    }
}
