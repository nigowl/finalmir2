using Client.MirObjects;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    // 只修订已核对的原版人物；自定义外观不在开服时自动改写。
    private static readonly (int Id, string Script, string Name, ushort Before, ushort After)[] NpcAppearanceRevision =
    [
        (8, "BichonProvince/BorderVillage/Drapery", "张大婶", 7, 4),
        (36, "BichonProvince/BichonWall/Materials", "郑货商", 3, 23),
        (81, "WoomyonWoods/Castle-GI/Jewellery", "莫大娘", 5, 6),
        (99, "WoomyonWoods/TaoistVillage/Apprentice2", "小道童", 19, 78),
        (100, "WoomyonWoods/TaoistVillage/Apprentice3", "小道童", 19, 20),
        (101, "WoomyonWoods/TaoistVillage/Apprentice4", "小道童", 19, 95),
        (102, "WoomyonWoods/TaoistVillage/Apprentice5", "小道童", 19, 25),
        (103, "WoomyonWoods/TaoistVillage/Apprentice6", "小道童", 19, 28),
        (106, "WoomyonWoods/TaoistVillage/Apprentice8", "小道童", 21, 29),
        (107, "WoomyonWoods/TaoistVillage/Apprentice9", "小道童", 21, 120),
        (108, "WoomyonWoods/TaoistVillage/Apprentice10", "小道童", 21, 83),
        (109, "WoomyonWoods/TaoistVillage/Apprentice11", "小道童", 21, 118),
        (110, "WoomyonWoods/TaoistVillage/Apprentice12", "小道童", 21, 180),
        (136, "SerpentValley/Village/Crafting", "韦巧娘", 7, 4),
        (160, "MongchonProvince/MudWall/Lottery", "柴有福", 3, 23),
        (164, "MongchonProvince/MudWall/MonDelegate", "穆使者", 16, 200),
        (168, "MongchonProvince/SabukWall/Weaponsmith", "卞铁匠", 0, 93),
        (175, "MongchonProvince/SabukWall/Necklace", "孙大娘", 6, 13),
        (177, "MongchonProvince/SabukWall/Blacksmith1", "曹铁匠", 0, 217),
        (204, "PrajnaIsland/TrustMerchant", "纪掌柜", 2, 25),
        (214, "PastBichon/Potion", "龚药师", 30, 23),
        (220, "PastBichon/RightEscort", "右护卫马忠", 27, 26),
        (248, "BichonProvince/Event/MissMi-EM000", "米姑娘", 81, 151),
        (249, "BichonProvince/Event/MissRe-EM000", "任姑娘", 81, 183),
        (266, "GM/GM-Potion", "药草使者", 5, 23),
        (274, "GM/GM-Awakening", "觉醒使者", 0, 93),
        (275, "GM/GM-Manager", "总管事", 0, 181),
        (276, "CraftingPortal/Bichon", "巧匠村传送阵", 0, 239),
        (277, "CraftingPortal/Border", "巧匠村传送阵", 0, 239),
        (280, "CraftingPortal/CastleGI", "巧匠村传送阵", 0, 239),
        (284, "TravellingMerchant", "戴行商", 94, 160),
        (300, "GM/GM-Teleporter", "传送使者", 10, 20),
        (302, "BichonProvince/BorderVillage/Materials", "黎货商", 3, 10),
        (352, "GuildTerritory/GA6/GTPeddler-GA6", "领地货郎", 3, 10),
        (371, "GuildTerritory/GA9/GTTeleporter-GA9", "领地传送使", 15, 20),
        (386, "BichonProvince/BichonWall/IcemanStatue", "约翰·施瓦茨", 125, 132),
        (387, "MongchonProvince/MudWall/盟重日常委托", "盟重日常使者", 8, 210),
        (388, "CityTravel/边境村", "边境驿卒", 15, 20),
        (389, "CityTravel/比奇城", "比奇驿官", 52, 200),
        (390, "CityTravel/沃玛营地", "林地向导", 9, 28),
        (391, "CityTravel/奇隆城", "奇隆驿商", 16, 181),
        (392, "CityTravel/石桥山谷", "石桥引路人", 22, 160),
        (393, "CityTravel/道馆", "道馆行脚道人", 24, 209),
        (394, "CityTravel/毒蛇山谷", "蛇谷探路人", 18, 201),
        (395, "CityTravel/盟重土城", "土城军驿使", 8, 201),
        (396, "CityTravel/般若岛", "般若渡船泊主", 1, 180),
        (397, "CityTravel/雪原山谷", "雪岭引路人", 177, 178),
        (398, "Heroes/MengchongHeroGuide", "英雄使者", 8, 159),
        (399, "Appraisal/MengchongAppraiser", "玄鉴先生", 8, 83),
        (400, "Guilds/SiegeClerk", "司戎长老", 8, 27),
        (401, "Companions/MengchongPetStore", "灵兽商人", 8, 12),
        (402, "Companions/MengchongStable", "盟重马倌", 8, 160),
    ];

    public int PrepareNpcAppearances()
    {
        var changes = new List<(NPCInfo Npc, ushort Before, ushort After)>();
        foreach (var revision in NpcAppearanceRevision)
        {
            var npc = World.NPCInfoList.SingleOrDefault(npc => npc.Index == revision.Id);
            if (npc == null || npc.FileName.Replace('\\', '/') != revision.Script || npc.Name != revision.Name) continue;
            if (npc.Image == revision.After) continue;
            if (npc.Image != revision.Before) throw new InvalidDataException("人物外观已自定义，未覆盖：" + npc.Name);
            var library = $"NPC/{revision.After:00}";
            // 覆盖实际两组待机，防止静态预览正常而轮到手势时消失。
            foreach (var frame in assets.Decoder.FrameDefinitions(library).Frames.Where(pair => pair.Key is MirAction.Standing or MirAction.Harvest).Select(pair => pair.Value))
                for (var direction = 0; direction < 3; direction++)
                for (var step = 0; step < frame.Count; step++)
                {
                    var index = frame.Start + direction * frame.OffSet + step;
                    var bytes = assets.Decoder.Frame(library, index);
                    if (System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes) <= 0 || System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(2)) <= 0)
                        throw new InvalidDataException($"人物素材帧缺失：{library}/{index}。");
                }
            changes.Add((npc, npc.Image, revision.After));
        }
        if (changes.Count == 0) return 0;
        Commit("npc-appearances", () => { foreach (var change in changes) change.Npc.Image = change.After; },
            () => { foreach (var change in changes) change.Npc.Image = change.Before; });
        return changes.Count;
    }
}
