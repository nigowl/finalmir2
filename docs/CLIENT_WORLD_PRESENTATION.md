# 世界表现与回归

当前实现集中在`Client.Core/GameState.cs`、`Client/WorldView.*`与`Resources/OriginalActorFrames`；以服务端已确认的位置、动作和死亡权限为基础。

## 现行规则

- 玩家、英雄按实际显示路程累计步态，走/跑分别处理旧尾程及新步长；抵达后停止累加。
- 怪物用真实Walking/Running素材时长作为提示，每步开始冻结有效时钟；位置、帧选择和脚步声共用。迟到元数据不重写当前步，没有Running时复用Walking。
- 确认拐点处切方向；普通移动到攻击/施法/采集/死亡最多100ms收束已确认尾程，不外推，不叠无限动作队列。传送及技能位移保留原边界。
- 旧尸体快照直接Dead，真实死亡事件才播放Die；采集后优先Skeleton，缺失回退Dead。原透明帧代表消失，不当成资源尚未下载。
- 倒地过程保持躯体层级，完成后转地面层；预备当前朝向的关键帧，冷缓存等待保持有效造型，5秒失败可见报错。
- 地面物品使用DNItems原居中规则，120ms渐显/淡出；移除回执即取消交互，最多512条表现快照，切图/断线清理。没有额外阴影或弹跳。
- 空间感试验提供默认关闭的接触阴影、远景空气感与移轴景深，独立即时切换；名称、血条和HUD避开新后处理。实现与侦察边界见[空间感试验](CLIENT_SPATIAL_EFFECTS.md)。

## 复验

独立候选构建需`MIR2_DATA_ROOT=<参考版本> dotnet build Mir2.sln -p:RequireClientStartupAssets=true`。然后：

```sh
python3 Tests/Compatibility/world-presentation.py --program-root=<独立源码> --source-data=<只读参考版本>
```

场景覆盖连续走跑/拐弯、原TCP位置确认、800/2000ms怪物素材接续、旧尸体/采集帧、冷缓存延迟、落地显隐及重启资产。`--client-checks`、`--movement-checks`、`--action-item-checks`和`--shadow-checks`提供确定性边界检查。

历史本机86个显示对象/240帧约60fps的采样只代表该次硬件和场景；尸体/掉落表现对象由隔离客户端注入，不能当成真实击杀掉落资产回归或长期GPU容量。跨平台、弱网、30/120fps与复杂遮挡需分别验证；最新执行结果见[测试说明](../Tests/README.md)。

## 制造合成与寄售

制造列表按原`PanelType.Craft`分流，显示连接级`NewRecipeInfo`中的费用、基础成功率、原料和工具；发送原`CraftItem`，不再误发`BuyItem`。材料栏仍由原服自动取用，普通背包只发送用户勾选且唯一编号未变的格位。工具每次消耗原1000耐久；原料须按原规则单叠满足。制作回执`Success=true`只表示合法尝试已结算，随机失败仍扣材料与金币，产出只认实际`GainedItem`。普通换角色保留本连接配方，重连重建。

固定价寄售补齐浏览/搜索、顺序加载后页、缓存返回前页、我的寄售、整叠上架、确认购买、取消取回和领取售款。上架从原NPC当前真实提供的MARKET链接进入；不硬编码跳过许可，也不放宽服务端NPC页/距离/绑定/资产检查。原CONSIGN入口仅在同页实际提供MARKET时转入市场上架。原拍卖条目可见但不提供竞价操作，本次不扩展拍卖玩法。

寄售成功回执按唯一编号幂等移除普通背包整叠，兼容原服重复回执；不等待并不存在的DeleteItem。制作/寄售与其他资产操作串行，失败/取消不预扣，未知回执保留锁且不自动重发，切图或死亡不靠关窗解锁；重新连接或权威角色快照清理旧界面会话。

独立构建后执行：

```sh
dotnet <独立源码>/Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll --npc-commerce-checks
python3 Tests/Compatibility/npc-commerce.py --program-root=<独立源码> --source-data=<只读参考版本>
```

脚本仅新建隔离版本，原素材库只读复用，真实原TCP/Godot核对制造成功与随机失败、原配方费用/材料/工具、取消与重复提交、13条寄售分页、整叠上架/购买/取回/佣金、同连接重登、正常停服重启和SQLite完整性。
