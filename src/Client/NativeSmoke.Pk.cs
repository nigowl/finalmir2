using Godot;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyPlayerPk()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_DATA_ROOT") ?? "").Contains("/mir2-native.pk.", StringComparison.Ordinal))
            throw new InvalidOperationException("仅允许隔离原TCP对抗试炼。");
        await EnterUiFixture("NativeGuild", "NativeGuildLead");
        var settings = SettingsPanel(); ((CheckBox)settings.FindChild("MovementMode", true, false)).ButtonPressed = true; CloseSettingsPanel(settings);
        using var bot = new GameConnection(); var other = new GameState(); var received = new List<Packet>();
        void Drain()
        {
            while (bot.Received.TryDequeue(out var packet)) { other.Apply(packet); received.Add(packet); }
            if (bot.Errors.TryDequeue(out var error)) throw new IOException(error);
        }
        async Task BotUntil(Func<bool> condition) => await Until(() => { Drain(); return condition(); });
        await ToSignal(GetTree().CreateTimer(5.2), SceneTreeTimer.SignalName.Timeout);
        await bot.Connect(Client.Assets.Host, Client.Assets.GamePort);
        await BotUntil(() => received.OfType<S.Connected>().Any());
        await bot.Send(new C.ClientVersion { VersionHash = [] }); await BotUntil(() => received.OfType<S.ClientVersion>().Any());
        await bot.Send(new C.Login { AccountID = "NativeGM", Password = "Native123" }); await BotUntil(() => received.OfType<S.LoginSuccess>().Any());
        await bot.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index });
        await BotUntil(() => other.User != null && State.Actors.ContainsKey(other.User.ObjectID));
        Client.Send(new C.ChangeAMode { Mode = AttackMode.Peace });
        await Until(() => State.CurrentAttackMode == AttackMode.Peace);
        await ToSignal(GetTree().CreateTimer(1.6), SceneTreeTimer.SignalName.Timeout);
        Client.Send(new C.ChangeAMode { Mode = AttackMode.Group });
        await Until(() => State.CurrentAttackMode == AttackMode.Group && State.AutomaticCombatInfo(other.User!.ObjectID, Environment.TickCount64)?.CanAttack == true);
        stage = "original two-cell thrust damages a normal player";
        var origin = State.User!.Location; var hp = other.User!.HP;
        Client.SelectTarget(other.User.ObjectID);
        await BotUntil(() => other.User.HP < hp);
        if (State.User.Location != origin || !received.OfType<S.ObjectAttack>().Any(packet => packet.ObjectID == State.User.ObjectID && packet.Spell == Spell.Thrusting))
            throw new Exception("两格玩家目标未原地刺杀命中。");
        GD.Print($"PASS native PvP: original two-cell thrust, actual HP {hp}->{other.User.HP}, no local HP simulation.");
        stage = "warrior keeps hitting an actually moving player";
        var previousHp = other.User.HP; var hits = 0; var walks = 0; var nextWalk = Environment.TickCount64;
        var started = Environment.TickCount64;
        while (walks < 7 || hits < 2)
        {
            Drain();
            if (other.User.HP < previousHp) hits++; previousHp = other.User.HP;
            if (Environment.TickCount64 >= nextWalk && walks < 9)
            {
                var before = other.User.Location; await bot.Send(new C.Walk { Direction = MirDirection.Right });
                await BotUntil(() => other.User.Location != before); walks++; nextWalk = Environment.TickCount64 + 620;
            }
            if (Environment.TickCount64 - started > 12000) throw new Exception($"移动玩家追砍未持续命中：walks={walks}, hits={hits}。");
            if (other.Me?.Dead != false) throw new Exception("试炼目标意外死亡。");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (State.User.Location == origin) throw new Exception("没有实际追击移动目标。");
        GD.Print($"PASS native moving PvP pursuit: target walks={walks}, further actual damage events={hits}, HP={other.User.HP}, gap={Functions.MaxDistance(State.User.Location, other.User.Location)}, elapsed={Environment.TickCount64-started}ms.");
        Client.SetDestination(State.User.Location, false);
        await Screenshot("moving-player-pk"); await Client.Quit();
    }
}
