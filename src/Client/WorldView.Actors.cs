using Client.MirObjects;
using Godot;
using Point = System.Drawing.Point;
using GColor = Godot.Color;

namespace Crystal.Native;

public partial class WorldView
{
    internal Vector2 Visual(Actor actor, long? timestamp = null)
    {
        // 元数据只更新后续动作的默认时长，不能中途改变已经显示的移动进度。
        if (actor.Kind is ObjectType.Monster or ObjectType.Merchant && Assets.Frames(ActorLibrary(actor))?.Frames is { } frames)
        {
            if (frames.GetValueOrDefault(MirAction.Walking) is { } walk) actor.WalkAnimationDuration = walk.Duration;
            if (frames.GetValueOrDefault(OriginalActorFrames.Resolve(frames, MirAction.Running)) is { } run) actor.RunAnimationDuration = run.Duration;
        }
        var point = actor.PositionAt(timestamp ?? Environment.TickCount64, Actor.MoveDuration);
        return new Vector2(point.X, point.Y);
    }

    private static PlayerArt PlayerArt(Actor actor, MirAction action) => OriginalPlayerArt.Resolve(actor.Class, actor.Gender, actor.Armour, actor.Hair, actor.Weapon, OriginalPlayerArt.Animation(actor.Class, actor.Weapon, action, actor.RidingMount && !actor.Dead));
    private static string ActorLibrary(Actor actor, MirAction? action = null) => actor.Kind == ObjectType.Player ? PlayerArt(actor, action ?? actor.Action).Body : actor.Kind == ObjectType.Merchant
        ? actor.Image >= 1000 ? $"Flag/{actor.Image - 1000:00}" : $"NPC/{actor.Image:00}"
        : actor.IsShinsu && action == MirAction.Show ? "Monster/079"
        : actor.Image >= 10000 ? $"Pet/{actor.Image - 10000:00}" : actor.Image is >= 950 and < 960 ? $"Gate/{actor.Image - 950:00}"
        : actor.Image is >= 940 and < 950 ? $"Siege/{actor.Image - 940:00}" : $"Monster/{actor.Image:000}";

    internal int ActionDuration(Actor actor)
    {
        if (!actor.Casting && actor.ActionSpell == Spell.DoubleSlash && actor.Action == MirAction.Attack1) return actor.PlayerTiming.Scale(552);
        var frames = Assets.Frames(ActorLibrary(actor))?.Frames;
        var duration = frames?.GetValueOrDefault(OriginalActorFrames.Resolve(frames, actor.Action))?.Duration ?? Actor.MoveDuration;
        if (actor.Action is MirAction.Walking or MirAction.Running or MirAction.Pushed) return actor.MovementDuration(Actor.MoveDuration);
        return actor.Kind == ObjectType.Player ? actor.PlayerTiming.Scale(duration) : duration;
    }

    internal Vector2 NameAnchor(Actor actor, long now)
    {
        var position = Screen(Visual(actor, now));
        Vector2 offset;
        if (actor.Kind is ObjectType.Player or ObjectType.Merchant or ObjectType.Monster)
            offset = NameBody(actor) is { } body ? new Vector2(24, 16) + (body.Offset + body.BodyCentre - new Vector2(24, 16)) * CompanionPetPresentation.Scale(actor) : new Vector2(24, -24);
        else offset = new Vector2(24, actor.Kind == ObjectType.Item ? -4 : -46);
        return StageTransform(position) * (position + offset);
    }

    internal SpriteImage? NameBody(Actor actor)
    {
        // 用固定朝向的站立帧取身体中心，当前动作或朝向只影响造型。
        var library = ActorLibrary(actor, MirAction.Standing);
        var standing = actor.Kind == ObjectType.Player ? OriginalPlayerArt.Animation(actor.Class, actor.Weapon, MirAction.Standing, actor.RidingMount && !actor.Dead) : MirAction.Standing;
        if (Assets.Frames(library)?.Frames.GetValueOrDefault(standing) is not { } frame) return null;
        var direction = actor.Kind == ObjectType.Merchant ? 0 : (int)MirDirection.Down;
        var offset = actor.Kind == ObjectType.Player ? PlayerArt(actor, MirAction.Standing).BodyOffset : 0;
        return Assets.Sprite(library, frame.Start + direction * frame.OffSet + offset);
    }

