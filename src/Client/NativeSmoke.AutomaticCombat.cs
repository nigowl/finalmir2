using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyAutomaticCombat()
    {
        stage = "real TCP automatic combat permissions and ownership";
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var before = ServiceAssets(); var preferences = WindowField<ClientPreferences>("preferences");
        preferences.SmartBattle = preferences.AutoRoam = preferences.AutoPickup = preferences.AutoSell = preferences.NoMonsterRandom = false;
        preferences.AutoHp = preferences.AutoMp = preferences.AutoRandom = preferences.AutoTown = false;
        using var bot = new GameConnection(); var other = new GameState(); var received = new List<Packet>();
        void Drain() { while (bot.Received.TryDequeue(out var packet)) { other.Apply(packet); received.Add(packet); } if (bot.Errors.TryDequeue(out var error)) throw new IOException(error); }
        async Task BotUntil(Func<bool> condition) => await Until(() => { Drain(); return condition(); });
        try
        {
            await ToSignal(GetTree().CreateTimer(5.2), SceneTreeTimer.SignalName.Timeout);
            await bot.Connect(Client.Assets.Host, Client.Assets.GamePort); await BotUntil(() => received.OfType<S.Connected>().Any());
            await bot.Send(new C.ClientVersion { VersionHash = [] }); await BotUntil(() => received.OfType<S.ClientVersion>().Any());
            await bot.Send(new C.Login { AccountID = "TradeLeft", Password = "Trade123" }); await BotUntil(() => received.OfType<S.LoginSuccess>().Any());
            await bot.Send(new C.StartGame { CharacterIndex = other.Characters.Single().Index });
            await BotUntil(() => other.User != null); await Until(() => State.Actors.ContainsKey(other.User!.ObjectID));
            await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }); Client.Send(new C.AutomaticCombatRequest { Enabled = true });
            await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout); Drain();
            var monster = State.Actors.Values.Single(actor => actor.Name == "归属试炼兽");
            await bot.Send(new C.Attack { Direction = Main.Direction(other.User!.Location, monster.Location), Spell = Spell.None });
            await Until(() => State.AutomaticCombatInfo(monster.Id, Environment.TickCount64) is { OwnedByOthers: true });
            preferences.SkipOwnedMonsters = true;
            if (ClientAutomation.Targets(State, preferences).Any(actor => actor.Id == monster.Id)) throw new Exception("他人实际首击后的经验归属未过滤。");
            preferences.SkipOwnedMonsters = false;
            if (!ClientAutomation.Targets(State, preferences).Any(actor => actor.Id == monster.Id)) throw new Exception("关闭归属过滤仍不能选择原合法怪物。");
            preferences.SkipOwnedMonsters = true; packets.RemoveAll(packet => packet is S.ObjectAttack);
            WindowCall("ToggleAutoBattle"); await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout); WindowCall("StopAutoBattle");
            if (packets.OfType<S.ObjectAttack>().Any(packet => packet.ObjectID == State.User!.ObjectID)) throw new Exception("挂机实际攻击了他人归属怪或和平玩家。");
            Client.Send(new C.ChangeAMode { Mode = AttackMode.All }); await Until(() => State.CurrentAttackMode == AttackMode.All);
            preferences.AutoRetaliate = true; preferences.SmartBattle = true;
            stage = "real player first strike with original hit chance";
            for (var attempt = 0; attempt < 12 && !State.RecentAttacker(other.User.ObjectID, Environment.TickCount64); attempt++)
            {
                await bot.Send(new C.Attack { Direction = Main.Direction(other.User.Location, State.User!.Location), Spell = Spell.None });
                await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout); Drain();
            }
            if (!State.RecentAttacker(other.User.ObjectID, Environment.TickCount64))
                throw new Exception($"真实玩家12次普攻仍未命中：mode={other.CurrentAttackMode}, HP={State.User!.HP}, bot={other.User.Location}, mine={State.User.Location}, packets={string.Join(',', received.TakeLast(12).Select(packet => packet.GetType().Name))}");
            stage = "real automatic retaliation opponent HP loss";
            var hp = other.User.HP; WindowCall("ToggleAutoBattle");
            try { await BotUntil(() => other.User.HP < hp); }
            catch { GD.Print($"Combat diagnostic: active={WindowField<bool>("autoBattleEnabled")}, target={WindowField<uint>("actionTarget")}, samePrefs={ReferenceEquals(preferences, WindowField<ClientPreferences>("preferences"))}, smart={preferences.SmartBattle}, legal={State.AutomaticCombatInfo(other.User.ObjectID, Environment.TickCount64)}, magic={string.Join(',', State.User!.Magics.Select(magic => magic.Spell))}, opponentHP={other.User.HP}, mineMP={State.User.MP}"); throw; }
            WindowCall("StopAutoBattle");
            GD.Print("PASS native actual retaliation: original incoming strike, current attack-mode permission, automatic selection and opponent real HP loss.");
            preferences.AutoRetaliate = false; preferences.AttackPlayers = false;
            if (ClientAutomation.Targets(State, preferences).Any(actor => actor.Kind == ObjectType.Player)) throw new Exception("关闭两个PK选项后仍选择玩家。");
            preferences.AttackPlayers = true; hp = other.User.HP; WindowCall("ToggleAutoBattle");
            await BotUntil(() => other.User.HP < hp); WindowCall("StopAutoBattle");
            Client.Send(new C.ChangeAMode { Mode = AttackMode.Peace }); await Until(() => State.CurrentAttackMode == AttackMode.Peace);
            Client.Send(new C.AutomaticCombatRequest { Enabled = true });
            await Until(() => State.AutomaticCombatInfo(other.User.ObjectID, Environment.TickCount64) is { CanAttack: false });
            if (ClientAutomation.Targets(State, preferences).Any(actor => actor.Id == other.User.ObjectID)) throw new Exception("主动攻击绕过实际和平模式。");
            if (ServiceAssets() != before) throw new Exception("原TCP挂机验证改变装备、背包、品质或金币。");
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
            GD.Print("PASS native automatic combat: original first-hit monster ownership, enabled/disabled targeting, no steal/peace attacks, real retaliation/proactive HP loss, no attack-mode bypass and exact item/gold conservation.");
        }
        finally
        {
            WindowCall("StopAutoBattle"); Client.Send(new C.AutomaticCombatRequest { Enabled = false });
            WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original);
        }
    }
}
