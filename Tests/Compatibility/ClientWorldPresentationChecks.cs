using Client.MirObjects;
using Crystal.Native;
using Point = System.Drawing.Point;
using Vector2 = System.Numerics.Vector2;
using S = ServerPackets;

internal static class ClientWorldPresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        foreach (var kind in new[] { ObjectType.Player, ObjectType.Monster })
        foreach (var stride in new[] { 1, 2 })
        foreach (var slowed in new[] { false, true })
        {
            var actor = new Actor { Kind = kind, Location = new(10, 10), Poison = slowed ? PoisonType.Slow : PoisonType.None };
            var action = stride == 1 ? MirAction.Walking : MirAction.Running;
            var now = 1000L;
            actor.Move(new(10 + stride, 10), MirDirection.Right, action, now);
            for (var step = 1; step <= 100; step++)
            {
                now += (kind == ObjectType.Player ? PlayerActionTiming.DefaultMoveMilliseconds : 600) * (slowed ? 2 : 1) + (step % 2 == 0 ? 10 : -10);
                var displayed = actor.PositionAt(now, 600);
                var cycles = actor.MovementAnimationElapsed(now, 600) / 600d;
                check(Math.Abs(cycles - (displayed.X - 10) / stride) < .003,
                    $"{kind}/{action}/slow={slowed}第{step}步的步态与实际路程累计错拍");
                actor.Move(new(10 + (step + 1) * stride, 10), MirDirection.Right, action, now);
                check(actor.PositionAt(now, 600) == displayed, "下一回执重置了当前显示位置");
            }
            var finished = actor.MovementAnimationElapsed(now + 5000, 600);
            check(finished == actor.MovementAnimationElapsed(now + 10000, 600), "到达确认终点后步态仍继续累计");
        }
        foreach (var duration in new[] { 600, 800, 900, 1200, 2000, 3000 })
        {
            var actor = new Actor { Kind = ObjectType.Monster, Location = new(10, 10), WalkAnimationDuration = duration };
            actor.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
            var half = actor.PositionAt(1000 + duration / 2, 600);
            actor.WalkAnimationDuration = 600;
            check(half == new Vector2(10.5f, 10) && actor.PositionAt(1000 + duration / 2, 600) == half,
                "迟到素材改变了正在显示的移动时长，或慢速怪物丢失原默认步频");
            var end = actor.PositionAt(1000 + duration, 600);
            actor.Move(new(12, 10), MirDirection.Right, MirAction.Walking, 1000 + duration);
            check(actor.PositionAt(1000 + duration, 600) == end && actor.MovementDuration(600) == duration,
                "非600ms怪物接续跳点，或超过2秒的慢步频没有跟随真实回执");
        }
        foreach (var action in new[] { MirAction.Standing, MirAction.Attack1, MirAction.Spell, MirAction.Struck, MirAction.Harvest })
        {
            var actor = new Actor { Kind = ObjectType.Player, Location = new(10, 10) };
            actor.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
            var displayed = actor.PositionAt(1250, 600);
            actor.Move(actor.Location, actor.Direction, action, 1250);
            check(actor.PositionAt(1250, 600) == displayed && actor.PositionAt(1350, 600) == new Vector2(11, 10),
                $"{action}切换没有在原确认路径上连续收束");
        }
        var interrupted = new Actor { Kind = ObjectType.Player, Location = new(10, 10) };
        interrupted.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
        interrupted.Move(interrupted.Location, interrupted.Direction, MirAction.Attack1, 1250);
        var tail = interrupted.PositionAt(1275, 600);
        interrupted.Move(interrupted.Location, interrupted.Direction, MirAction.Die, 1275);
        check(interrupted.PositionAt(1275, 600) == tail && interrupted.PositionAt(1350, 600) == new Vector2(11, 10),
            "连续动作重新延长尾程或跳过了已经显示的收束位置");
        var changing = new Actor { Kind = ObjectType.Player };
        var destination = 1;
        changing.Move(new(destination, 0), MirDirection.Right, MirAction.Walking, 1000);
        for (var step = 1; step <= 100; step++)
        {
            var action = step % 2 == 1 ? MirAction.Running : MirAction.Walking;
            destination += action == MirAction.Running ? 2 : 1;
            changing.Move(new(destination, 0), MirDirection.Right, action, 1000 + step * 500);
        }
        check(Math.Abs(changing.MovementAnimationElapsed(100000, 600) / 600d - 101) < .003, "走跑切换丢失了旧尾程的步幅相位");
        var walker = new Actor { Kind = ObjectType.Player, Location = new(10, 10) };
        walker.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
        var origin = walker.PositionAt(1250, 600);
        walker.Move(walker.Location, walker.Direction, MirAction.Die, 1250); walker.Dead = true;
        check(walker.PositionAt(1250, 600) == origin, "移动中死亡瞬间跳到逻辑终点");
        check(walker.PositionAt(1350, 600) == new Vector2(11, 10), "死亡尾程没有在100ms内收束到确认格");
        check(walker.PositionAt(1300, 600).X >= origin.X && walker.PositionAt(1300, 600).X <= 11, "死亡尾程越过确认路径");
        var turning = new Actor { Kind = ObjectType.Player, Location = new(10, 10) };
        turning.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
        turning.Move(new(11, 12), MirDirection.Down, MirAction.Running, 1500);
        check(turning.MovementDirectionAt(1500) == MirDirection.Right && turning.MovementDirectionAt(1540) == MirDirection.Down,
            "尚未到达拐点就转身，或经过拐点后仍横向滑行");
        var cornerOrigin = turning.PositionAt(1505, 600);
        turning.Move(turning.Location, turning.Direction, MirAction.Die, 1505);
        check(turning.PositionAt(1505, 600) == cornerOrigin, "转弯尾程死亡起点不连续");
        for (var elapsed = 1; elapsed <= 100; elapsed++)
        {
            var point = turning.PositionAt(1505 + elapsed, 600);
            check(Math.Abs(point.Y - 10) < .0001f || Math.Abs(point.X - 11) < .0001f, "死亡尾程斜切了已确认拐点");
        }
        var state = new GameState();
        state.Apply(new S.ObjectMonster { ObjectID = 7, Image = (Monster)3, Location = new(10, 10), Dead = true });
        var corpse = state.Actors[7];
        check(corpse.Action == MirAction.Dead, "进入视野的旧尸体重新启动死亡动画");
        var time = corpse.ActionTime;
        state.Apply(new S.ObjectMonster { ObjectID = 7, Image = (Monster)3, Location = corpse.Location, Dead = true, Skeleton = true });
        check(ReferenceEquals(corpse, state.Actors[7]) && corpse.ActionTime == time && corpse.Harvested, "重复尸体快照重置动作或丢失采集状态");
        state.Apply(new S.ObjectRevived { ObjectID = 7 });
        state.Apply(new S.ObjectDied { ObjectID = 7, Location = corpse.Location, Direction = MirDirection.Down });
        time = corpse.ActionTime;
        state.Apply(new S.ObjectMonster { ObjectID = 7, Image = (Monster)3, Location = corpse.Location, Dead = true });
        check(corpse.Action == MirAction.Die && corpse.ActionTime == time, "尸体刷新截断了真实死亡过程");
        corpse.ActionTime = 1000;
        state.Apply(new S.ObjectDied { ObjectID = 7, Location = corpse.Location, Direction = corpse.Direction });
        check(corpse.ActionTime == 1000, "重复死亡回执重启动画或截断死亡尾程");
        var fallback = new FrameSet { [MirAction.Walking] = new(32, 6, 0, 100) };
        check(OriginalActorFrames.Resolve(fallback, MirAction.Running) == MirAction.Walking, "无独立跑步帧的怪物退成站立滑行");
        fallback[MirAction.Running] = new(80, 8, 0, 100);
        check(OriginalActorFrames.Resolve(fallback, MirAction.Running) == MirAction.Running, "真实跑步帧被步行覆盖");
    }
}