    public bool PlayerAnimationReady(MirDirection direction, MirAction action)
    {
        var actor = State.Me;
        if (actor == null || Assets.Frames(ActorLibrary(actor, action))?.Frames.TryGetValue(OriginalPlayerArt.Animation(actor.Class, actor.Weapon, action, actor.RidingMount && !actor.Dead), out var frame) != true) return false;
        var art = PlayerArt(actor, action);
        var ready = Assets.PrepareAnimation(art.Body, frame, direction, art.BodyOffset);
        ready &= Assets.PrepareAnimation(art.Hair, frame, direction, art.BodyOffset);
        if (actor.RidingMount && actor.MountType >= 0)
        {
            var mountFrame = frame.Start == FrameSet.Player[MirAction.MountAttack].Start ? FrameSet.Player[MirAction.MountStanding] : frame;
            ready &= Assets.PrepareAnimation($"Mount/{actor.MountType:00}", mountFrame, direction, -416);
        }
        if (!actor.RidingMount && art.Weapon.Length > 0) ready &= Assets.PrepareAnimation(art.Weapon, frame, direction, art.WeaponOffset);
        if (!actor.RidingMount && art.SecondWeapon.Length > 0) ready &= Assets.PrepareAnimation(art.SecondWeapon, frame, direction, art.WeaponOffset);
        return ready;
    }

    internal SpriteImage? MountedBody(Actor actor, Frame riderFrame, int index, long now)
    {
        var library = $"Mount/{actor.MountType:00}"; var direction = actor.MovementDirectionAt(now);
        if (riderFrame.Start >= 416 && index >= 416)
        {
            Assets.PrepareAnimation(library, riderFrame, direction, -416);
            if (Assets.Sprite(library, index - 416) is { } body) return body;
        }
        // 部分原坐骑没有攻击帧；保留原待机造型，不能等空帧导致不攻击或悬空。
        var idle = FrameSet.Player[MirAction.MountStanding]; Assets.PrepareAnimation(library, idle, direction, -416);
        return Assets.Sprite(library, idle.Start - 416 + (int)direction * idle.OffSet + idle.IndexAt(now, true));
    }

    internal bool MeleeReady(Spell spell, byte level, MirDirection direction)
    {
        var ready = PlayerAnimationReady(direction, MirAction.Attack1);
        ready &= PlayerAnimationReady(direction, MirAction.Stance);
        var clip = OriginalSpellEffects.Melee(spell, level, direction) ??
            (spell == Spell.None && CombatPresentation.HasBasicSword(State, State.Me) ? OriginalSpellEffects.BasicSword(direction) : null);
        if (clip is { } melee) ready &= PrepareClip(melee);
        if (spell == Spell.DoubleSlash)
        {
            ready &= PlayerAnimationReady(direction, MirAction.Attack4);
            if (OriginalSpellEffects.Melee(spell, level, direction, true) is { } second) ready &= PrepareClip(second);
        }
        return ready;
    }

