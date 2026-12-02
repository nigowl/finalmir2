using System.Text.Json;
using System.Security.Cryptography;
using Mir2.Hosting;

namespace VersionExport;

internal static class TemplateFiles
{
    internal static void CheckDirectory(string path)
    {
        // 也检查父路径，不能通过嵌套链接把版本数据指向另一个实例。
        for (var current = new DirectoryInfo(path); current != null; current = current.Parent)
            if (current.Exists && current.LinkTarget != null) throw new InvalidDataException("导出不支持符号链接目录：" + path);
    }

    internal static void Copy(ProjectPaths source, string target)
    {
        CheckDirectory(source.Assets);
        CheckDirectory(source.World);
        foreach (var (folder, extensions) in new[] {
            ("maps", new[] { ".map" }), ("libraries", new[] { ".lib" }), ("sounds", new[] { ".wav", ".mp3", ".lst" }) })
        {
            var path = ProjectPaths.SafePath(source.Assets, folder);
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException("缺少资源目录：" + folder);
            CopyTree(path, Path.Combine(target, "assets", folder), extensions);
        }
        var marker = ProjectPaths.SafePath(source.Assets, "import-report.json");
        if (!File.Exists(marker)) throw new InvalidDataException("源版本尚未完成资源导入。");
        File.WriteAllText(Path.Combine(target, "assets", "import-report.json"), "[]\n");
        CopyTree(ProjectPaths.SafePath(source.World, "Configs"), Path.Combine(target, "world", "Configs"), [".ini"]);
        CopyTree(ProjectPaths.SafePath(source.World, "Localization"), Path.Combine(target, "world", "Localization"), [".json"]);
        foreach (var folder in new[] { "NPCs", "SystemScripts", "Quests", "Recipe", "Drops", "Routes", "Events" })
            CopyTree(ProjectPaths.SafePath(source.World, "Envir/" + folder), Path.Combine(target, "world", "Envir", folder), [".txt"]);
        foreach (var name in new[] { "Notice.txt", "LoginNotice.txt", "LineMessage.txt" })
        {
            var path = ProjectPaths.SafePath(source.World, "Envir/" + name);
            if (File.Exists(path)) File.Copy(path, Path.Combine(target, "world", "Envir", name));
        }
        foreach (var folder in new[] { "NameLists", "Values" })
            CopyTree(ProjectPaths.SafePath(source.World, "Envir/" + folder), Path.Combine(target, "world", "Envir", folder), [".txt"], empty: true);
        ResetSetup(Path.Combine(target, "world", "Configs", "Setup.ini"));
    }

    private static void CopyTree(string source, string target, string[] extensions, bool empty = false)
    {
        Directory.CreateDirectory(target);
        if (!Directory.Exists(source)) return;
        CheckDirectory(source);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            if (entry.Name.StartsWith('.') || entry.Name.Equals("backups", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.LinkTarget != null) throw new InvalidDataException("版本中含符号链接：" + entry.FullName);
            if (entry is DirectoryInfo) CopyTree(entry.FullName, Path.Combine(target, entry.Name), extensions, empty);
            else if (extensions.Contains(entry.Extension.ToLowerInvariant()))
            {
                var destination = Path.Combine(target, entry.Name);
                if (empty) File.WriteAllText(destination, ""); else File.Copy(entry.FullName, destination);
            }
        }
    }

    private static void ResetSetup(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("缺少 world/Configs/Setup.ini。");
        var group = "";
        var lines = new List<string>();
        foreach (var line in File.ReadAllLines(path))
        {
            var text = line.Trim();
            if (text.StartsWith('[') && text.EndsWith(']')) group = text[1..^1].Trim().ToLowerInvariant();
            var split = text.IndexOf('=');
            if (split < 0) { lines.Add(line); continue; }
            var key = text[..split].Trim().ToLowerInvariant();
            if (group == "general" && key == "gmpassword") continue;
            lines.Add((group, key) switch {
                ("general", "versionpath") => "VersionPath=./Mir2.Exe",
                ("network", "ipaddress") => "IPAddress=127.0.0.1",
                ("network", "starthttpservice") => "StartHTTPService=False",
                ("network", "httpipaddress") => "HTTPIPAddress=http://127.0.0.1:5679/",
                ("network", "httptrustedipaddress") => "HTTPTrustedIPAddress=127.0.0.1",
                _ => line
            });
        }
        // 空值会被原INI读取器退回固定口令，因此必须生成新口令。
        var general = lines.IndexOf("[General]");
        if (general < 0) { lines.Add("[General]"); general = lines.Count - 1; }
        lines.Insert(general + 1, "GMPassword=" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        File.WriteAllLines(path, lines);
    }

    internal static void WriteInstructions(string target)
    {
        File.WriteAllText(Path.Combine(target, "导出说明.txt"), """
            这是已清除运营数据的玩法版本模板，不是存档备份，也不包含三端程序。
            保留：世界定义、物品价格/商城配置、地图/Lib/声音、配置/脚本/汉化。
            清除：账号、角色、英雄、资产、行会/攻城归属、陪玩档案/模型密钥/用量、
            旧管理密钥、Cookie、历史快照、备份、日志、缓存、封禁与脚本名单/变量内容。
            不包含 import，避免旧账号首次导入复活；管理密钥在新部署首次启动生成。
            GM聊天口令已随机重置；新部署后请在 world/Configs/Setup.ini 重新设置独立口令。
            脚本名单/变量文件保留为空；依赖预置名单/变量的自定义玩法需重新配置。
            使用同一程序版本部署，完整解压到新的版本目录，勿覆盖已有存档。
            两端 appsettings.json 的 Mir2.VersionDirectory 指向此目录，分别设置端口。
            Linux部署到 /devdata/finalmir2/data 时将本目录的内容放入 data 并修正用户权限。
            自定义脚本/公告/配置正文原样保留；其中人工写入的私密信息须在分享前自行检查。
            """ + "\n");
        File.WriteAllText(Path.Combine(target, "export.json"), JsonSerializer.Serialize(new {
            schema = 1, kind = "clean-gameplay-template", programVersion = ProgramVersion.Current,
            exportedUtc = DateTime.UtcNow, volumeBytes = 1L << 30
        }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
