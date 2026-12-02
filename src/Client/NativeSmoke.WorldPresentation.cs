using Client.MirObjects;
using Godot;
using Point = System.Drawing.Point;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyWorldPresentation()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-world-presentation.", StringComparison.Ordinal))
            throw new InvalidOperationException("场景表现检查必须使用隔离版本与缓存。");
        stage = "isolated original TCP registration and character entry";
        var saved = OS.GetCmdlineUserArgs().Contains("--world-presentation-saved");
        await Until(() => Client.HandshakeReady);
        if (saved) Client.Login("NativeSmoke", "Native123");
        else Client.Register("NativeSmoke", "Native123");
        await Packet<S.LoginSuccess>();
        if (!saved)
        {
            Client.Send(new ClientPackets.NewCharacter { Name = "NativeWarrior", Class = MirClass.Warrior, Gender = MirGender.Male });
            await Packet<S.NewCharacterSuccess>();
        }
        Client.Send(new ClientPackets.StartGame { CharacterIndex = State.Characters.Single(character => character.Name == "NativeWarrior").Index });
        await Until(() => State.User != null && !Client.World.Loading && Client.MiniMap.Revision.Length == 64);
        var panel = SettingsPanel(); Setting(panel, "CRT").ButtonPressed = false; CloseSettingsPanel(panel);
        await Until(() => Client.World.PlayerAnimationReady(State.Me!.Direction, MirAction.Standing));
        if (OS.GetCmdlineUserArgs().Contains("--world-presentation-saved"))
        {
            if (File.ReadAllText(Argument("--world-record")) != Snapshot()) throw new Exception("场景表现检查重启后资产或身份改变。");
            GD.Print("PASS native world presentation restart: original identity, gold and item snapshot retained.");
            await Client.Quit(); return;
        }
        await ProfileMovement();
        VerifyPlayerTurnFacing();
        await VerifyMonsterMotionClock();
        await VerifyCorpsePresentation();
        await VerifyColdDeathPresentation();
        await ProfileActors();
        File.WriteAllText(Argument("--world-record"), Snapshot());
        GD.Print("PASS native world presentation: motion clocks, original corpses, cold death and ground item transitions.");
        await Client.Quit();
    }

    private void VerifyPlayerTurnFacing()
    {
        var actor = new Actor { Kind = ObjectType.Player, Location = new(10, 10), Direction = MirDirection.Right };
        actor.Move(new(11, 10), MirDirection.Right, MirAction.Walking, 1000);
        actor.Move(new(11, 12), MirDirection.Down, MirAction.Running, 1500);
        Client.World.ActorFrame(actor, 1500, out var before);
        Client.World.ActorFrame(actor, 1540, out var after);
        var run = FrameSet.Player[MirAction.Running];
        if ((before - run.Start) / run.OffSet != (int)MirDirection.Right || (after - run.Start) / run.OffSet != (int)MirDirection.Down)
            throw new Exception("实际角色绘制没有在确认拐点处切换朝向。");
        GD.Print("PASS native turn facing: actual player frame remains on incoming direction until confirmed corner.");
    }

    private async Task WarmWorldActor(int image, params MirAction[] actions)
    {
        var library = $"Monster/{image:000}";
        await Until(() => Client.Assets.Frames(library) is { } frames && actions.All(action =>
            !frames.Frames.TryGetValue(action, out var frame) || Client.Assets.PrepareAnimation(library, frame, MirDirection.Down)));
    }

    private async Task VerifyMonsterMotionClock()
    {
        stage = "different original monster frame durations share authoritative movement clock";
        foreach (var image in new[] { 0, 5, 271 })
        {
            await WarmWorldActor(image, MirAction.Walking);
            var actor = new Actor { Id = 0x70002000, Kind = ObjectType.Monster, Image = image,
                Location = new(10, 10), Direction = MirDirection.Down };
            var now = Environment.TickCount64;
            Client.World.Visual(actor, now);
            actor.Move(new(10, 11), MirDirection.Down, MirAction.Walking, now);
            var frame = Client.Assets.Frames($"Monster/{image:000}")!.Frames[MirAction.Walking];
            var half = now + actor.MovementDuration(600) / 2;
            Client.World.ActorFrame(actor, half, out var index);
            if (Math.Abs(Client.World.Visual(actor, half).Y - 10.5f) > .0001f || index != frame.Start + 4 * frame.OffSet + frame.Count / 2)
                throw new Exception($"{image}素材帧序与半格位移不一致。");
            var previous = Client.World.Visual(actor, now + 500);
            actor.Move(new(10, 12), MirDirection.Down, MirAction.Walking, now + 500);
            if (Client.World.Visual(actor, now + 500).DistanceTo(previous) > .0001f)
                throw new Exception($"{image}下一回执造成显示位置跳变。");
            GD.Print($"PASS native monster {image}: original {frame.Duration}ms/{frame.Count} frames, half-cell phase and continuous next acknowledgement.");
        }
    }

    private async Task VerifyCorpsePresentation()
    {
        stage = "old corpse, original harvested skeleton and falling depth";
        await WarmWorldActor(3, MirAction.Standing, MirAction.Die, MirAction.Dead, MirAction.Skeleton);
        var at = State.User!.Location;
        const uint id = 0x70002001;
        State.Apply(new S.ObjectMonster { ObjectID = id, Image = (Monster)3, Location = new(at.X - 3, at.Y + 3), Dead = true, Direction = MirDirection.Down });
        var actor = State.Actors[id];
        Client.World.ActorFrame(actor, Environment.TickCount64, out var index);
        if (index != 193 || !Client.World.GroundActor(actor, Environment.TickCount64)) throw new Exception("旧尸体重播死亡或不在地面层。");
        if (Client.World.ActorBody(actor, Environment.TickCount64) == null) throw new Exception("旧尸体原图未就绪。");
        State.Apply(new S.ObjectHarvested { ObjectID = id });
        Client.World.ActorFrame(actor, Environment.TickCount64, out index);
        if (index != 228) throw new Exception("采集后没有显示原Skeleton帧。");
        if (!ReferenceEquals(Client.World.ActorBody(actor, Environment.TickCount64), Client.Assets.Sprite("Monster/003", 228)))
            throw new Exception("采集后的原空帧仍保留旧尸体。");
        await WorldPresentationShot("harvested-skeleton");
        State.Apply(new S.ObjectRevived { ObjectID = id });
        State.Apply(new S.ObjectDied { ObjectID = id, Location = actor.Location, Direction = actor.Direction });
        Client.World.ActorFrame(actor, actor.ActionTime, out index);
        if (index != 184 || Client.World.GroundActor(actor, actor.ActionTime)) throw new Exception("正在倒地的对象提前压入静态尸体层。");
        Client.World.ActorFrame(actor, actor.ActionTime + 500, out index);
        if (index != 189 || !Client.World.GroundActor(actor, actor.ActionTime + 1000)) throw new Exception("倒地帧/静态尸体切换不连续。");
        await VerifyGroundItemPresentation(actor);
        State.Actors.Remove(id);
        GD.Print("PASS native corpse: old Dead=193, harvested Skeleton=228, live Die=184..193 and ground-layer transition.");
    }

    private async Task VerifyGroundItemPresentation(Actor corpse)
    {
        stage = "ground item fade, falling occlusion and immediate pickup eligibility removal";
        const uint id = 0x70002002;
        State.Apply(new S.ObjectItem { ObjectID = id, Image = 40, Name = "落地衔接检查", Location = corpse.Location });
        var item = State.Actors[id];
        var sawFade = false;
        await Until(() =>
        {
            var opacity = Client.World.GroundItemOpacity(item, Environment.TickCount64);
            sawFade |= opacity is > 0 and < 1;
            return opacity >= 1;
        });
        if (!sawFade || !Client.World.GroundActor(item, Environment.TickCount64)) throw new Exception("地面物品未渐显或层级错误。");
        await WorldPresentationShot("falling-with-ground-item");
        await Until(() => Client.World.GroundActor(corpse, Environment.TickCount64));
        await WorldPresentationShot("corpse-with-ground-item");
        State.Apply(new S.ObjectRemove { ObjectID = id });
        var point = Client.World.Screen(item.Location) + new Vector2(24, 16);
        if (Client.World.ActorAt(point)?.Id == id) throw new Exception("已移除物品残影仍可点击。");
        await Until(() => Client.World.FadingItemCount == 1);
        var alpha = Client.World.GroundItemOpacity(item, Environment.TickCount64);
        if (alpha is <= 0 or > 1) throw new Exception("物品没有保留有界淡出残影。");
        await Until(() => Client.World.FadingItemCount == 0);
        await WorldPresentationShot("ground-item-removed");
        GD.Print("PASS native ground item: 120ms fade in/out, original DNItems placement and removed item immediately unclickable.");
    }

    private async Task VerifyColdDeathPresentation()
    {
        stage = "cold original death frames delayed by resource proxy";
        await WarmWorldActor(103, MirAction.Standing);
        const uint id = 0x70002003;
        var at = State.User!.Location;
        var actor = new Actor { Id = id, Kind = ObjectType.Monster, Image = 103, Direction = MirDirection.Down, Name = "冷缓存倒地检查", Location = new(at.X - 3, at.Y + 3) };
        State.Actors[id] = actor;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var standing = Client.World.ActorBody(actor, Environment.TickCount64)?.Texture.GetInstanceId() ?? throw new Exception("冷缓存检查未先显示站立体。");
        State.Apply(new S.ObjectDied { ObjectID = id, Location = actor.Location, Direction = actor.Direction });
        var seen = new HashSet<int>(); var blanks = 0; var started = Environment.TickCount64;
        while (!Client.World.GroundActor(actor, Environment.TickCount64))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var now = Environment.TickCount64;
            var body = Client.World.ActorBody(actor, now);
            if (body == null) blanks++;
            else if (body.Texture.GetInstanceId() != standing)
            {
                Client.World.ActorFrame(actor, now, out var index);
                if (index is >= 184 and <= 193) seen.Add(index);
            }
            if (now - started > 10000) throw new Exception("冷缓存死亡过程未有界结束。");
        }
        if (blanks != 0 || seen.Count != 10) throw new Exception($"冷缓存倒地闪空或跳帧：blank={blanks},frames={seen.Count}/10。");
        await WorldPresentationShot("cold-death-complete");
        State.Actors.Remove(id);
        GD.Print($"PASS native cold death: all {seen.Count} original frames, zero blank bodies, elapsed={Environment.TickCount64 - started}ms.");
    }

    private async Task WorldPresentationShot(string suffix)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (Argument("--screenshot") is { Length: > 0 } screenshot) Capture(Path.ChangeExtension(screenshot, suffix + ".png"));
    }
}