    internal Client.MirObjects.Frame? ActorFrame(Actor actor, long now, out int index)
    {
        index = 0;
        var renderAction = RenderAction(actor, now);
        if (actor.IsShinsu && renderAction is MirAction.Dead or MirAction.Skeleton) return null;
        var frames = Assets.Frames(ActorLibrary(actor, renderAction));
        if (frames == null) return null;
        var action = renderAction;
        if (actor.Kind == ObjectType.Player) action = OriginalPlayerArt.Animation(actor.Class, actor.Weapon, action, actor.RidingMount && !actor.Dead);
        else action = OriginalActorFrames.Resolve(frames.Frames, action);
        var elapsed = actor.Dead && actor.Action == MirAction.Die ? DeathElapsed(actor, now) : Math.Max(0, now - actor.ActionTime);
        if (actor.Kind == ObjectType.Player && action is not (MirAction.Walking or MirAction.Running or MirAction.WalkingBow or MirAction.RunningBow or MirAction.MountWalking or MirAction.MountRunning)) elapsed = elapsed * actor.PlayerTiming.ActionSpeedPercent / 100;
        if (!actor.Casting && actor.ActionSpell == Spell.DoubleSlash && action == MirAction.Attack1)
        {
            if (elapsed >= 552) action = MirAction.Standing;
            else { action = elapsed >= 276 ? MirAction.Attack4 : MirAction.Attack1; elapsed = elapsed % 276 * 100 / 46; }
        }
        if (frames.Frames.TryGetValue(action, out var active))
        {
            var stepping = action is MirAction.Walking or MirAction.Running or MirAction.WalkingBow or MirAction.RunningBow or MirAction.MountWalking or MirAction.MountRunning;
            var duration = stepping ? actor.MovementDuration(Actor.MoveDuration) : active.Duration;
            if (elapsed >= duration)
                action = actor.Dead ? actor.Harvested ? MirAction.Skeleton : MirAction.Dead : OriginalPlayerArt.Animation(actor.Class, actor.Weapon, IdleAction(actor, now), actor.RidingMount);
            else if (stepping)
                elapsed = actor.MovementAnimationElapsed(now, active.Duration) % active.Duration;
        }
        if (!frames.Frames.TryGetValue(OriginalActorFrames.Resolve(frames.Frames, action), out var frame))
        {
            if (actor.Dead)
            {
                if (!frames.Frames.TryGetValue(MirAction.Die, out frame)) return null;
                elapsed = frame.Duration;
            }
            else { action = MirAction.Standing; frames.Frames.TryGetValue(action, out frame); }
        }
        if (action == MirAction.Standing)
            frame = actor.Kind == ObjectType.Player ? frame : OriginalActorFrames.Idle(frames.Frames, actor.Id, actor.Kind == ObjectType.Merchant, now, out elapsed);
        else if (action == MirAction.Stance) elapsed = 0;
        if (frame == null) return null;
        index = frame.Start + (int)actor.MovementDirectionAt(now) * frame.OffSet + frame.IndexAt(action is MirAction.Standing or MirAction.MountStanding && actor.Kind == ObjectType.Player ? now * actor.PlayerTiming.ActionSpeedPercent / 100 : elapsed, action is MirAction.Standing or MirAction.MountStanding);
        return frame;
    }

    private MirAction RenderAction(Actor actor, long now)
    {
        if (actor.Dead)
        {
            if (actor.Action != MirAction.Die) return actor.Harvested ? MirAction.Skeleton : MirAction.Dead;
            var deathFrames = Assets.Frames(ActorLibrary(actor, MirAction.Die))?.Frames;
            if (deathFrames != null && !deathFrames.ContainsKey(MirAction.Die)) return actor.Harvested ? MirAction.Skeleton : MirAction.Dead;
            var dying = deathFrames?.GetValueOrDefault(MirAction.Die)?.Duration ?? 1000;
            if (actor.Kind == ObjectType.Player) dying = actor.PlayerTiming.Scale(dying);
            return DeathElapsed(actor, now) < dying ? MirAction.Die : actor.Harvested ? MirAction.Skeleton : MirAction.Dead;
        }
        var action = actor.Action;
        if (actor.IsShinsu)
        {
            if (action is MirAction.Die or MirAction.Show or MirAction.Hide or MirAction.Appear)
            {
                var clipDuration = Assets.Frames(ActorLibrary(actor, action))?.Frames.GetValueOrDefault(action)?.Duration ?? 1000;
                if (now - actor.ActionTime >= clipDuration) return actor.Dead ? MirAction.Dead : MirAction.Standing;
            }
            return action;
        }
        if (actor.Kind != ObjectType.Player) return action;
        var duration = !actor.Casting && actor.ActionSpell == Spell.DoubleSlash && action == MirAction.Attack1 ? 552 : FrameSet.Player.GetValueOrDefault(action)?.Duration ?? 600;
        if (action is MirAction.Walking or MirAction.Running or MirAction.Pushed) duration = actor.MovementDuration(Actor.MoveDuration);
        else duration = actor.PlayerTiming.Scale(duration);
        return now - actor.ActionTime < duration ? action : actor.Dead ? MirAction.Dead : IdleAction(actor, now);
    }

