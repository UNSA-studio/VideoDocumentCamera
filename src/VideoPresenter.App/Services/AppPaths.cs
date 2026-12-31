// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
using System.IO;
using System.Security.Principal;

namespace VideoPresenter.App.Services;

/// <summary>
/// 应用数据根目录解析。
///
/// 布局约定（便携优先，但绝不因为只读而启动失败）：
///   ① 安装目录可写 → &lt;安装目录&gt;\Users —— 数据跟着程序走，整目录拷走即完整
///   ② 安装目录确实写不进去（只读介质、组策略收紧 ACL、被其他程序占用）
///      → %LOCALAPPDATA%\UNSA Studio\VideoDocumentCamera\Data\Users
///   ③ 连用户配置目录也写不了（极端情况）
///      → %TEMP%\VideoDocumentCamera\Users
///
/// ⚠ 历史教训（2026-11-12）：不要把"装在 Program Files"当成不可写的判据。
///   实测 D:\Program Files 下普通用户照样可写，而且当时那次"不可写"是
///   Obfuscar 混淆改坏了本文件的路径字面量导致的误报。
///   因此这里唯一可信的判据是 CanWrite() 的真实探针写入，不看路径猜。
///
/// 回退不静默：<see cref="FallbackReason"/> 非空时启动会写 WARN 日志，
/// 设置页展示真实数据目录，用户自己能找到文件。
/// 三个候选都写不了才抛异常——那时确实无处可放，必须让用户看见错误。
/// </summary>
public static class AppPaths
{
    public static string InstallRoot => Path.GetFullPath(AppContext.BaseDirectory);

    private static string? _usersRoot;
    private static string? _fallbackReason;
    private static bool _portable = true;

    /// <summary>数据根目录（Users 树的父目录），首次访问时探测确定。</summary>
    public static string UsersRoot => _usersRoot ??= ResolveUsersRoot();

    /// <summary>true 表示数据在安装目录旁（便携）；false 表示已回退到用户目录。</summary>
    public static bool IsPortable => _portable;

    /// <summary>回退原因；null 表示未回退。</summary>
    public static string? FallbackReason => _fallbackReason;

    private static readonly string ResolvedUserKey = ResolveUserKey();
    public static string UserKey => ResolvedUserKey;

