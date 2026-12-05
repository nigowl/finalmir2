namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    private static string PreviousPetStoreScript => "[@MAIN]\n#SAY\n这些小家伙只陪伴和拾取，不参与攻击。\n灵契双击即可获得并装备，同类仅能持有一只。\n宠物1至9级，拾取间隔由1秒降至0.2秒；每级生命+10、魔力+5。\n<买入 宠物/@BUY>  <卖出 灵契/@SELL>\n<升级 当前宠物/@pet-upgrade>  <出售 当前宠物/@pet-sell>\n[@pet-upgrade]\n#SAY\n请先装备宠物，升级花费为当前等级×10000金币。\n<确认升级/@pet-upgrade-confirm>  <返回/@MAIN>\n[@pet-upgrade-confirm]\n#ACT\nCOMPANIONCARE PETUPGRADE\n[@pet-sell]\n#SAY\n出售当前宠物不可撤销，返还基础价格及累计升级费用的一半。\n<确认出售/@pet-sell-confirm>  <返回/@MAIN>\n[@pet-sell-confirm]\n#ACT\nCOMPANIONCARE PETSELL\n[Types]\n36\n[Trade]\n灵鸡灵契\n梅花鹿灵契\n";
    private static string PreviousMountStoreScript => "[@MAIN]\n#SAY\n青骢马已备鞍具，双击装备后，右键坐骑格或@骑乘上马。\n坐骑共9阶，每阶增加5点生命和5点背包负重。\n<买入 坐骑/@BUY>  <卖出 坐骑/@SELL>  <修理 坐骑/@REPAIR>\n<进阶 当前坐骑/@mount-upgrade>\n[@mount-upgrade]\n#SAY\n请先装备完好的青骢马，进阶花费为当前阶数×10000金币。\n原唯一编号、配件、强化和剩余耐久保持；最高9阶。\n<确认进阶/@mount-upgrade-confirm>  <返回/@MAIN>\n[@mount-upgrade-confirm]\n#ACT\nCOMPANIONCARE MOUNTUPGRADE\n[Types]\n19\n[Trade]\n" + PetCompanions.MountItemName(1) + "\n";
    private static string PetStoreScript => """
        [@MAIN]
        #SAY
        带个小家伙上路吧，装备好就会跟着你拾东西。
        它们能养到9级，每升一级，每秒就多恢复5点生命和魔力。
        <买入 宠物/@BUY>  <卖出 灵契/@SELL>
        <升级 当前宠物/@pet-upgrade>  <出售 当前宠物/@pet-sell>
        [@pet-upgrade]
        #SAY
        请先装备宠物。金币：当前等级×10000。
        宠物碎片：当前等级×10；1升2级需10片，之后每级多10片。
        <确认升级/@pet-upgrade-confirm>  <返回/@MAIN>
        [@pet-upgrade-confirm]
        #ACT
        COMPANIONCARE PETUPGRADE
        [@pet-sell]
        #SAY
        出售后返还购买及升级金币的一半，不返还碎片。
        <确认出售/@pet-sell-confirm>  <返回/@MAIN>
        [@pet-sell-confirm]
        #ACT
        COMPANIONCARE PETSELL
        [Types]
        36
        [Trade]
        """ + "\n" + string.Join("\n", PetCompanions.PetNames.Select(name => name + "灵契")) + "\n";
    private static string MountStoreScript => """
        [@MAIN]
        #SAY
        鞍具都备好了。挑好坐骑装备上，点左下角的骑乘按钮就能上路。
        坐骑最高9阶；每阶每秒恢复生命、魔力各5点。
        <买入 坐骑/@BUY>  <卖出 坐骑/@SELL>  <修理 坐骑/@REPAIR>
        <进阶 当前坐骑/@mount-upgrade>
        [@mount-upgrade]
        #SAY
        请先装备坐骑。金币：当前阶数×10000。
        坐骑碎片：当前阶数×10；1升2阶需10片，之后每阶多10片。
        最多能养到9阶，进阶后还是原来那匹，忠诚和配件都留着。
        <确认进阶/@mount-upgrade-confirm>  <返回/@MAIN>
        [@mount-upgrade-confirm]
        #ACT
        COMPANIONCARE MOUNTUPGRADE
        [Types]
        19
        [Trade]
        """ + "\n" + string.Join("\n", Enumerable.Range(0, PetCompanions.MountNames.Length).Select(family => PetCompanions.MountItemName(1, family))) + "\n";
}