    private static MirAction IdleAction(Actor actor, long now) => actor.Kind == ObjectType.Player && !actor.Dead && !OriginalPlayerArt.HasBow(actor.Class, actor.Weapon) &&
        actor.Action is MirAction.Attack1 or MirAction.Attack2 or MirAction.Attack3 or MirAction.Attack4 or MirAction.AttackRange1 or MirAction.Spell && now - actor.ActionTime < 2500 ? MirAction.Stance : MirAction.Standing;

    internal void WarmMovement(IReadOnlyList<Point> route, bool run)
    {
        if (State.User == null) return;
        var index = 0;
        while (index < route.Count && route[index] != State.User.Location) index++;
        MirDirection? previous = null;
        for (var next = index + 1; next < Math.Min(route.Count, index + 6); next++)
        {
            var direction = Functions.DirectionFromPoint(route[next - 1], route[next]);
            if (direction == previous) continue;
            PlayerAnimationReady(direction, MirAction.Walking);
            if (run) PlayerAnimationReady(direction, MirAction.Running);
            previous = direction;
        }
    }

    internal SpriteImage? ActorBody(Actor actor, long now)
    {
        if (actor.IsShinsu) PrepareShinsu(actor, now);
        var frame = ActorFrame(actor, now, out var index);
        if (frame == null) return null;
        var library = ActorLibrary(actor, RenderAction(actor, now));
        if (actor.Kind != ObjectType.Merchant)
        {
            var entry = VisualState(actor);
            var body = Assets.Sprite(library, index + (actor.Kind == ObjectType.Player ? PlayerArt(actor, RenderAction(actor, now)).BodyOffset : 0));
            // 原空尸体帧表示消失，不能误当成下载未完成而保留旧躯体。
            if (body != null || actor.Dead && Assets.PrepareSprite(library, index)) entry.Body = body;
            return body ?? entry.Body;
        }
        var frames = Assets.Frames(library)!.Frames;
        frames.TryGetValue(MirAction.Standing, out var standing);
        frames.TryGetValue(MirAction.Harvest, out var gesture);
        // 商人会随机转向；预备三个方向的完整两组待机，切动作时不能临时缺图。
        for (var direction = 0; direction < 3; direction++)
        {
            if (standing != null) Assets.PrepareAnimation(library, standing, (MirDirection)direction);
            if (gesture != null) Assets.PrepareAnimation(library, gesture, (MirDirection)direction);
        }
        var image = Assets.Sprite(library, index);
        if (image != null) return image;
        // 个别素材有空帧，或新方向仍在下载；沿用同组最近可用造型，不空画一帧。
        for (var pose = 0; pose < 2; pose++)
        {
            var clip = pose == 0 ? frame : standing;
            if (clip == null || clip.Count <= 0) continue;
            var at = Math.Clamp(index - frame.Start - (int)actor.Direction * frame.OffSet, 0, clip.Count - 1);
            for (var turn = 0; turn < 3; turn++)
            for (var back = 0; back < clip.Count; back++)
                if (Assets.CachedSprite(library, clip.Start + ((int)actor.Direction + turn) % 3 * clip.OffSet + (at - back + clip.Count) % clip.Count) is { } cached) return cached;
        }
        return null;
    }

    private int warmedShinsuDirections;
    private readonly long[] shinsuWarmRetry = new long[8];

