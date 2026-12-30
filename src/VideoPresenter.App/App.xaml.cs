// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
//
// 本文件属于视频展台（VideoPresenter）。分发时请随文件一并提供许可条款：
// https://polyformproject.org/licenses/noncommercial/1.0.0
//
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using VideoPresenter.App.Boot;
using VideoPresenter.App.Services;

namespace VideoPresenter.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\UNSA.VP.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private MainWindow? _window;

    /// <summary>主程序首帧耗时（毫秒）。</summary>
    public static long BootElapsedMs { get; private set; }

    /// <summary>lib\ 目录下托管程序集的解析器（打包脚本把依赖统一收进 lib\）。</summary>
    private static readonly string LibProbeDir = System.IO.Path.Combine(AppContext.BaseDirectory, "lib");

    public App()
    {
        // 托管依赖已收进 lib\：即使 deps.json 改写失败，也能按名字从 lib 里找到。
        System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            try
            {
                var path = System.IO.Path.Combine(LibProbeDir, name.Name + ".dll");
                return System.IO.File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
            }
            catch { return null; }
        };

        try
        {
            AppPaths.Initialize();
            AppLog.Initialize();

            // 数据目录状态只写日志，不弹窗、不阻塞。
            // 弹窗（MessageBoxW）是模态的，会卡在这里等用户点确定 ——
            // 那正是"启动慢、以为卡死"的来源之一。设置页里能看到同样的信息。
            if (AppPaths.FallbackReason is not null)
            {
                AppLog.Write("[VP] 数据目录回退：" + AppPaths.DescribeLayout(), "WARN", "Paths");
            }
            else
            {
                AppLog.Write("[VP] " + AppPaths.DescribeLayout(), "INFO", "Paths");
            }
        }
        catch (Exception ex)
        {
            ShowFatalError(new IOException(
                "无法在以下任一位置创建数据目录：\n" +
                "  ① " + Path.Combine(AppPaths.InstallRoot, "Users") + "（安装目录，可能没有写权限）\n" +
                "  ② " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                        "UNSA Studio", "VideoDocumentCamera", "Data", "Users") + "\n" +
                "  ③ " + Path.Combine(Path.GetTempPath(), "VideoDocumentCamera", "Users") + "\n" +
                "请把程序放到你有写权限的目录，或用安装包正常安装后重试。", ex));
            throw;
        }
        UnhandledException += (_, e) =>
        {
            AppLog.Fatal("WinUI.UnhandledException", e.Exception);
            BootSignal.Instance.ReportFailure(e.Exception.Message);
            // Do not mask an unknown fatal UI fault and keep running in a corrupt state.
            e.Handled = false;
        };
        try { InitializeComponent(); }
        catch (Exception ex) { AppLog.Fatal("InitializeComponent", ex); throw; }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // ── ① 线程池预热 ───────────────────────────────────────────────────
        ThreadPool.GetMinThreads(out _, out int ioMin);
        ThreadPool.SetMinThreads(8, Math.Max(ioMin, 8));

        // ── ② 立刻与启动器建立握手（必须早于任何 UI 构造）──────────────────
        //     unpackaged 模式下 LaunchActivatedEventArgs.Arguments 为空，
        //     因此直接读进程命令行。
        BootSignal.Instance.Attach(Environment.GetCommandLineArgs());

        // ── ③ 单实例 ───────────────────────────────────────────────────────
        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            WindowApiService.BroadcastActivate();
            AppLog.CompleteSession();
            Environment.Exit(0);
            return;
        }

        // ── ④ 建主窗口 ─────────────────────────────────────────────────────
        //  任何异常都必须让用户【看得见】，而不是静默闪退。
        //  在窗口创建出来之前，WinUI 的对话框一个都用不了，
        //  所以这里用 Win32 的 MessageBox 兜底。
        try
        {
            _window = new MainWindow();
            _window.Closed += (_, _) =>
            {
                BootSignal.Instance.Dispose();
                _singleInstanceMutex?.Dispose();
                AppLog.CompleteSession();
            };

            _window.Activate();
        }
        catch (Exception ex)
        {
            AppLog.Fatal("Create MainWindow", ex);
            BootSignal.Instance.ReportFailure(ex.Message);
            ShowFatalError(ex);
        }
    }

    private static void ShowFatalError(Exception ex)
    {
        string text =
            "视频展台启动失败。\n\n" +
            ex.GetType().Name + "：" + ex.Message + "\n\n" +
            "技术详情（可截图反馈）：\n" +
            (ex.StackTrace ?? "(无调用栈)");

        MessageBoxW(IntPtr.Zero, text, "视频展台 · 启动失败", 0x00000010 /* MB_ICONERROR */);
    }

    /// <summary>
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    // ══════════ 运行时调优（2026-11-27）══════════
    // runtimeconfig.template.json 里固化了：
    //   · System.GC.Concurrent  = true   后台并发 GC（原先在 csproj 里被误设为 false）
    //   · System.GC.RetainVM    = true   复用虚拟内存段，减少反复申请
    //   · System.Threading.ThreadPool.MinThreads = 4  启动即备好线程
    //   · TieredPGO / QuickJit           首帧解释执行、热点后台优化
    // 这些是运行时层面的开关，必须在 json 里配置；写在这里只是备忘，
    // 改这里的代码不会影响运行时行为 —— 要改请改 runtimeconfig.template.json。

    /// <summary>由 MainWindow 在首帧渲染完成后回调。</summary>
    internal static void ReportWindowReady(Window window)
    {
        BootElapsedMs = BootSignal.Instance.ElapsedMs;
        BootSignal.Instance.NotifyWindowReady(window);
        AppLog.Write(BootSignal.Instance.HasSession
            ? $"[VP-Boot] 主窗口就绪，端到端 {BootElapsedMs} ms（启动器 → WinUI 3 首帧）"
            : "[VP-Boot] 开发模式运行，无启动器计时");

        // ★ 首帧已经交给用户了，现在才做"可以晚一点"的事。
        //   旧数据迁移要扫描并复制可能上百 MB 的文件，
        //   放在构造函数里会让用户在黑屏前多等好几秒。
        _ = RunStartupMaintenanceAsync();
    }

    /// <summary>
    /// 启动后维护任务（首帧之后在后台跑，不占 UI 线程、不阻塞交互）。
    ///
    /// <para>包含：旧数据迁移。将来要加"清理过期缓存""检查更新"之类，
    /// 都挂在这里，别再往构造函数里塞。</para>
    /// </summary>
    private static async Task RunStartupMaintenanceAsync()
    {
        try
        {
            string? note = await AppPaths.ImportLegacyDataAsync().ConfigureAwait(false);
            if (note is not null)
            {
                // 只写日志：迁移是后台发生的，弹模态窗会把刚出来的界面再卡住
                AppLog.Write("[VP] " + note, "INFO", "Paths");
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup maintenance", ex);
        }
    }
}