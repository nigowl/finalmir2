using Crystal.Native;
using S = ServerPackets;

internal static class MapConnectionChecks
{
    public static void Run(Action<bool, string> check)
    {
        var state = new GameState();
        check(!state.RequestMapDetails(), "未进图就请求地图连接资料");
        state.Apply(new S.MapInformation { MapIndex = 1 });
        state.Apply(new S.UserInformation { ObjectID = 1, Inventory = [], Equipment = new UserItem[14], QuestInventory = [], Magics = [] });
        check(state.RequestMapDetails() && !state.RequestMapDetails(), "地图资料重复请求");
        var info = new ClientMapInfo { Width = 60, Height = 40, Movements = [new() { Title = "出口", Location = new(3, 9), Destination = 2 }] };
        state.Apply(new S.NewMapInfo { MapIndex = 1, Info = info });
        state.Apply(new S.MapChanged { MapIndex = 2 });
        check(state.MapDetails[1].Movements.Single().Location == new System.Drawing.Point(3, 9) && state.RequestMapDetails(), "切图丢失原图连接点或未请求新图");
        state.Apply(new S.LogOutSuccess { Characters = [] });
        check(state.MapDetails.ContainsKey(1), "同连接换角清除了服务端不再重发的地图资料");
        state.Reset();
        check(state.MapDetails.Count == 0, "重连保留旧版本地图连接资料");
        state.Apply(new S.MapInformation { MapIndex = 1 });
        state.Apply(new S.UserInformation { ObjectID = 1, Inventory = [], Equipment = new UserItem[14], QuestInventory = [], Magics = [] });
        check(state.RequestMapDetails(), "新连接未重新请求相同地图");
    }
}