    private void PrepareShinsu(Actor actor, long now)
    {
        var direction = (int)actor.Direction;
        if ((warmedShinsuDirections & (1 << direction)) != 0 || now < shinsuWarmRetry[direction]) return;
        shinsuWarmRetry[direction] = now + 100;
        var ready = true;
        // 先准备当前朝向的两种造型，短暂变身或死亡时不会临时向服务端逐帧取图。
        foreach (var (library, actions) in ShinsuFrames)
        {
            if (Assets.Frames(library)?.Frames is not { } frames) { ready = false; continue; }
            foreach (var action in actions)
                if (frames.TryGetValue(action, out var frame)) ready &= Assets.PrepareAnimation(library, frame, actor.Direction);
        }
        ready &= PrepareClip(OriginalSpellEffects.ShinsuBreath(actor.Direction, 100));
        if (ready) warmedShinsuDirections |= 1 << direction;
    }

    private static readonly (string Library, MirAction[] Actions)[] ShinsuFrames =
    [
        ("Monster/079", [MirAction.Standing, MirAction.Appear, MirAction.Show, MirAction.Hide, MirAction.Die]),
        ("Monster/080", [MirAction.Standing, MirAction.Attack1, MirAction.Die]),
    ];

    private void DrawActor(Actor actor, long now)
    {
        if (actor.Hidden && actor.Id != State.User?.ObjectID) return;
        var position = Screen(Visual(actor, now));
        if (position.X < -250 || position.X > 1300 || position.Y < -250 || position.Y > 900) return;
        if (actor.Kind == ObjectType.Item)
        {
            DrawGroundItem(actor, position, now);
            return;
        }
        if (actor.Kind == ObjectType.Spell)
        {
            if (OriginalSpellEffects.Ground(actor.ActionSpell, actor.Direction, actor.SpellParam) is { } ground)
                DrawClip(ground.Clip, ground.Clip.FrameAt(now - actor.ActionTime, ground.Repeat), position);
            return;
        }
        if (actor.IsShinsu) PrepareShinsu(actor, now);
        if (!actor.Dead && actor.Kind is ObjectType.Player or ObjectType.Monster) VisualState(actor).DeathReady = PrepareDeath(actor);
        var library = ActorLibrary(actor, RenderAction(actor, now));
        var frame = ActorFrame(actor, now, out var index);
        if (frame == null) return;
        var direction = actor.MovementDirectionAt(now);
        var originalTint = OriginalSpellEffects.PoisonColour(actor.Poison);
        var tint = GColor.Color8(originalTint.R, originalTint.G, originalTint.B);
        if (actor.Kind == ObjectType.Player)
        {
            var art = PlayerArt(actor, RenderAction(actor, now));
            if (actor.RidingMount && actor.MountType >= 0 && !actor.Dead)
            {
                // 沿原客户端：马匹帧为人物骑乘帧减416，先画马再画骑手。
                if (MountedBody(actor, frame, index, now) is { } mount)
                    DrawTexture(mount.Texture, position + mount.Offset, new GColor(tint, actor.Hidden ? .5f : 1f));
            }
            Assets.PrepareAnimation(library, frame, direction, art.BodyOffset);
            Assets.PrepareAnimation(art.Hair, frame, direction, art.BodyOffset);
            if (!actor.RidingMount && art.Weapon.Length > 0) Assets.PrepareAnimation(art.Weapon, frame, direction, art.WeaponOffset);
            if (!actor.RidingMount && art.SecondWeapon.Length > 0) Assets.PrepareAnimation(art.SecondWeapon, frame, direction, art.WeaponOffset);
            var opacity = actor.Hidden ? .5f : 1f;
            var body = Assets.Sprite(library, index + art.BodyOffset);
            var entry = VisualState(actor);
            if (body != null || actor.Dead && Assets.PrepareSprite(library, index + art.BodyOffset)) entry.Body = body;
            else if ((entry.Body ?? (actor.Dead ? null : NameBody(actor))) is { } previous)
            {
                DrawTexture(previous.Texture, position + previous.Offset, new GColor(tint, opacity));
                DrawPlayerEffects(actor, now, position);
                return;
            }
            var weaponBehind = direction is MirDirection.Left or MirDirection.Up or MirDirection.UpLeft or MirDirection.DownLeft;
            if (!actor.RidingMount && weaponBehind && actor.Weapon >= 0) DrawSprite(art.Weapon, index + art.WeaponOffset, position, opacity, tint);
            if (!actor.RidingMount && !weaponBehind && art.SecondWeapon.Length > 0) DrawSprite(art.SecondWeapon, index + art.WeaponOffset, position, opacity, tint);
            if (body != null) DrawTexture(body.Texture, position + body.Offset, new GColor(tint, opacity));
            DrawSprite(art.Hair, index + art.BodyOffset, position, opacity, tint);
            if (!actor.RidingMount && !weaponBehind && actor.Weapon >= 0) DrawSprite(art.Weapon, index + art.WeaponOffset, position, opacity, tint);
            if (!actor.RidingMount && weaponBehind && art.SecondWeapon.Length > 0) DrawSprite(art.SecondWeapon, index + art.WeaponOffset, position, opacity, tint);
            QueueEquipmentGlow(actor, art, index, body, position, opacity, now);
            DrawPlayerEffects(actor, now, position);
        }
        else if (actor.Kind == ObjectType.Merchant)
        { if (ActorBody(actor, now) is { } body) DrawTexture(body.Texture, position + body.Offset, tint); }
        else
        {
            Assets.PrepareAnimation(library, frame, direction);
            if (ActorBody(actor, now) is { } body)
            {
                var scale = CompanionPetPresentation.Scale(actor);
                var anchor = new Vector2(24, 16);
                DrawTextureRect(body.Texture, new Rect2(position + anchor + (body.Offset - anchor) * scale, body.Size * scale), false, tint);
            }
        }
        if (actor.Kind == ObjectType.Merchant && State.QuestsAt(actor.Id).FirstOrDefault() is { } quest)
        {
            var progress = State.Quests.GetValueOrDefault(quest.Index);
            var marker = Assets.Sprite("Prguse", 981 + (int)quest.GetQuestIcon(progress != null, progress?.Completed == true) * 2 + (int)(now / 350 % 2));
            var body = Assets.Sprite(library, frame.Start);
            if (marker != null && body != null) DrawTexture(marker.Texture, position + body.Offset + new Vector2(body.Size.X / 2 - 28, -40));
        }
    }