    private static string ResolveUserKey()
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? throw new InvalidOperationException("Cannot determine Windows user SID.");
        }
        // Used only by the cross-platform diagnostics test harness.
        return "test-user";
    }

    private static string ResolveUsersRoot()
    {
        string portable = Path.Combine(InstallRoot, "Users");
        if (CanWrite(portable))
        {
            _portable = true;
            _fallbackReason = null;
            return portable;
        }

        string reason = $"安装目录不可写：{portable}";
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
        {
            string candidate = Path.Combine(local, "UNSA Studio", "VideoDocumentCamera", "Data", "Users");
            if (CanWrite(candidate))
            {
                _portable = false;
                _fallbackReason = reason;
                return candidate;
            }
        }

        string temp = Path.Combine(Path.GetTempPath(), "VideoDocumentCamera", "Users");
        if (CanWrite(temp))
        {
            _portable = false;
            _fallbackReason = reason + "；临时目录兜底，重启后可能被清理";
            return temp;
        }

        // 无处可写：交回便携路径，让 Initialize 抛出具名错误。
        _portable = true;
        _fallbackReason = reason + "；且无任何可写回退目录";
        return portable;
    }

    /// <summary>目录可创建且能真实落盘一个探针文件，才算可写。</summary>
    private static bool CanWrite(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(1);
                stream.Flush(true);
            }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string Profile => Path.Combine(UsersRoot, UserKey);
    public static string Config => Path.Combine(Profile, "Config");
    public static string SettingsFile => Path.Combine(Config, "settings.json");
    public static string Logs => Path.Combine(Profile, "Logs");
    public static string Archives => Path.Combine(Logs, "Archives");
    public static string Crashes => Path.Combine(Profile, "Crashes");
    public static string NativeDumps => Path.Combine(UsersRoot, "Shared", "CrashDumps");
    public static string Photos => Path.Combine(Profile, "Media", "Photos");
    public static string Scans => Path.Combine(Profile, "Media", "Scans");
    public static string Recordings => Path.Combine(Profile, "Media", "Recordings");
    public static string Cache => Path.Combine(Profile, "Cache");
    public static string Temp => Path.Combine(Profile, "Temp");
    public static string Migration => Path.Combine(Profile, "Migration");
    public static string SessionFile => Path.Combine(Profile, "session.json");

    /// <summary>是否已经完成初始化（含皮肤、目录、探针）。</summary>
    private static bool _initialized;

    /// <summary>
    /// 创建目录并做一次真实写入探针。
    /// <para>
    /// 幂等：App 构造函数与 AppLog.Initialize 都会调到这里，重复执行毫无意义，
    /// 而且每次都要 fsync —— 在机械盘或杀软扫描目录时这一下能吃 50~200ms，
    /// 直接体现为"点了图标半天不出窗口"。用 <see cref="_initialized"/> 挡住。
    /// </para>
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;

        // 迁移放到后台：它可能要复制几百 MB 照片，
        // 放在启动路径上等于让用户盯着空窗口等。
        // 具体迁移在 App 首帧之后再触发（见 AppPaths.StartLegacyImportInBackground）。
        foreach (var path in new[] { Config, Logs, Archives, Crashes, Photos, Scans, Recordings, Cache, Temp, Migration })
        {
            // 已存在就不碰文件系统元数据，省掉一次 stat + 可能的 ACL 检查
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }
        Environment.SetEnvironmentVariable("TEMP", Temp);
        Environment.SetEnvironmentVariable("TMP", Temp);
        Environment.SetEnvironmentVariable("TMPDIR", Temp);

        // 探针：只要能创建 + 写入 1 字节就够证明可写。
        // 不需要 Flush(true) —— 那会把数据真正落盘，等磁盘转一圈。
        // 后续所有写入如果因权限失败，会以真实异常暴露，探针不必替它们把关。
        string probe = Path.Combine(Profile, ".write-test-" + Guid.NewGuid().ToString("N"));
        using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   1, FileOptions.DeleteOnClose))
        {
            stream.WriteByte(1);
        }

        _initialized = true;
    }

    /// <summary>
    /// 在后台把旧数据目录的内容搬回当前数据目录，完成后通过返回值告知结果。
    ///
    /// <para><b>为什么是"后台"</b></para>
    /// <para>
    /// 迁移可能要复制几百 MB 照片。放在启动路径上，用户看到的是黑屏等待；
    /// 放到线程池里，界面先出来、能用，迁移在背后完成。
    /// 唯一代价是极短时间内用户可能看不到刚迁移的照片 —— 但那种情况本身
    /// 就是"上一次运行把数据写到了别处"，用户还没开始用，没有感知。
    /// </para>
    /// </summary>
    public static Task<string?> ImportLegacyDataAsync() => Task.Run(TryImportLegacyData);

    /// <summary>
    /// 把旧数据目录里的内容搬回当前数据目录。
    ///
    /// <para><b>为什么需要这一步</b></para>
    /// <para>
    /// 2026-11-12 那次混淆故障期间，程序误判"安装目录不可写"，
    /// 于是数据被写进了 %LOCALAPPDATA%。混淆修好之后程序又回到便携模式，
    /// 但它只看 &lt;安装目录&gt;\Users —— 用户之前拍的照片、保存的设置
    /// 会"凭空消失"。所以启动时若便携目录还是空的，就去旧位置捞一次。
    /// </para>
    /// <para>
    /// 只搬不删：源目录保持原样，用户可以自己核对后再清理。
    /// 只在目标为空时才搬，绝不覆盖新版已经写入的数据。
    /// </para>
    /// </summary>
    private static string? TryImportLegacyData()
    {
        try
        {
            string target = Path.Combine(UsersRoot, UserKey);

            // 日志和配置会先于迁移写入；只能用完成标记判断是否已迁移。
            string marker = Path.Combine(target, "Migration", "legacy-import.complete");
            if (File.Exists(marker)) return null;

            foreach (string legacyRoot in EnumerateLegacyRoots())
            {
                if (string.Equals(Path.GetFullPath(legacyRoot), Path.GetFullPath(UsersRoot),
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                string source = Path.Combine(legacyRoot, UserKey);
                if (!HasPayload(source)) continue;

                CopyDirectory(source, target);
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                File.WriteAllText(marker, "Legacy import completed; existing files retained.");
                return $"已从旧数据目录迁移：{source} → {target}";
            }

            return null;
        }
        catch (Exception ex)
        {
            // 迁移是尽力而为：失败绝不能挡住启动，否则又变成"打不开的程序"
            return $"旧数据迁移失败（不影响启动）：{ex.Message}";
        }
    }

    /// <summary>候选的旧数据根目录，按可信度排序。</summary>
    private static IEnumerable<string> EnumerateLegacyRoots()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
            yield return Path.Combine(local, "UNSA Studio", "VideoDocumentCamera", "Data", "Users");

        // 旧安装目录（安装路径从 Program Files\UNSA Studio\vdc 改为 UNSA-Studio\VDC 之前装过的话）
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "UNSA Studio", "vdc", "Users");
            yield return Path.Combine(programFiles, "UNSA Studio", "VDC", "Users");
            yield return Path.Combine(programFiles, "UNSA-Studio", "vdc", "Users");
        }

        yield return Path.Combine(Path.GetTempPath(), "VideoDocumentCamera", "Users");
    }

    /// <summary>目录里有没有"真东西"（Media 下有文件，或存在 settings.json）。</summary>
    private static bool HasPayload(string profileDir)
    {
        if (!Directory.Exists(profileDir)) return false;
        if (File.Exists(Path.Combine(profileDir, "Config", "settings.json"))) return true;
        try
        {
            return Directory.EnumerateFiles(profileDir, "*", SearchOption.AllDirectories).Any();
        }
        catch
        {
            return false;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(source, target, StringComparison.OrdinalIgnoreCase));
        }
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string dest = file.Replace(source, target, StringComparison.OrdinalIgnoreCase);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            // 目标已存在就跳过，绝不覆盖当前版本的数据
            if (!File.Exists(dest)) File.Copy(file, dest);
        }
    }

    public static bool IsInsideUsers(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return false;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(UsersRoot)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    public static string PhotoDirectory(string? configured)
    {
        string path = !string.IsNullOrWhiteSpace(configured) && IsInsideUsers(configured) ? configured : Photos;
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>供启动日志使用的一句话说明，让用户一眼看出数据到底写在哪。</summary>
    public static string DescribeLayout() => IsPortable
        ? $"数据目录（便携）：{UsersRoot}"
        : $"数据目录（已回退）：{UsersRoot}；原因：{FallbackReason}";
}