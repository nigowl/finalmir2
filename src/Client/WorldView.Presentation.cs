using Client.MirObjects;
using Godot;

namespace Crystal.Native;

public partial class WorldView
{
    private const int ItemTransitionMilliseconds = 120;
    private sealed class ActorVisual(Actor actor)
    {
        public readonly Actor Actor = actor;
        public SpriteImage? Body;
        public float ItemScale = 1;
        public long ItemReadyAt = -1, RemovedAt = -1, DeathAction = -1, DeathStarted = -1, DeathSoundAction = -1, Footstep = -1, FootstepMotion = -1;
        public bool DeathReady, DeathSoundPending;
    }
    private readonly Dictionary<uint, ActorVisual> actorVisuals = new();
    internal int FadingItemCount => actorVisuals.Values.Count(entry => entry.RemovedAt >= 0);

    private ActorVisual VisualState(Actor actor)
    {
        if (actorVisuals.TryGetValue(actor.Id, out var entry) && entry.Actor == actor) return entry;
        // 只保留有界显示快照，不延长逻辑对象的点击或拾取资格。
        if (actorVisuals.Count >= 512) actorVisuals.Remove(actorVisuals.Keys.First());
        return actorVisuals[actor.Id] = new ActorVisual(actor);
    }

    private void ProcessActorVisuals(long now)
    {
        if (State.User == null) { actorVisuals.Clear(); return; }
        foreach (var pair in actorVisuals.ToArray())
        {
            var entry = pair.Value;
            if (State.Actors.GetValueOrDefault(pair.Key) == entry.Actor)
            {
                if (entry.DeathSoundPending && entry.Actor.Dead && entry.DeathStarted >= 0 && now - entry.DeathStarted >= ActionDuration(entry.Actor))
                {
                    entry.DeathSoundPending = false;
                    RequestSound(OriginalSoundRules.Dead((Monster)entry.Actor.Image), entry.Actor.Location);
                }
                continue;
            }
            if (entry.Actor.Kind != ObjectType.Item || entry.Body == null)
            { actorVisuals.Remove(pair.Key); continue; }
            if (entry.RemovedAt < 0) entry.RemovedAt = now;
            if (now - entry.RemovedAt >= ItemTransitionMilliseconds) actorVisuals.Remove(pair.Key);
        }
        foreach (var actor in State.Actors.Values)
        {
            if (actor.Kind != ObjectType.Monster || actor.Dead || actor.Hidden || actor.Action != MirAction.Walking ||
                now - actor.MotionTime >= actor.MovementDuration(Actor.MoveDuration)) continue;
            var entry = VisualState(actor);
            if (entry.FootstepMotion != actor.MotionTime && actor.MovementPhaseAt(actor.MotionTime) == 0) entry.Footstep = -1;
            entry.FootstepMotion = actor.MotionTime;
            if (Assets.Frames(ActorLibrary(actor))?.Frames.GetValueOrDefault(MirAction.Walking) is not { } frame) continue;
            var phase = actor.MovementPhaseAt(now);
            var cycle = (long)Math.Floor(phase);
            var index = (phase - cycle) * frame.Count;
            // 原怪物在第1/4帧触地；不同帧数不能都套玩家六帧的时间比例。
            var twoFeet = frame.Count > 4;
            var beat = cycle * (twoFeet ? 2 : 1) + (index >= 4 ? 1 : index >= 1 ? 0 : -1);
            if (beat < 0 || entry.Footstep == beat || frame.Count <= 1) continue;
            entry.Footstep = beat;
            RequestSound(OriginalSoundRules.MonsterStep((Monster)actor.Image, twoFeet && beat % 2 == 1), actor.Location);
        }
    }

    private bool PrepareDeath(Actor actor)
    {
        if (actor.Kind is not (ObjectType.Player or ObjectType.Monster)) return false;
        var library = ActorLibrary(actor, MirAction.Die);
        if (Assets.Frames(library)?.Frames.GetValueOrDefault(MirAction.Die) is not { } frame) return false;
        var art = actor.Kind == ObjectType.Player ? PlayerArt(actor, MirAction.Die) : default;
        var layers = actor.Kind == ObjectType.Player
            ? new[] { (art.Body, art.BodyOffset), (art.Hair, art.BodyOffset), (art.Weapon, art.WeaponOffset), (art.SecondWeapon, art.WeaponOffset) }
            : new[] { (library, 0) };
        foreach (var (name, offset) in layers)
        {
            if (string.IsNullOrEmpty(name)) continue;
            for (var index = 0; index < frame.Count; index++)
                // 每次只推进到首张未就绪帧，沿用现有下载并发与上传预算。
                if (!Assets.PrepareSprite(name, frame.Start + (int)actor.Direction * frame.OffSet + offset + index)) return false;
        }
        return true;
    }

    private long DeathElapsed(Actor actor, long now)
    {
        var entry = VisualState(actor);
        if (entry.DeathAction != actor.ActionTime)
        {
            entry.DeathAction = actor.ActionTime;
            entry.DeathStarted = entry.DeathReady && PrepareDeath(actor) ? actor.ActionTime : -1;
        }
        if (entry.DeathStarted < 0)
        {
            if (PrepareDeath(actor)) entry.DeathStarted = now;
            else if (now - actor.ActionTime < 5000) return 0;
            else
            {
                entry.DeathStarted = actor.ActionTime;
                Assets.Errors.Enqueue($"死亡动作素材加载超时：{ActorLibrary(actor, MirAction.Die)}");
            }
        }
        return Math.Max(0, now - entry.DeathStarted);
    }

    internal bool GroundActor(Actor actor, long now) => actor.Kind == ObjectType.Item ||
        actor.Dead && RenderAction(actor, now) is MirAction.Dead or MirAction.Skeleton;

    internal float GroundItemOpacity(Actor actor, long now)
    {
        var entry = VisualState(actor);
        if (entry.ItemReadyAt < 0) return 0;
        if (entry.RemovedAt < 0) return Math.Clamp((now - entry.ItemReadyAt) / (float)ItemTransitionMilliseconds, 0, 1);
        return Math.Clamp((entry.RemovedAt - entry.ItemReadyAt) / (float)ItemTransitionMilliseconds, 0, 1) *
            (1 - Math.Clamp((now - entry.RemovedAt) / (float)ItemTransitionMilliseconds, 0, 1));
    }

    private void DrawGroundItem(Actor actor, Vector2 position, long now)
    {
        var entry = VisualState(actor);
        if (entry.Body == null)
        {
            var image = Assets.Sprite("DNItems", actor.Image);
            // 原灯笼等只有物品图，确认落地帧确实为空后才缩用原图，避免抢先替换仍在下载的正常落地图。
            if (image == null && Assets.PrepareSprite("DNItems", actor.Image))
            {
                image = Assets.Sprite("Items", actor.Image);
                if (image != null) entry.ItemScale = Mathf.Min(1, 24 / Mathf.Max(image.Size.X, image.Size.Y));
            }
            if (image != null) { entry.Body = image; entry.ItemReadyAt = now; }
        }
        if (entry.Body is { } item)
        {
            var size = item.Size * entry.ItemScale;
            DrawTextureRect(item.Texture, new Rect2(position + (new Vector2(48, 32) - size) / 2, size), false, new Color(1, 1, 1, GroundItemOpacity(actor, now)));
        }
    }
}
