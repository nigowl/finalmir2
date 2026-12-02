using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Mir2.Hosting;
using VersionExport;

try
{
    if (args.Length > 2 || args.Any(arg => arg.StartsWith('-')))
        throw new InvalidDataException("用法：./export-version.sh [版本名或版本目录] [新的输出目录]");
    var root = new ProjectPaths().Root;
    var selected = args.Length > 0 ? args[0] : SelectVersion(root);
    var source = Path.GetFullPath(selected.Contains(Path.DirectorySeparatorChar) || Path.IsPathRooted(selected)
        ? selected : Path.Combine(root, "data", "versions", selected));
    var paths = new ProjectPaths(data: source, runtime: Path.Combine(source, "runtime"));
    if (!Directory.Exists(source)) throw new DirectoryNotFoundException("版本目录不存在。");
    TemplateFiles.CheckDirectory(source);
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MIR2_RUNTIME_ROOT")))
        throw new InvalidDataException("请取消 MIR2_RUNTIME_ROOT，导出仅支持版本内的 runtime，避免选错运行库。");
    var output = Path.GetFullPath(args.Length > 1 ? args[1] : Path.Combine(root, "build", "exports",
        paths.VersionName + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")));
    if (output == source || output.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        throw new InvalidDataException("输出不能位于源版本目录内。");
    if (Path.Exists(output)) throw new IOException("输出目录已存在，请指定新的目录。");
    TemplateFiles.CheckDirectory(Path.GetDirectoryName(output)!);
    TemplateFiles.CheckDirectory(paths.Runtime);
    _ = ProjectPaths.SafePath(source, "runtime/mir2.sqlite3");
    if (!File.Exists(paths.Database)) throw new FileNotFoundException("缺少 runtime/mir2.sqlite3，请先初始化并正常保存此版本。");
    _ = ProjectPaths.SafePath(source, ".server.lock");
    using var versionLock = LockVersion(source);
    var parent = Path.GetDirectoryName(output)!;
    Directory.CreateDirectory(parent);
    var stage = Path.Combine(parent, ".export-" + Guid.NewGuid().ToString("N"));
    if (OperatingSystem.IsWindows()) Directory.CreateDirectory(stage);
    else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    try
    {
        var payload = Path.Combine(stage, "payload");
        var template = Path.Combine(payload, paths.VersionName);
        Directory.CreateDirectory(template);
        Console.WriteLine($"正在导出玩法版本：{paths.VersionName}（源版本必须保持停止）");
        TemplateFiles.Copy(paths, template);
        TemplateDatabase.Create(paths, template);
        TemplateFiles.WriteInstructions(template);
        var archive = Path.Combine(stage, "archive");
        Directory.CreateDirectory(archive);
        var joined = Path.Combine(stage, "verify.zip");
        // macOS自带zip未启用Unicode，先用标准库写UTF-8标记再分卷。
        ZipFile.CreateFromDirectory(payload, joined, CompressionLevel.Optimal, includeBaseDirectory: false, entryNameEncoding: Encoding.UTF8);
        RunZip(stage, "-q", "-s", "1g", joined, "--out", Path.Combine(archive, "version.zip"));
        File.Delete(joined);
        // 分卷ZIP先合并校验所有卷的CRC；大包需要额外一份压缩包的临时空间。
        RunZip(stage, "-q", "-s", "0", Path.Combine(archive, "version.zip"), "--out", joined);
        RunZip(stage, "-T", joined);
        Directory.Move(archive, output);
        Console.WriteLine($"导出完成：{output}\n所有 version.z* 与 version.zip 须放在同一目录，从 version.zip 解压。小于1GiB时仅生成一个ZIP。\n已清除账号、角色、行会归属、陪玩、密钥、备份和脚本运行记录；原版本保持不变。");
    }
    finally { Directory.Delete(stage, recursive: true); }
}
catch (Exception error)
{
    Console.Error.WriteLine("导出失败：" + (error is EndOfStreamException ? "世界快照不完整，未执行导出。" : error.Message));
    Environment.ExitCode = 1;
}

static string SelectVersion(string root)
{
    var directory = Path.Combine(root, "data", "versions");
    var versions = Directory.Exists(directory) ? Directory.GetDirectories(directory).Order().ToArray() : [];
    if (versions.Length == 0) throw new DirectoryNotFoundException("data/versions 下没有版本，请通过参数指定完整版本目录。");
    for (var i = 0; i < versions.Length; i++) Console.WriteLine($"{i + 1}. {Path.GetFileName(versions[i])}");
    Console.Write("选择要导出的版本编号：");
    if (!int.TryParse(Console.ReadLine(), out var index) || index < 1 || index > versions.Length)
        throw new InvalidDataException("版本编号无效。");
    return versions[index - 1];
}

static FileStream LockVersion(string source)
{
    try { return new FileStream(Path.Combine(source, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
    catch (IOException error) { throw new IOException("无法取得版本独占锁，请先正常保存停服，再导出。", error); }
}

static void RunZip(string directory, params string[] arguments)
{
    var start = new ProcessStartInfo("zip") { WorkingDirectory = directory, UseShellExecute = false };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new IOException("不能启动 zip。");
    process.WaitForExit();
    if (process.ExitCode != 0) throw new IOException($"ZIP 打包或完整性校验失败（{process.ExitCode}）。");
}
