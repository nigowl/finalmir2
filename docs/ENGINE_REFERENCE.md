# 原引擎怪物参考

## 攻击方法

怪物共用攻击方法位于 `src/Game/MirObjects/MonsterObject.cs`，包括 `PoisonTarget`、`LineAttack`、`HalfmoonAttack`、`SinglePushAttack` 与 `CompleteRangeAttack`。参数和默认值以当前定义与各怪物调用为准；旧 `Server.Library/MonsterObject.cs` 路径及旧方法签名已失效，不再复制维护。

怪物定义和掉落编辑见 [怪物管理](MONSTER_MANAGEMENT.md)，当前客户端发声规则和测试见 [客户端音效](CLIENT_AUDIO.md)。

## 原素材音效偏移（历史参考）

以下保留原资料的索引约定，不代替当前 `OriginalSoundRules` 的具体覆盖、替代音源和动作判断：

```text
Wemade Mir2
----------
Mon File * 10 + 1.

1 = Appear
2 = Attack
4 = Flinch
5 = Die
6 = Attack2

Crystal
----------
0 = Appear
1 = Attack
2 = Flinch
3 = Die
4 = Swing
5 = Dead (coded)
6 = Attack2
7 = Attack3
8 = Attack4
8/9 = Walk (coded)
Range = Attack (coded if not)
Range2 = Attack2 (coded if not)
Range3 = Attack3 (coded if not)
```

## 原始视频参考

以下为原仓库保留的怪物行为参考；尚未逐一检查外部链接是否仍可播放。

MirEmperor = 459 - https://youtu.be/XsA4l21UCu4?list=PLrocFAbts7oDVgfUgOnyPvrG_lpwultjT
(Part of the PvPvE feature in Korean Mir).

TreeQueen Video: https://youtu.be/gkXWRJGwsRA

KingGuard: https://youtu.be/an352zRO9Ug?t=104

FlamingMutant & FlyingStatue (Battle System) Fight: https://youtu.be/Xph0hyRFzBo?t=2716

FlyingStatue: https://youtu.be/m5wvx-JWz_Q?list=FL8b6JrFIThM4uhYhwfSbTEg
			: https://youtu.be/1u-YYtt7Xts
			: https://youtu.be/F00LHWFy_Ec?list=PLrocFAbts7oDVgfUgOnyPvrG_lpwultjT&t=7826


Pots/Cats = https://www.youtube.com/watch?v=PyRlSs_Wz9o

Rhinos = https://www.youtube.com/watch?v=QWu-B70zR5M

GeneralMeowMeow = https://www.youtube.com/watch?v=HuhdiLT5fRA
KingHydrax = https://www.youtube.com/watch?v=C2H2cdD8HHI
TucsonGeneral = https://www.youtube.com/watch?v=2NXZ0xXchrs
PeacockSpider = https://www.youtube.com/watch?v=nSZ2VCYkQJQ
DarkCaptain = https://www.youtube.com/watch?v=gX0RXr6zG10

?? (Bosses) = https://www.youtube.com/watch?v=pQBoatqaKAQ



HornedWarrior + Others = https://www.youtube.com/watch?v=M59ZDpiKJ5M&t=65s
HornedWarrior + Others = https://www.youtube.com/watch?v=C71jvoBxB7Y
HornedSorcerer = https://www.youtube.com/watch?v=UgHyLUMnzho
HornedCommander = https://www.youtube.com/watch?v=KNNmGI-wFnY

371-376 = https://www.youtube.com/watch?v=TSkeFjeLiq8
