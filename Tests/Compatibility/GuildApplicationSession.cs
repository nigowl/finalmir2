using System.Collections.Concurrent;
using System.Text.Json;
using Mir2.Companion;
using Mir2.Companions;

internal static class GuildApplicationSession
{
    public static async Task Run(string[] args)
    {
        var at = Array.IndexOf(args, "--guild-application-recruiter");
        var port = int.Parse(args[at + 1]); var address = args[at + 2]; var ready = args[at + 3];
        if (port == 7000 || !Path.GetFullPath(ready).Contains("/mir2-heroes.presentation.", StringComparison.Ordinal))
            throw new InvalidOperationException("只允许隔离行会申请验证。");
        using var http = new HttpClient(); using var manifest = JsonDocument.Parse(await http.GetStringAsync(address + "/assets/manifest"));
        var profile = new CompanionProfile { Id = Guid.NewGuid(), Name = "NativeGuildLead", Class = 0, Gender = 0, Enabled = true, Chat = false, LlmMode = 0 };
        var events = new ConcurrentQueue<WorkerEvent>();
        var session = new CompanionSession(new(profile, "NativeGuild", "Native123", true, "127.0.0.1", port, "guild-test", "guild-test",
            CompanionProtocol.Fingerprint, address, manifest.RootElement.GetProperty("version").GetString()!, Path.GetDirectoryName(ready)!, 1),
            e => { events.Enqueue(e); return Task.CompletedTask; });
        session.Begin();
        try
        {
            var until = DateTime.UtcNow.AddMinutes(4);
            while (!File.Exists(ready + ".stop") && DateTime.UtcNow < until)
            {
                session.Control(new("lease"));
                if (events.Any(e => e.Kind == "failed")) throw new Exception(events.First(e => e.Kind == "failed").Reason);
                if (events.Any(e => e.Kind == "entered") && !File.Exists(ready)) File.WriteAllText(ready, "真实陪玩会长已登录");
                await Task.Delay(250);
            }
            if (!File.Exists(ready + ".stop")) throw new TimeoutException("原生申请验证超时。");
            if (!events.Any(e => e.Kind == "guild" && e.Reason.Contains("玩家入会申请"))) throw new Exception("陪玩没有通过原TCP回应申请。");
            Console.WriteLine("PASS original TCP companion recruiter: explicit human application invited with Chat=false and LLM disabled.");
        }
        finally { await session.Stop(); }
    }
}