    private void DrawPlayerEffects(Actor actor, long now, Vector2 position)
    {
        var elapsed = (now - actor.ActionTime) * actor.PlayerTiming.ActionSpeedPercent / 100;
        if (!actor.Dead && !actor.Casting && actor.Action is MirAction.Attack1 or MirAction.Attack4)
        {
            var attack = OriginalSpellEffects.Melee(actor.ActionSpell, actor.SpellLevel, actor.Direction, actor.Action == MirAction.Attack4 || elapsed >= 276 && actor.ActionSpell == Spell.DoubleSlash) ??
                (actor.ActionSpell == Spell.None && CombatPresentation.HasBasicSword(State, actor) ? OriginalSpellEffects.BasicSword(actor.Direction) : null);
            if (attack is { } melee && (actor.ActionSpell != Spell.DoubleSlash || elapsed < 552))
                DrawClip(melee, melee.FrameAt(actor.ActionSpell == Spell.DoubleSlash ? elapsed % 276 : elapsed), position);
        }
        if (actor.Dead) return;
        if (actor.MagicShield) DrawClip(new("Magic", 3890, 3, 600), 3890 + (int)(now / 200 % 3), position);
        if (actor.ElementalBarrier) DrawClip(new("Magic3", 1890, 10, 2000), 1890 + (int)(now / 200 % 10), position);
        if (actor.Concentrating && !actor.ConcentrationInterrupted) DrawClip(new("Magic3", 1860, 8, 800), 1860 + (int)(now / 100 % 8), position);
        foreach (var type in actor.Elements.Keys)
        {
            var index = 1630 + ((int)type - 1) * 10;
            DrawClip(new("Magic3", index, 10, 1000), index + (int)(now / 100 % 10), position);
        }
    }
    private void DrawSprite(string library, int index, Vector2 position, float opacity = 1, GColor? tint = null)
    { var image = Assets.Sprite(library, index); var colour = tint ?? Colors.White; colour.A = opacity; if (image != null) DrawTexture(image.Texture, position + image.Offset, colour); }

}
