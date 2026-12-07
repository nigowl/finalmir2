using Godot;
using S = ServerPackets;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private void VerifyExpandedTextureBudget()
    {
        var insert = typeof(ResourceCache).GetMethod("CacheTexture", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        using var pixel = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8); using var texture = ImageTexture.CreateFromImage(pixel);
        using (var cache = new ResourceCache("unused-budget-probe"))
        {
            var logical = new SpriteImage(texture, Vector2.Zero, new Vector2(4096, 4096));
            for (var index = 0; index < 16; index++) insert.Invoke(cache, [("@budget", index), logical]);
            if (cache.TextureBytes != 1024L * 1024 * 1024 || cache.TextureEvictions != 0) throw new Exception("1GiB以内纹理被提前淘汰。");
            cache.CachedSprite("@budget", 0); insert.Invoke(cache, [("@budget", 16), logical]);
            if (cache.TextureBytes != ResourceCache.TextureByteLimit || cache.TextureEvictions != 1 || cache.CachedSprite("@budget", 0) == null || cache.CachedSprite("@budget", 1) != null)
                throw new Exception("超出1GiB未按LRU淘汰最旧纹理。");
        }
        using (var cache = new ResourceCache("unused-count-probe"))
        {
            for (var index = 0; index <= ResourceCache.TextureCountLimit; index++) insert.Invoke(cache, [("@budget", index), null]);
            if (cache.TextureCount != 32768 || cache.TextureEvictions != 1) throw new Exception("纹理张数上限仍提前淘汰或无界增长。");
        }
        GD.Print("PASS native texture budget: logical 1GiB retained, over-budget LRU touch/eviction and 32768-entry cap; only a 1px GPU allocation used.");
    }

    private void VerifyMissingTerrainLibrary()
    {
        using var cache = new ResourceCache("unused-missing-library-probe");
        var field = typeof(ResourceCache).GetField("libraries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var libraries = (Dictionary<string, Task<LibraryFrames>>)field.GetValue(cache)!;
        foreach (var status in new[] { System.Net.HttpStatusCode.NotFound, System.Net.HttpStatusCode.InternalServerError, System.Net.HttpStatusCode.RequestTimeout })
        {
            libraries["@missing"] = Task.FromException<LibraryFrames>(new System.Net.Http.HttpRequestException("素材库回归", null, status));
            if (cache.PrepareSprite("@missing", 0) != (status == System.Net.HttpStatusCode.NotFound) || cache.Sprite("@missing", 0) != null)
                throw new Exception("缺失素材阻断地图，或临时网络错误被当成已就绪。");
        }
        libraries["@missing"] = Task.FromException<LibraryFrames>(new InvalidDataException("校验失败"));
        if (cache.PrepareSprite("@missing", 0)) throw new Exception("校验失败的素材库被跳过。");
        libraries["@missing"] = new TaskCompletionSource<LibraryFrames>().Task;
        if (cache.PrepareSprite("@missing", 0)) throw new Exception("尚在下载的素材库被跳过。");
        GD.Print("PASS native missing terrain library: only explicit 404 completes warmup; 500, timeout, invalid data and pending downloads still wait, no fabricated texture.");
    }

    private async Task VerifyTerrainCache()
    {
        stage = "switched-map warmup and stationary cache stability at screenshot coordinates";
        var probeState = new GameState();
        probeState.Apply(new S.UserInformation { ObjectID = uint.MaxValue, Name = "缓存回归", Location = new Point(331, 261), HP = 1,
            Inventory = [], Equipment = new UserItem[14], QuestInventory = [] });
        var probe = new WorldView { State = probeState, Assets = Client.Assets };
        Client.AddChild(probe);
        try
        {
            await probe.Load("0");
            await Until(() => !probe.Loading && probe.PrefetchedCells > 0 && probe.PrefetchQueueCount == 0 && Client.Assets.PendingDownloads == 0);
            var cached = Client.Assets.CachedFiles; var downloads = Client.Assets.Downloads; var evictions = Client.Assets.TextureEvictions;
            long maxFrame = 0; var previous = Environment.TickCount64;
            for (var sample = 0; sample < 120; sample++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var now = Environment.TickCount64; maxFrame = Math.Max(maxFrame, now - previous); previous = now;
            }
            if (Client.Assets.TextureCount > ResourceCache.TextureCountLimit || Client.Assets.TextureBytes > ResourceCache.TextureByteLimit || Client.Assets.TextureEvictions != evictions ||
                Client.Assets.CachedFiles - cached > 2 || Client.Assets.Downloads != downloads)
                throw new Exception($"Stationary terrain keeps re-reading/evicting cached tiles: disk={Client.Assets.CachedFiles - cached}, downloads={Client.Assets.Downloads - downloads}, evictions={Client.Assets.TextureEvictions - evictions}.");
            await Screenshot("cache-map-331-261");
            GD.Print($"PASS native terrain cache: screenshot coordinate 331,261, initial visible/animated warmup, six-cell margin, textures={Client.Assets.TextureCount}, RGBA={Client.Assets.TextureBytes / 1048576d:F1}MiB, stationary disk reads={Client.Assets.CachedFiles - cached}, downloads={Client.Assets.Downloads - downloads}, max sampled frame={maxFrame}ms.");
        }
        finally { Client.RemoveChild(probe); probe.QueueFree(); }
    }
}
