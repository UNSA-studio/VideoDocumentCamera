// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
//
// 本文件属于视频展台（VideoPresenter）。分发时请随文件一并提供许可条款：
// https://polyformproject.org/licenses/noncommercial/1.0.0
//
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using VideoPresenter.App.Services;
using VideoPresenter.App.ViewModels;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace VideoPresenter.App;

/// <summary>
/// 主窗口（WinUI 3）。
///
/// <para><b>配色</b>：不设置任何自定义颜色，靠 XAML 里的系统主题资源自动跟随系统。
/// 本类只负责在系统主题发生变化时同步 DWM 非客户区，并更新状态栏提示文字。</para>
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly ICameraService _camera;

    /// <summary>x:Bind 的数据源（必须在 InitializeComponent 之前赋值）。</summary>
    public MainViewModel Vm { get; }

    private IntPtr _hwnd;
    private Win32.SUBCLASSPROC? _subclassProc;

    private SoftwareBitmapSource? _previewSource;
    private int _previewWidth;
    private int _previewHeight;

    /// <summary>上一帧还没画完时丢弃新帧，避免 UI 线程被采集帧淹没。</summary>
    private int _framePending;
    /// <summary>上次提交到 UI 的帧时间（Environment.TickCount64，毫秒）。</summary>
    private long _lastFrameSubmitTicks;
    /// <summary>
    /// 预览帧最小间隔（毫秒）。
    /// 33ms ≈ 30fps —— 展台看静态纸张足够，同时把 UI 线程占用压到原来的 1/2。
    /// 想更顺滑可降到 16（60fps），但 1080p 下会明显吃 CPU，不值得。
    /// </summary>
    private const int PreviewMinIntervalMs = 33;
    private bool _closing;
    private bool _closeAllowed;
    private UiWatchdog? _watchdog;
    private long _recordNextTick;
    private bool _firstImageLogged;

    private bool _isFullScreen;

    public MainWindow()
    {
        _camera = new WinRtCameraService();
        Vm = new MainViewModel(_camera);

        InitializeComponent();

        Title = "视频展台";

        // ── 自定义标题栏：右侧系统按钮保持原生绘制 ─────────────────────────
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // ── 窗口大小与居中 ─────────────────────────────────────────────────
        AppWindow.Resize(new SizeInt32(1180, 760));
        CenterOnScreen();

        // ── 系统材质：Win11 用 Mica，降级到 Acrylic；失败则退化为实色 ────────
        TryApplySystemBackdrop();

        // ── 事件 ───────────────────────────────────────────────────────────
        RootGrid.Loaded += OnRootLoaded;
        RootGrid.ActualThemeChanged += OnActualThemeChanged;

        Vm.PropertyChanged += OnViewModelPropertyChanged;
        // 全屏不再由 ViewModel 请求 —— 程序恒定全屏，见 SetFullScreen。

        _camera.FrameAvailable += OnFrameAvailable;

        AppWindow.Closing += OnAppWindowClosing;

        // 拍照时若画面上有批注，把批注一起渲染进截图
        Vm.CaptureComposer = ComposeFrameWithAnnotationsAsync;
        Vm.BeforeCameraChangeAsync = () => _recorder is { IsRecording: true } || _recordStopTask is { IsCompleted: false } ? StopRecordingAsync() : Task.CompletedTask;

        // 设置变化时实时生效（热键开关 / 批注默认值）
        Vm.Settings.PropertyChanged += OnSettingsChanged;

        // 把设置里的批注默认值应用到工具栏
        ApplyInkSettings();

        // 旋转 90°/270° 时需要重算画面尺寸（WinUI 没有 LayoutTransform）
        PreviewContainer.SizeChanged += (_, _) => OnPreviewSizeChanged();

        // ★ 关闭系统标题栏必须在窗口显示【之前】完成，否则不生效
        ApplyWindowChrome();
    }

    /// <summary>设置项变化时实时生效。</summary>
    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.HotkeyCaptureEnabled):
            case nameof(AppSettings.HotkeyFullScreenEnabled):
                ApplyHotKeySettings();
                break;

            case nameof(AppSettings.InkColor):
            case nameof(AppSettings.InkThickness):
                ApplyInkSettings();
                break;
        }
    }

    /// <summary>按设置注册 / 注销全局热键。</summary>
    private void ApplyHotKeySettings()
    {
        if (_hwnd == IntPtr.Zero) return;

        // 先全部注销，再按开关重新注册
        WindowApiService.UnregisterHotKey(_hwnd, WindowApiService.HotKeyCapture);
        WindowApiService.UnregisterHotKey(_hwnd, WindowApiService.HotKeyFullScreen);

        if (Vm.Settings.HotkeyCaptureEnabled)
        {
            WindowApiService.RegisterHotKey(_hwnd, WindowApiService.HotKeyCapture,
                Win32.MOD_CONTROL | Win32.MOD_ALT, 0x50 /* P */);
        }

        if (Vm.Settings.HotkeyFullScreenEnabled)
        {
            WindowApiService.RegisterHotKey(_hwnd, WindowApiService.HotKeyFullScreen,
                Win32.MOD_CONTROL | Win32.MOD_ALT, 0x46 /* F */);
        }
    }
/// <summary>
    /// 设备热插拔检测。
    /// <para>
    /// 原先只有手动「刷新」按钮。这里用轻量轮询：<b>只在当前没有任何设备时才重扫</b> ——
    /// 这样把展台插上后会自动出现在下拉框里，而已有设备时不会白白消耗 CPU。
    /// </para>
    /// <para>
    /// 之所以不用 WinRT 的 DeviceWatcher：unpackaged 应用里它需要额外的线程与事件订阅管理，
    /// 而"数量变了就重扫"用轮询已经足够。
    /// </para>
    /// </summary>
    private void StartDeviceWatcher()
    {
        if (_deviceTimer is not null) return;

        _deviceTimer = DispatcherQueue.CreateTimer();
        _deviceTimer.Interval = TimeSpan.FromSeconds(3);
        _deviceTimer.Tick += (_, _) =>
        {
            if (!Vm.Settings.AutoDetectDevices) return;

            // 已经有设备就不再反复扫；只有"一个都没找到"时才持续重试
            if (Vm.Devices.Count == 0 && Vm.RefreshDevicesCommand.CanExecute(null))
            {
                Vm.RefreshDevicesCommand.Execute(null);
            }
        };
        _deviceTimer.Start();
    }

    /// <summary>把设置里的批注默认颜色 / 粗细应用到工具栏。</summary>
    private void ApplyInkSettings()
    {
        try
        {
            string s = Vm.Settings.InkColor.TrimStart('#');
            if (s.Length >= 8)
            {
                _annotationColor = Color.FromArgb(
                    Convert.ToByte(s.Substring(0, 2), 16),
                    Convert.ToByte(s.Substring(2, 2), 16),
                    Convert.ToByte(s.Substring(4, 2), 16),
                    Convert.ToByte(s.Substring(6, 2), 16));
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 解析设置里的批注颜色失败：{ex}");
        }

        AnnotationThickness.Value = Vm.Settings.InkThickness;
    }

    // ══════════════════════ 初始化 ══════════════════════

    private void TryApplySystemBackdrop()
    {
        try
        {
            if (MicaController.IsSupported())
            {
                // BaseAlt：更接近资源管理器 / 设置应用的观感
                SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                AppLog.Write("[VP] 已启用 Mica 材质");
            }
            else if (DesktopAcrylicController.IsSupported())
            {
                SystemBackdrop = new DesktopAcrylicBackdrop();
                AppLog.Write("[VP] 已启用 Acrylic 材质（系统不支持 Mica）");
            }
        }
        catch (Exception ex)
        {
            // Win10 等环境下静默退化：界面使用系统主题的实色背景，观感依旧正确
            AppLog.Write($"[VP] 系统材质不可用，退化为实色背景：{ex}");
        }
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        // DWM 圆角 + 非客户区深浅色（窗口阴影 / 边框与内容一致）
        WindowApiService.ApplyFluentChrome(_hwnd, RootGrid.ActualTheme == ElementTheme.Dark);

        // 接收 WM_HOTKEY / 激活广播
        _subclassProc = SubclassProc;
        Win32.SetWindowSubclass(_hwnd, _subclassProc, 1, UIntPtr.Zero);

        // 热键是否注册由设置决定（可在设置面板里开关）
        ApplyHotKeySettings();

        // 设备热插拔：没设备时自动重扫，插上就能自动出现
        StartDeviceWatcher();
        _watchdog = new UiWatchdog(DispatcherQueue);

        UpdateThemeIndicator();

        // ★ 首帧已经画完 —— 等一个低优先级回合。
        //   顺序很重要：先全屏，再报告就绪。
        //   这样启动器的 Splash 消失时，用户看到的就是已经全屏的界面，
        //   而不是先看到一个 1180×760 的小窗再"啪"地跳成全屏。
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            // 恒定全屏：不再受设置控制（旧 settings.json 里的 StartFullScreen 仅作兼容保留）
            SetFullScreen(true);

            // 把存放在设置里的开关同步到实际状态（注册表 / 辅助线 / 状态栏与工具栏位置）
            ApplyGuides();
            ApplyStatusBarPosition();
            ApplyToolbarPosition();
            ApplyWindowChrome();
            ApplyAutoStart(Vm.Settings.AutoStartWithWindows);

            // ★ 设备扫描不再挡在启动路径上。
            //
            // 旧顺序是 Vm.Initialize() → 立刻枚举视频设备。
            // DeviceInformation.FindAllAsync 会逐个询问每台设备的驱动，
            // 接了外置展台/多个虚拟摄像头时能卡 1~3 秒。
            // 这段时间里界面已经画出来了，用户却点不动（IsRefreshing 挡着），
            // 观感就是"启动了但卡住"。
            //
            // 现在：先报告就绪（启动器的 Splash 立刻消失），
            // 再让扫描在后台跑。扫描完成前界面照常可交互（能开设置、能看素材），
            // 只是设备列表暂时为空 —— 比卡住好得多。
            App.ReportWindowReady(this);
            _ = Vm.BeginStartupScanAsync();
        });
    }

    // ══════════════════════ 窗口消息 ══════════════════════

    private IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
                                UIntPtr uIdSubclass, UIntPtr dwRefData)
    {
        // 另一个实例请求前置
        if (uMsg == WindowApiService.WM_VP_ACTIVATE)
        {
            BringToFront();
            return IntPtr.Zero;
        }

        if (uMsg == Win32.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case WindowApiService.HotKeyCapture:
                    if (Vm.CaptureCommand.CanExecute(null)) Vm.CaptureCommand.Execute(null);
                    return IntPtr.Zero;

                case WindowApiService.HotKeyFullScreen:
                    // Ctrl+Alt+F 现在用于复位画面缩放：
                    // 恒定全屏后"切换全屏"没有意义，但这个热键用户已经记住了，
                    // 留着当"一键回到原样"比直接作废更符合直觉。
                    ResetPreviewTransform();
                    Vm.SetStatus("画面已复位");
                    return IntPtr.Zero;
            }
        }

        // ── 键盘快捷键（窗口级处理）──
        //
        // 为什么不用 XAML 的 KeyboardAccelerator：
        //   WinUI 3 的 KeyboardAccelerator 会在鼠标/触摸【悬停到所属元素】时
        //   弹出按键提示气泡；而它注册在 RootGrid 上会覆盖整个窗口 ——
        //   表现就是"指针移到画面区域就冒出一个 Esc 键盘帽"。
        //   窗口消息没有任何视觉副作用。
        // 本应用恒定全屏，Esc / F11 不再切换窗口形态：
        //   Esc —— 优先关设置浮层；否则复位画面缩放（放大后想退回原状最顺手）
        //   F11 —— 保留空实现（老用户肌肉记忆里按了不该有反应，也不该退出）
        if (uMsg == 0x0100 /* WM_KEYDOWN */)
        {
            int vk = wParam.ToInt32();
            if (vk == 0x1B /* VK_ESCAPE */)
            {
                if (_settingsOpen) { HideSettings(); return IntPtr.Zero; }
                ResetPreviewTransform();
                return IntPtr.Zero;
            }
            if (vk == 0x7A /* VK_F11 */)
            {
                return IntPtr.Zero;
            }
        }

        return Win32.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void BringToFront()
    {
        Activate();
        if (_hwnd != IntPtr.Zero) Win32.SetForegroundWindow(_hwnd);
    }

    // ══════════════════════ 主题跟随 ══════════════════════

    /// <summary>
    /// WinUI 运行时会在系统主题变化时自动刷新所有 ThemeResource。
    /// 这里只做两件"系统资源管不到"的事：
    /// ① 同步 DWM 非客户区（窗口边框 / 阴影）；
    /// ② 更新状态栏提示文字。
    /// </summary>
    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        WindowApiService.SetImmersiveDarkMode(_hwnd, sender.ActualTheme == ElementTheme.Dark);
        UpdateThemeIndicator();
    }

    private void UpdateThemeIndicator()
    {
        bool dark = RootGrid.ActualTheme == ElementTheme.Dark;
        string mode = dark ? "深色" : "浅色";
        ThemeModeText.Text = $"跟随系统（{mode}）";
        Vm.ThemeModeText = ThemeModeText.Text;
    }

    // ══════════════════════ 采集帧 ══════════════════════

    private void OnFrameAvailable(object? sender, EventArgs args)
    {
        if (_closing) return;
        // Recorder is fed off the capture callback at its requested cadence; bounded queue remains in RecordingService.
        long now = Environment.TickCount64;
        if (_recorder is { IsRecording: true } recorder && !_recordFrameBusy && now >= _recordNextTick)
        {
            _recordFrameBusy = true;
            _recordNextTick = now + Math.Max(1, 1000 / Vm.Settings.RecordFps);
            try { var bytes = _camera.GrabFrameBytes(); if (bytes is not null) recorder.WriteOwnedFrame(bytes); }
            catch (Exception ex) { AppLog.Error("Feed recorder", ex); }
            finally { _recordFrameBusy = false; }
        }

        // ★ 冻结期间直接早退：不取帧、不入队、不提交。
        //   仅把 Image 藏起来是不够的 —— 那样相机帧仍在走 GrabStill +
        //   SetBitmapAsync，UI 线程照样被占满，冻结的意义（降负载、定格）
        //   一个都拿不到。录像不受影响：它在上面已经取过帧了。
        if (_frozen) return;

        // ── 帧率上限 ──
        // 相机回调可能是 60fps，但预览不需要 60fps：
        //   ① 触摸屏一体机的显示刷新本身多为 50/60Hz，超过就是白做功；
        //   ② 每帧都要做一次全图 Copy + SetBitmapAsync（GPU 上传），
        //      1080p 下一次约 3~6ms，60fps 会吃掉 20%~35% 的 UI 线程；
        //   ③ 展台看的是静态纸张，60fps 与 30fps 在观感上几乎无差异。
        // 用 Environment.TickCount64 做廉价节流，不加锁、不分配。
        long nowMs = Environment.TickCount64;
        if (nowMs - _lastFrameSubmitTicks < PreviewMinIntervalMs) return;

        // At most one bitmap submission is queued or in flight. No unbounded dispatcher backlog.
        if (Interlocked.CompareExchange(ref _framePending, 1, 0) != 0) return;

        // ★ 取帧 + Copy 全部丢给线程池。
        //   这一步旧代码是直接在相机回调线程里做的，看起来"不在 UI 线程"没问题，
        //   但相机回调线程同时还要维持采集节奏 —— 一次 8MB 拷贝（2~4ms）
        //   会把回调拖住，导致相机丢帧、FPS 掉。
        //   现在让回调线程立刻返回，拷贝与提交在池线程上串起来。
        _lastFrameSubmitTicks = nowMs;
        _ = Task.Run(async () =>
        {
            SoftwareBitmap? snapshot = null;
            try
            {
                snapshot = await _camera.GrabStillAsync();
                if (snapshot is null) { Interlocked.Exchange(ref _framePending, 0); return; }

                var captured = snapshot;
                snapshot = null;   // 所有权移交给 UI 闭包
                if (!DispatcherQueue.TryEnqueue(async () =>
                {
                    var clock = Stopwatch.StartNew();
                    try
                    {
                        if (_closing) return;
                        if (captured.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || captured.BitmapAlphaMode != BitmapAlphaMode.Premultiplied)
                            throw new InvalidOperationException("Display requires BGRA8/Premultiplied; received " + captured.BitmapPixelFormat + "/" + captured.BitmapAlphaMode);
                        if (_previewSource is null) { _previewSource = new SoftwareBitmapSource(); PreviewSurface.Source = _previewSource; }
                        await _previewSource.SetBitmapAsync(captured);
                        CompareLiveImage.Source = _previewSource;
                        if (_camera is WinRtCameraService camera) camera.ReportPresented();
                        Vm.UpdateFrameInfo(captured.PixelWidth, captured.PixelHeight);
                        _previewWidth = captured.PixelWidth; _previewHeight = captured.PixelHeight;
                        if (!_firstImageLogged)
                        {
                            _firstImageLogged = true;
                            AppLog.Write($"FIRST_IMAGE_SUBMITTED {captured.PixelWidth}x{captured.PixelHeight}; SetBitmapAsync={clock.Elapsed.TotalMilliseconds:F2}ms", category: "Display");
                        }
                    }
                    catch (Exception ex) { AppLog.Error("SetBitmapAsync/Image.Source", ex); Vm.SetStatus("画面显示失败：" + ex.Message); }
                    finally { captured.Dispose(); Interlocked.Exchange(ref _framePending, 0); }
                }))
                {
                    captured.Dispose();
                    Interlocked.Exchange(ref _framePending, 0);
                    AppLog.Write("Dispatcher rejected preview frame", "WARN", "Display");
                }
            }
            catch (Exception ex)
            {
                snapshot?.Dispose();
                Interlocked.Exchange(ref _framePending, 0);
                AppLog.Error("Acquire preview snapshot", ex);
            }
        });
    }
    // ── 窗口级动作 ─────────────────────────────────────────────────────
    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsTopmost):
                if (AppWindow.Presenter is OverlappedPresenter presenter)
                    presenter.IsAlwaysOnTop = Vm.IsTopmost;
                break;

            case nameof(MainViewModel.IsRightPanelOpen):
                AnimateRightPanel(Vm.IsRightPanelOpen);
                break;

            case nameof(MainViewModel.IsAnnotating):
                SetAnnotationMode(Vm.IsAnnotating);
                break;

            case nameof(MainViewModel.IsComparing):
                SetCompareMode(Vm.IsComparing);
                break;
        }
    }

    /// <summary>
    /// 素材栏的折叠 / 展开动画。
    /// <para>
    /// 为什么不用直接设 Visibility：那样是"啪"地一下消失/出现，非常生硬。
    /// 这里对 Border.Width 做 240ms 缓动（GridLength 本身不可动画，所以要绕到 Width 上），
    /// 折叠动画播完后再设 Collapsed，避免内容溢出。
    /// </para>
    /// </summary>
    private void AnimateRightPanel(bool open)
    {
        if (RightPanel is null) return;

        if (open) RightPanel.Visibility = Visibility.Visible;

        var animation = new DoubleAnimation
        {
            To = open ? 252.0 : 0.0,
            Duration = new Duration(TimeSpan.FromMilliseconds(240)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            // Width 会影响布局，必须显式允许"依赖动画"，否则会被跳过
            EnableDependentAnimation = true,
        };

        Storyboard.SetTarget(animation, RightPanel);
        Storyboard.SetTargetProperty(animation, "Width");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);

        if (!open)
        {
            storyboard.Completed += (_, _) => RightPanel.Visibility = Visibility.Collapsed;
        }

        storyboard.Begin();
    }

    // ══════════════════════ 批注 ══════════════════════
    //
    //  WinUI 3 没有 InkCanvas（那是 UWP / WPF 的控件），所以笔迹要自己实现：
    //     PointerPressed  → 新建一条 Polyline 并捕获指针
    //     PointerMoved    → 往 Polyline 里追加点
    //     PointerReleased → 结束这一笔
    //  鼠标、触摸、手写笔走的是同一套 Pointer 事件，因此三种输入都支持。

    private readonly List<Microsoft.UI.Xaml.Shapes.Polyline> _annotations = new();
    private Microsoft.UI.Xaml.Shapes.Polyline? _currentStroke;
    private uint _activePointerId;
    private bool _eraserMode;
    private Color _annotationColor = Colors.Red;
    private double _rotationAngle;

    /// <summary>
    /// 进入 / 退出批注模式。
    /// <para>
    /// <b>⚠ 画布不能跟着隐藏。</b>
    /// 批注的语义是「画在画面上并留在画面上」——
    /// 退出批注模式只是不再接受新的笔迹，已有的笔迹必须继续可见。
    /// 所以这里只切换 IsHitTestVisible（是否响应指针），Visibility 恒为 Visible。
    /// 笔迹的清除只有两条途径：用户用橡皮擦擦、或退出软件。
    /// </para>
    /// </summary>
    private void SetAnnotationMode(bool on)
    {
        AnnotationCanvas.Visibility = Visibility.Visible;
        AnnotationCanvas.IsHitTestVisible = on;
        AnnotationToolbar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

        // 批注开启时把手势交给批注层：ManipulationMode=None 后，
        // 预览容器的捏合/拖动不再抢事件，画笔可以连续画不被"缩放"打断。
        // 关闭批注时恢复 缩放 + 平移，双指捏合立刻可用。
        // 注意要显式列出，别用 System —— System 含 Rotate，两指稍一打角度
        // 画面就会跟着旋转，展台场景里那是纯粹的误触。
        PreviewContainer.ManipulationMode = on
            ? ManipulationModes.None
            : ManipulationModes.Scale | ManipulationModes.TranslateX | ManipulationModes.TranslateY;

        if (!on) EndStroke(null);
    }

    private void AnnotationCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(AnnotationCanvas);
        _activePointerId = pt.PointerId;

        // ── 橡皮擦：擦掉笔画所经过的那一段（不是整笔）──
        if (_eraserMode)
        {
            // 捕获指针，这样拖到画布之外也能持续收到 Moved
            try { AnnotationCanvas.CapturePointer(e.Pointer); }
            catch { /* 忽略 */ }

            ResetEraseThrottle();
            EraseAtThrottled(pt.Position);
            return;
        }

        // 只响应主键：鼠标需要左键按下；触摸 / 笔尖天然是按下的。
        // ⚠ WinUI 3 的 PointerPoint 【没有】 PointerDevice 属性（那是 UWP 版 API），
        //   设备类型必须从 PointerRoutedEventArgs.Pointer 上取。
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse &&
            !pt.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _currentStroke = new Microsoft.UI.Xaml.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(_annotationColor),
            StrokeThickness = AnnotationThickness.Value,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        _currentStroke.Points.Add(pt.Position);

        AnnotationCanvas.Children.Add(_currentStroke);
        _annotations.Add(_currentStroke);

        AnnotationCanvas.CapturePointer(e.Pointer);
    }

    private void AnnotationCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(AnnotationCanvas);

        // ── 橡皮擦拖动：连续擦除 ──
        if (_eraserMode)
        {
            if (pt.PointerId != _activePointerId) return;

            // 鼠标可能在按键松开后仍然送来 Moved，需要主动收尾
            if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse &&
                !pt.Properties.IsLeftButtonPressed)
            {
                EndStroke(e);
                return;
            }

            EraseAtThrottled(pt.Position);
            return;
        }

        if (_currentStroke is null) return;

        if (pt.PointerId != _activePointerId) return;

        // 鼠标可能在按键松开后仍然送来 Moved，需要主动收尾
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse &&
            !pt.Properties.IsLeftButtonPressed)
        {
            EndStroke(e);
            return;
        }

        _currentStroke.Points.Add(pt.Position);
    }

    private void AnnotationCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
        => EndStroke(e);

    private void EndStroke(PointerRoutedEventArgs? e)
    {
        if (_currentStroke is null) return;

        if (e is not null)
        {
            try { AnnotationCanvas.ReleasePointerCapture(e.Pointer); }
            catch { /* 指针已释放 */ }
        }

        _currentStroke = null;
    }

    /// <summary>橡皮擦半径（画布像素），取自设置。</summary>
    private double EraserRadius => Vm.Settings.EraserThickness;

    /// <summary>上一次执行擦除的位置（用于节流，避免每帧重建笔画导致卡顿）。</summary>
    private Point _lastErasePoint;
    private bool _hasErasedOnce;

    /// <summary>
    /// 橡皮擦入口（带节流）。
    ///
    /// <para><b>为什么要节流</b></para>
    /// <para>
    /// 局部擦除需要遍历所有笔迹的所有顶点，并重建被擦中的笔画。
    /// PointerMoved 每秒能来 100+ 次，每次都做全量重建会明显卡顿 ——
    /// 表现就是"一帧一帧地擦"。这里要求指针至少移动了 1/4 橡皮半径才处理一次。
    /// </para>
    /// </summary>
    private void EraseAtThrottled(Point p)
    {
        if (_hasErasedOnce)
        {
            double dx = p.X - _lastErasePoint.X;
            double dy = p.Y - _lastErasePoint.Y;
            double minStep = Math.Max(2.0, EraserRadius * 0.25);

            if (dx * dx + dy * dy < minStep * minStep) return;
        }

        _lastErasePoint = p;
        _hasErasedOnce = true;

        EraseAt(p);
    }

    /// <summary>一次擦除动作结束时调用（下次按下时重新开始）。</summary>
    private void ResetEraseThrottle() => _hasErasedOnce = false;

    /// <summary>
    /// 局部擦除：把落在橡皮范围内的顶点从笔画中剔除，剩余部分按连续性拆成若干条新笔画。
    ///
    /// <para><b>为什么不能简单地删掉点</b></para>
    /// <para>
    /// WinUI 3 没有 InkCanvas（那是 UWP / WPF 的），笔画就是一条 Polyline。
    /// 若只删掉中间的点，Polyline 会把前后两点直接连起来 ——
    /// 视觉上就是"擦出一个窟窿但多了一条横线"。所以必须按连续性把剩下的顶点拆成多段。
    /// </para>
    /// </summary>
    private void EraseAt(Point p)
    {
        double r2 = EraserRadius * EraserRadius;

        var victims = new List<Microsoft.UI.Xaml.Shapes.Polyline>();
        var additions = new List<Microsoft.UI.Xaml.Shapes.Polyline>();

        foreach (var stroke in _annotations)
        {
            if (stroke.Points.Count == 0) continue;

            var segments = new List<List<Point>>();
            var current = new List<Point>();

            foreach (var v in stroke.Points)
            {
                double dx = v.X - p.X;
                double dy = v.Y - p.Y;

                if (dx * dx + dy * dy <= r2)
                {
                    // 命中：断开当前段
                    if (current.Count >= 2) segments.Add(current);
                    current = new List<Point>();
                }
                else
                {
                    current.Add(v);
                }
            }

            if (current.Count >= 2) segments.Add(current);

            // 本笔完全没被擦到 → 保持原样
            if (segments.Count == 1 && segments[0].Count == stroke.Points.Count) continue;

            victims.Add(stroke);

            foreach (var seg in segments)
            {
                var nl = new Microsoft.UI.Xaml.Shapes.Polyline
                {
                    Stroke = stroke.Stroke,
                    StrokeThickness = stroke.StrokeThickness,
                    StrokeLineJoin = stroke.StrokeLineJoin,
                    StrokeStartLineCap = stroke.StrokeStartLineCap,
                    StrokeEndLineCap = stroke.StrokeEndLineCap,
                };

                foreach (var v in seg) nl.Points.Add(v);
                additions.Add(nl);
            }
        }

        if (victims.Count == 0) return;

        foreach (var v in victims)
        {
            AnnotationCanvas.Children.Remove(v);
            _annotations.Remove(v);
        }

        foreach (var a in additions)
        {
            AnnotationCanvas.Children.Add(a);
            _annotations.Add(a);
        }
    }

    /// <summary>命中测试：点是否落在某条笔画的顶点附近（顶点足够密集，够用）。</summary>
    private static bool HitTestStroke(Microsoft.UI.Xaml.Shapes.Polyline stroke, Point p, double tolerance = 10)
    {
        double t2 = tolerance * tolerance;

        foreach (var v in stroke.Points)
        {
            double dx = v.X - p.X;
            double dy = v.Y - p.Y;
            if (dx * dx + dy * dy <= t2) return true;
        }

        return false;
    }

    private void PenButton_Click(object sender, RoutedEventArgs e)
    {
        _eraserMode = false;
        PenButton.IsChecked = true;
        EraserButton.IsChecked = false;
    }

    private void EraserButton_Click(object sender, RoutedEventArgs e)
    {
        _eraserMode = true;
        EraserButton.IsChecked = true;
        PenButton.IsChecked = false;
    }

    private void AnnotationColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;

        try
        {
            string s = hex.TrimStart('#');

            byte r = Convert.ToByte(s.Substring(0, 2), 16);
            byte g = Convert.ToByte(s.Substring(2, 2), 16);
            byte b = Convert.ToByte(s.Substring(4, 2), 16);
            byte a = s.Length >= 8 ? Convert.ToByte(s.Substring(6, 2), 16) : (byte)255;

            _annotationColor = Color.FromArgb(a, r, g, b);
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 解析批注颜色失败：{ex}");
        }
    }

    private void UndoAnnotation_Click(object sender, RoutedEventArgs e)
    {
        if (_annotations.Count == 0) return;

        var last = _annotations[^1];
        _annotations.RemoveAt(_annotations.Count - 1);
        AnnotationCanvas.Children.Remove(last);
    }

    private void ClearAnnotation_Click(object sender, RoutedEventArgs e)
    {
        _annotations.Clear();
        AnnotationCanvas.Children.Clear();
    }

    private void ExitAnnotation_Click(object sender, RoutedEventArgs e)
        => Vm.IsAnnotating = false;

    // ══════════════════════ 对比 ══════════════════════

    /// <summary>进入 / 退出对比模式（左：选中素材；右：实时画面）。</summary>
    private void SetCompareMode(bool on)
    {
        if (on)
        {
            var snap = Vm.SelectedSnapshot;
            if (snap is null)
            {
                Vm.SetStatus("对比模式：请先在右侧素材栏选择一张图片");
                Vm.IsComparing = false;
                return;
            }

            // 左侧加载素材原图
            CompareSnapshotImage.Source = new BitmapImage { UriSource = new Uri(snap.FilePath) };

            // 右侧用当前的实时帧
            CompareLiveImage.Source = _previewSource;

            CompareLayer.Visibility = Visibility.Visible;
            Vm.SetStatus($"对比中：{snap.FileName}（左） ⟷ 实时画面（右）");
        }
        else
        {
            CompareLayer.Visibility = Visibility.Collapsed;
            CompareSnapshotImage.Source = null;
            CompareLiveImage.Source = null;
        }
    }

    // ══════════════════════ OCR ══════════════════════

    private async void Ocr_Click(object sender, RoutedEventArgs e)
    {
        var frame = _camera.GrabStill();
        if (frame is null)
        {
            Vm.SetStatus("OCR：当前没有可用画面");
            return;
        }

        try
        {
            // 优先中文，其次跟随系统，最后英文。
            // 具体能用哪种，取决于系统是否安装了对应的 OCR 语言包。
            var engine =
                Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hans"))
                ?? Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
                ?? Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));

            if (engine is null)
            {
                await ShowTextDialogAsync("OCR 不可用",
                    "系统未安装任何 OCR 语言包。\n\n" +
                    "可到「设置 → 时间和语言 → 语言和区域」中，\n" +
                    "为中文或英文语言添加「光学字符识别」可选功能，然后重试。");
                return;
            }

            Vm.SetStatus($"OCR 识别中…（语言：{engine.RecognizerLanguage.DisplayName}）");

            var result = await engine.RecognizeAsync(frame);
            string text = result?.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(text))
            {
                await ShowTextDialogAsync("OCR 结果",
                    "未识别到文字。\n\n提示：让文字尽量占满画面、光线均匀、避免反光。");
                Vm.SetStatus("OCR 完成：未识别到文字");
            }
            else
            {
                // 顺手复制到剪贴板，方便直接粘贴到课件里
                try
                {
                    var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    dp.SetText(text);
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
                }
                catch { /* 剪贴板被占用时忽略 */ }

                await ShowTextDialogAsync("OCR 结果（已复制到剪贴板）", text);
                Vm.SetStatus($"OCR 完成：识别到 {text.Length} 个字符，已复制到剪贴板");
            }
        }
        catch (Exception ex)
        {
            Vm.SetStatus($"OCR 失败：{ex.Message}");
            AppLog.Write($"[VP] OCR 失败：{ex}");
        }
        finally
        {
            frame.Dispose();
        }
    }

    /// <summary>弹出一个可选中 / 复制的文本对话框。</summary>
    private async Task ShowTextDialogAsync(string title, string text)
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 160,
        };

        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer { Content = box, MaxHeight = 420 },
            CloseButtonText = "关闭",
            XamlRoot = RootGrid.XamlRoot,
        };

        await dialog.ShowAsync();
    }

    // ══════════════════════ 录像 ══════════════════════

    private RecordingService? _recorder;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _recordTimer;
    private volatile bool _recordFrameBusy;
    private Task? _recordStopTask;

    /// <summary>设备热插拔轮询定时器。</summary>
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _deviceTimer;

    private async void Record_Click(object sender, RoutedEventArgs e)
    {
        if (_recorder is { IsRecording: true })
        {
            await StopRecordingAsync();
            return;
        }

        StartRecording();
    }

    private void StartRecording()
    {
        if (_closing || _recordStopTask is { IsCompleted: false }) return;
        if (_recorder is { IsStopping: true })
        {
            Vm.SetStatus("上一段录像仍在收尾，请稍候");
            return;
        }
        if (Vm.IsSwitching || !Vm.IsPreviewing)
        {
            Vm.SetStatus("录像：请先连接设备并开始预览");
            return;
        }

        // 用当前帧尺寸作为录制分辨率
        var probe = _camera.GrabStill();
        if (probe is null)
        {
            Vm.SetStatus("录像：当前没有可用画面");
            return;
        }

        int width = probe.PixelWidth;
        int height = probe.PixelHeight;
        probe.Dispose();

        string dir = AppPaths.Recordings;
        string path = Path.Combine(dir, $"录像_{DateTime.Now:yyyyMMdd_HHmmss_fffffff}.mp4");

        _recorder ??= new RecordingService();

        // 帧率与码率取自设置
        int fps = Vm.Settings.RecordFps;
        int bitrate = Vm.Settings.RecordBitrateMbps * 1_000_000;

        if (!_recorder.Start(path, width, height, fps, bitrate))
        {
            Vm.SetStatus("录像：启动失败（详见诊断日志）");
            return;
        }

        // 按钮切到「停止」状态
        RecordIcon.Glyph = "\uE71A";                       // Stop
        RecordIcon.Foreground = new SolidColorBrush(Colors.Red);
        RecordLabel.Text = "停止";

        // 每秒刷新一次状态栏，显示录制时长
        _recordTimer = DispatcherQueue.CreateTimer();
        _recordTimer.Interval = TimeSpan.FromSeconds(1);
        _recordTimer.Tick += async (_, _) =>
        {
            if (_recorder is not { IsRecording: true }) return;
            if (!_camera.IsRunning)
            {
                await StopRecordingAsync();
                return;
            }

            Vm.SetStatus($"● 录像中 {_recorder.Duration:mm\\:ss}   ·   {Path.GetFileName(_recorder.OutputPath)}");

            // 时长上限（0 = 不限）：到点自动停，避免忘关录像把磁盘写满
            double limitMinutes = Vm.Settings.RecordMaxMinutes;
            if (limitMinutes > 0 && _recorder.Duration.TotalMinutes >= limitMinutes)
            {
                await StopRecordingAsync();
                if (!_closing && _recorder is { LastStopSucceeded: true })
                    Vm.SetStatus($"已达录像时长上限（{limitMinutes:0} 分钟），已自动停止");
            }
        };
        _recordTimer.Start();

        Vm.SetStatus($"● 录像中 00:00   ·   {Path.GetFileName(path)}");
    }

    private Task StopRecordingAsync()
    {
        if (_recordStopTask is { IsCompleted: false }) return _recordStopTask;
        return _recordStopTask = StopRecordingCoreAsync();
    }

    private async Task StopRecordingCoreAsync()
    {
        _recordTimer?.Stop();
        _recordTimer = null;
        RecordButton.IsEnabled = false;
        RecordLabel.Text = "保存中…";
        var recorder = _recorder;
        string? path = recorder?.OutputPath;
        try
        {
            // Draining the encoder and finalizing MP4 must not block the UI dispatcher.
            if (recorder is not null) await Task.Run(recorder.Stop);
            if (!_closing && !string.IsNullOrEmpty(path))
                Vm.SetStatus(recorder is { LastStopSucceeded: true }
                    ? $"录像已保存：{Path.GetFileName(path)}"
                    : "录像尚未成功完成，可能仍在收尾或编码失败，请查看诊断日志");
        }
        catch (Exception ex)
        {
            AppLog.Error("Stop recording", ex);
            if (!_closing) Vm.SetStatus($"录像保存失败：{ex.Message}");
        }
        finally
        {
            RecordIcon.Glyph = "\uE714";
            RecordIcon.ClearValue(FontIcon.ForegroundProperty);
            RecordLabel.Text = "录像";
            RecordButton.IsEnabled = !_closing;
        }
    }

    // ══════════════════════ 批注合成（烧录进截图） ══════════════════════

    /// <summary>
    /// 把「实时画面 + 批注」渲染成一张位图，交给 ViewModel 保存。
    /// <para>
    /// 没有批注时返回 null —— 调用方会用相机原始帧（保持全分辨率）。
    /// 有批注时用 RenderTargetBitmap，分辨率等于预览控件在屏幕上的实际尺寸。
    /// </para>
    /// </summary>
    private async Task<SoftwareBitmap?> ComposeFrameWithAnnotationsAsync()
    {
        // 设置里可以关闭"截图包含批注"
        if (!Vm.Settings.BurnAnnotationsIntoPhoto) return null;

        if (_annotations.Count == 0) return null;

        var rtb = new RenderTargetBitmap();

        // ★ 拍照前临时摘掉"纯视觉辅助层"。
        //
        // 这几层是给老师现场看的，不属于教学内容：
        //   · 黑屏层  —— 全黑，拍进去就是一张全黑照片
        //   · 聚光灯遮罩 —— 拍进去画面 70% 是黑的，只有一个小圆亮
        //   · 三分线辅助格 —— 辅助线不该出现在学生的教材截图里
        //
        // 用 Visibility 而不是 Opacity：RenderTargetBitmap 渲染的是视觉树，
        // Visibility=Collapsed 的元素完全不参与渲染，成本最低也最可靠。
        // 最后统一在 finally 里恢复，避免拍照失败时界面永久卡在黑屏。
        var restore = new List<(UIElement Element, Visibility Visibility)>();
        void Hide(UIElement? element)
        {
            if (element is null || element.Visibility != Visibility.Visible) return;
            restore.Add((element, element.Visibility));
            element.Visibility = Visibility.Collapsed;
        }

        try
        {
            Hide(BlackoutLayer);
            Hide(SpotlightLayer);
            Hide(GuidesLayer);

            await rtb.RenderAsync(PreviewContainer);
            var pixels = await rtb.GetPixelsAsync();
            return SoftwareBitmap.CreateCopyFromBuffer(
                pixels,
                BitmapPixelFormat.Bgra8,
                rtb.PixelWidth,
                rtb.PixelHeight,
                BitmapAlphaMode.Premultiplied);
        }
        finally
        {
            // 逆序恢复，视觉上不会出现中间的半成品状态
            for (int i = restore.Count - 1; i >= 0; i--)
                restore[i].Element.Visibility = restore[i].Visibility;
        }
    }

    // ══════════════════════ 旋转尺寸补偿 ══════════════════════

    /// <summary>
    /// 旋转 90° / 270° 时的尺寸补偿。
    /// <para>
    /// WinUI 没有 WPF 的 LayoutTransform，RenderTransform 不参与布局测量，
    /// 所以旋转后画面仍按「原宽 × 原高」的比例做 Uniform 缩放，视觉上会留白。
    /// 这里把 Image 的布局尺寸交换一下，让 Uniform 按旋转后的比例计算。
    /// </para>
    /// </summary>
    private void UpdateRotationLayout()
    {
        bool swap = Math.Abs(_rotationAngle % 180) == 90;

        if (swap)
        {
            double w = PreviewContainer.ActualWidth;
            double h = PreviewContainer.ActualHeight;

            if (w <= 0 || h <= 0) return;

            PreviewSurface.Width = h;
            PreviewSurface.Height = w;
        }
        else
        {
            // 回到自动尺寸
            PreviewSurface.Width = double.NaN;
            PreviewSurface.Height = double.NaN;
        }
    }

    // ══════════════════════ 旋转 ══════════════════════

    /// <summary>顺时针旋转 90°（0° → 90° → 180° → 270° 循环）。</summary>
    private void Rotate_Click(object sender, RoutedEventArgs e)
    {
        _rotationAngle = (_rotationAngle + 90) % 360;
        PreviewRotate.Angle = _rotationAngle;

        // 90°/270° 时需要交换画面布局尺寸，否则会留白
        UpdateRotationLayout();

        Vm.SetStatus(_rotationAngle == 0
            ? "画面方向：正常"
            : $"画面方向：已旋转 {_rotationAngle:0}°");
    }

    /// <summary>
    /// 把 ToggleButton 的选中态与真实状态对齐。
    ///
    /// <para>
    /// 为什么必须显式同步：<c>Click</c> 触发时 ToggleButton 已经自己翻转了
    /// IsChecked。而镜像这种三态循环是拿按钮当「点一下换一档」用的，
    /// 第三档（关闭）必须显示成未选中 —— 系统自动翻转做不到这一点。
    /// 每档结束后用真实状态覆盖一次 IsChecked，视觉与内部状态才不会脱节。
    /// </para>
    /// </summary>
    private static void SyncToggleState(object sender, bool on)
    {
        if (sender is ToggleButton toggle && toggle.IsChecked != on)
            toggle.IsChecked = on;
    }

    // ══════════════════════ 镜像 ══════════════════════
    // 展台场景里镜像不是"花活"：多数实物展台的摄像头是俯拍 + 部分机型会自动
    // 左右翻转，老师写字时会发现"我写的字是反的"。三态循环（无 / 左右 / 上下）
    // 比单个开关更实用 —— 上下翻转用来把倒着放的教材转正，不必依赖旋转（旋转
    // 90° 会把 16:9 的画面变成竖屏，反而更小）。
    private int _mirrorState;   // 0=不镜像 1=左右 2=上下

    private void Mirror_Click(object sender, RoutedEventArgs e)
    {
        _mirrorState = (_mirrorState + 1) % 3;
        ApplyMirror();

        // 三态循环用 IsChecked 表达"非关闭"：左右/上下都算开启。
        // 选中态由系统绘制，老师不用读标签也能看出翻过。
        SyncToggleState(sender, _mirrorState != 0);

        Vm.SetStatus(_mirrorState switch
        {
            1 => "镜像：左右翻转",
            2 => "镜像：上下翻转",
            _ => "镜像：已关闭",
        });
    }

    private void ApplyMirror()
    {
        // ScaleX=-1 是左右镜像，ScaleY=-1 是上下镜像。
        // RenderTransformOrigin 设成 0.5,0.5，绕中心翻而不是绕左上角翻。
        PreviewFlip.ScaleX = _mirrorState == 1 ? -1 : 1;
        PreviewFlip.ScaleY = _mirrorState == 2 ? -1 : 1;

        // 按钮上给出当前状态，避免老师忘了自己翻过
        MirrorLabel.Text = _mirrorState switch { 1 => "左右", 2 => "上下", _ => "镜像" };
    }

    // ══════════════════════ 冻结画面 ══════════════════════
    //
    // 希沃的「冻结」：把当前这一帧钉住，摄像头继续采集但界面不再刷新。
    // 用途很实在 —— 讲某道题时手要离开画面去指黑板，画面却还在动会分散注意力；
    // 或者想让学生盯着某一行字，而老师已经在翻下一页。
    //
    // 实现上【不能】只改 Image 的可见性：那样相机帧仍会走 SoftwareBitmapSource
    // 的 SetBitmapAsync，白白消耗 UI 线程。这里在 OnFrameAvailable 里直接早退，
    // 冻结期间一帧都不提交，CPU 占用立刻掉下来。
    private bool _frozen;

    private void Freeze_Click(object sender, RoutedEventArgs e)
    {
        _frozen = !_frozen;

        FreezeIcon.Glyph = _frozen ? "\uE768" : "\uE769";
        FreezeLabel.Text = _frozen ? "解冻" : "冻结";
        SyncToggleState(sender, _frozen);

        // 冻结期间把已挂起的提交也放掉，否则会卡在半路
        if (_frozen) Interlocked.Exchange(ref _framePending, 0);

        Vm.SetStatus(_frozen ? "画面已冻结（再点一次解冻）" : "画面已恢复实时");
    }

    // ══════════════════════ 黑屏 ══════════════════════
    //
    // 只遮画面不遮工具栏 —— 否则用户没法把黑屏关掉（希沃这里也踩过坑，
    // 早期版本黑屏后要按键盘才能恢复）。
    private bool _blackout;

    private void Blackout_Click(object sender, RoutedEventArgs e)
    {
        _blackout = !_blackout;
        BlackoutLayer.Visibility = _blackout ? Visibility.Visible : Visibility.Collapsed;
        // 图标用"眼睛"/"眼睛划掉"区分状态，只换文字太容易被忽略
        BlackoutIcon.Glyph = _blackout ? "\uE7B3" : "\uE890";
        BlackoutLabel.Text = _blackout ? "显示" : "黑屏";
        SyncToggleState(sender, _blackout);
        Vm.SetStatus(_blackout ? "黑屏中（再点一次恢复画面）" : "画面已恢复");
    }

    // ══════════════════════ 聚光灯 ══════════════════════
    //
    // 压暗整个画面，只在中间留一个亮圆。用途：讲某一行小字时让学生只看那里。
    //
    // 画法：一整块半透明黑 + 用 EvenOdd 填充规则的 Path 挖一个圆洞。
    // 相比"四块黑边拼接"，这种画法在圆移动 / 缩放时只有一条几何路径需要重算，
    // 不必重排四个矩形，拖动时不会闪。
    private bool _spotlight;
    private double _spotRadius = 140;
    private Windows.Foundation.Point _spotCenter;

    private void Spotlight_Click(object sender, RoutedEventArgs e)
    {
        _spotlight = !_spotlight;
        SpotlightLayer.Visibility = _spotlight ? Visibility.Visible : Visibility.Collapsed;
        SpotlightLabel.Text = _spotlight ? "关" : "聚光";
        SyncToggleState(sender, _spotlight);

        if (_spotlight)
        {
            // 首次打开时把圆放在画面中央
            _spotCenter = new Windows.Foundation.Point(PreviewContainer.ActualWidth / 2, PreviewContainer.ActualHeight / 2);
            if (double.IsNaN(_spotCenter.X) || _spotCenter.X <= 0) _spotCenter = new Windows.Foundation.Point(400, 300);
            UpdateSpotlight();
            Vm.SetStatus("聚光灯：滚轮调整大小，拖动移动位置");
        }
        else
        {
            Vm.SetStatus("聚光灯已关闭");
        }
    }

    /// <summary>重算遮罩路径：整块区域 + 一个圆洞（EvenOdd 让洞真正透出来）。</summary>
    private void UpdateSpotlight()
    {
        double w = PreviewContainer.ActualWidth;
        double h = PreviewContainer.ActualHeight;
        if (w <= 0 || h <= 0) return;

        // 圆不能超出画面，同时保证半径有下限，否则聚光灯变成一个点
        double r = Math.Clamp(_spotRadius, 24, Math.Max(24, Math.Min(w, h) / 2));
        _spotRadius = r;
        _spotCenter.X = Math.Clamp(_spotCenter.X, r, w - r);
        _spotCenter.Y = Math.Clamp(_spotCenter.Y, r, h - r);

        var geometry = new Microsoft.UI.Xaml.Media.GeometryGroup
        {
            FillRule = Microsoft.UI.Xaml.Media.FillRule.EvenOdd,
        };

        var outer = new Microsoft.UI.Xaml.Media.RectangleGeometry
        {
            Rect = new Windows.Foundation.Rect(0, 0, w, h),
        };
        var hole = new Microsoft.UI.Xaml.Media.EllipseGeometry
        {
            Center = _spotCenter,
            RadiusX = r,
            RadiusY = r,
        };

        geometry.Children.Add(outer);
        geometry.Children.Add(hole);
        SpotlightMask.Data = geometry;

        Canvas.SetLeft(SpotlightRing, _spotCenter.X - r);
        Canvas.SetTop(SpotlightRing, _spotCenter.Y - r);
        SpotlightRing.Width = r * 2;
        SpotlightRing.Height = r * 2;
    }

    /// <summary>聚光灯开着时，滚轮调圆的大小（而不是缩放整个画面）。</summary>
    private bool HandleSpotlightWheel(PointerRoutedEventArgs e)
    {
        if (!_spotlight) return false;
        var pt = e.GetCurrentPoint(PreviewContainer);
        int delta = pt.Properties.MouseWheelDelta;

        // 滚轮同时也可以移动圆心：按住圆附近时以指针为中心放大
        _spotCenter = pt.Position;
        _spotRadius = Math.Clamp(_spotRadius * (delta > 0 ? 1.12 : 1 / 1.12), 24, 2000);
        UpdateSpotlight();
        return true;
    }

    /// <summary>画面尺寸变化时重算聚光灯（窗口全屏切换、工具栏隐藏等都会触发）。</summary>
    private void OnPreviewSizeChanged()
    {
        if (_spotlight) UpdateSpotlight();
        UpdateRotationLayout();
    }

    // ══════════════════════ 设置面板 ══════════════════════

    private async void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        await ShowSettingsAsync();
    }

    // ══════════════════════ 设置浮层 ══════════════════════

    private bool _settingsOpen;

    /// <summary>
    /// 打开设置浮层。
    /// <para>
    /// <b>每次打开都重置到动画起始状态</b> —— 这正是当初用 ContentDialog 的毛病：
    /// 它复用同一份内容元素，而 XAML 过渡动画只在元素首次加载时播放，
    /// 所以第二次打开起就没有动画了。自绘浮层由 Storyboard 显式驱动，不存在这个问题。
    /// </para>
    /// </summary>
    private Task ShowSettingsAsync()
    {
        if (_settingsOpen) return Task.CompletedTask;
        _settingsOpen = true;

        SyncSettingsControls();

        // ① 重置到起始状态
        //
        // ⚠ 关键：不要在 Overlay 上用 Opacity 做淡入。
        //   如果 Storyboard 因任何原因没能生效（目标无效 / 动画被系统禁用），
        //   Opacity 就会【永久停在 0】—— 表现就是"设置打不开"。
        //   现在遮罩保持完全不透明，动画只作用在卡片的位移与缩放上：
        //   即使动画失败，浮层也是可见的。
        SettingsCardTransform.Y = 24;
        SettingsOverlay.Opacity = 1;
        SettingsOverlay.Visibility = Visibility.Visible;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var sb = new Storyboard();

        // 卡片上浮。
        //
        // ⚠ Storyboard.SetTarget 必须传【元素本体】（SettingsCard），
        //   不能传 RenderTransform 对象（SettingsCardTransform）——
        //   传后者时属性路径 "(UIElement.RenderTransform).(...)" 无法解析，
        //   动画会静默失败，表现就是"设置弹出来没有动画"。
        var moveY = new DoubleAnimation
        {
            To = 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(280)),
            EasingFunction = ease,
        };
        Storyboard.SetTarget(moveY, SettingsCard);
        Storyboard.SetTargetProperty(moveY, "(UIElement.RenderTransform).(TranslateTransform.Y)");
        sb.Children.Add(moveY);

        sb.Begin();

        return Task.CompletedTask;
    }

    private void CloseSettings_Click(object sender, RoutedEventArgs e) => HideSettings();

    private void SettingsOverlay_Tapped(object sender, TappedRoutedEventArgs e) => HideSettings();

    /// <summary>关闭设置浮层（带出场动画）。</summary>
    private void HideSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;

        // 出场同样不用 Opacity（理由见 ShowSettingsAsync）
        SettingsOverlay.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// 按设置把工具栏停靠到 上 / 下 / 左 / 右。
    ///
    /// <para><b>实现思路</b></para>
    /// <para>
    /// 工具栏、预览区、素材栏都住在同一个网格里（4 列 × 3 行），
    /// 换位置只需改 Grid.SetRow / SetColumn 与行列尺寸 ——
    /// 未使用的行列宽/高置 0，所以工具栏只会出现在一个位置。
    /// 这样不必为"工具栏换边"去搬动整棵 XAML 树。
    /// </para>
    /// <para>
    /// 停靠到上/下时，工具栏内部改为横向排列（竖条横过来就是横条）。
    /// 素材栏始终固定在右侧，不受影响。
    /// </para>
    /// </summary>
    private void ApplyToolbarPosition()
    {
        if (ToolBar is null || PreviewContainer is null || RightPanel is null) return;

        var cols = ContentArea.ColumnDefinitions;
        var rows = ContentArea.RowDefinitions;

        // ── ① 先复位成"左侧竖排"形态 ──
        cols[0].Width = new GridLength(76);
        cols[2].Width = new GridLength(0);
        rows[0].Height = new GridLength(0);
        rows[2].Height = new GridLength(0);

        ToolBarStack.Orientation = Orientation.Vertical;
        ToolBarStack.Padding = new Thickness(6, 12, 6, 12);
        ToolBarStack.HorizontalAlignment = HorizontalAlignment.Stretch;

        Grid.SetRow(ToolBar, 1);
        Grid.SetColumn(ToolBar, 0);
        Grid.SetRowSpan(ToolBar, 1);
        Grid.SetColumnSpan(ToolBar, 1);

        Grid.SetRow(PreviewContainer, 1);
        Grid.SetColumn(PreviewContainer, 1);

        Grid.SetRow(RightPanel, 1);
        Grid.SetColumn(RightPanel, 3);

        // ── ② 按设置调整 ──
        switch (Vm.Settings.ToolbarPosition)
        {
            case "Right":
            {
                cols[0].Width = new GridLength(0);
                cols[2].Width = new GridLength(76);
                Grid.SetColumn(ToolBar, 2);
                break;
            }

            case "Top":
            case "Bottom":
            {
                bool top = Vm.Settings.ToolbarPosition == "Top";

                // 横条：竖列让位，改由行来承载
                cols[0].Width = new GridLength(0);
                cols[2].Width = new GridLength(0);

                if (top) rows[0].Height = GridLength.Auto;
                else rows[2].Height = GridLength.Auto;

                Grid.SetRow(ToolBar, top ? 0 : 2);
                Grid.SetColumn(ToolBar, 0);
                // 横条跨"预览区 + 工具列"，但不侵入素材栏
                Grid.SetColumnSpan(ToolBar, 2);

                // 横过来：内部改横向排列并居中
                ToolBarStack.Orientation = Orientation.Horizontal;
                ToolBarStack.Padding = new Thickness(12, 6, 12, 6);
                ToolBarStack.HorizontalAlignment = HorizontalAlignment.Center;
                ToolBarStack.VerticalAlignment = VerticalAlignment.Center;

                // ★ 滚动方向必须跟着转。
                //
                // ScrollViewer 的方向是写死在 XAML 里的（竖排时只允许上下滚），
                // 横排后若不改，按钮会在一行里向右不断溢出而【没有横向滚动条】，
                // 超出部分直接不可达 —— 等于把 1366×768 上的死锁换了个方向重演。
                // 另外居中的 HorizontalAlignment 会让内容超出后从两端被裁，
                // 所以横排时改为按需拉伸。
                ToolBarScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                ToolBarScroll.VerticalScrollMode = ScrollMode.Disabled;
                ToolBarScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                ToolBarScroll.HorizontalScrollMode = ScrollMode.Auto;
                ToolBarStack.HorizontalAlignment = HorizontalAlignment.Left;

                // 竖排时的按钮是 64×58 的大方块（竖条里正合适），
                // 横过来后必须瘦身，否则一排方块会非常突兀。
                SetToolButtonLayout(compact: true);
                break;
            }
        }

        // 竖排恢复原尺寸
        if (Vm.Settings.ToolbarPosition is "Left" or "Right")
        {
            SetToolButtonLayout(compact: false);

            // 从横排切回竖排时，滚动方向必须复位成纵向，
            // 否则滚轮/拖动会去滚一个根本不存在的横向条。
            ToolBarScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            ToolBarScroll.HorizontalScrollMode = ScrollMode.Disabled;
            ToolBarScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            ToolBarScroll.VerticalScrollMode = ScrollMode.Auto;
            ToolBarStack.HorizontalAlignment = HorizontalAlignment.Stretch;
            ToolBarStack.VerticalAlignment = VerticalAlignment.Top;
            ToolBarStack.Padding = new Thickness(6, 12, 6, 12);
        }
    }

    /// <summary>
    /// 切换工具按钮的紧凑布局。
    /// <para>
    /// compact=false：竖排用 64×58 方块，图标在上、文字在下；
    /// compact=true ：横排用自适应宽度 + 图标在左、文字在右，一眼就是一条工具栏。
    /// </para>
    /// </summary>
    private void SetToolButtonLayout(bool compact)
    {
        foreach (var child in ToolBarStack.Children)
        {
            switch (child)
            {
                // ★ 两种按钮都要处理，不能只判 Button。
            //   工具栏里混着 Button（拍照、旋转…）和 ToggleButton（镜像、冻结、
            //   黑屏、聚光）。若只匹配 Button，ToggleButton 在横排时不会瘦身，
            //   会保持 64×58 的大方块卡在一条 40px 高的横条里，直接溢出。
            //   两者共同基类是 ButtonBase，尺寸与 Padding 在那儿就能统一设。
                case Button btn:
                {
                    ApplyToolButtonSize(btn, compact);
                    break;
                }
                case ToggleButton tbtn:
                {
                    ApplyToolButtonSize(tbtn, compact);
                    break;
                }

                case Border sep:
                {
                    // 分隔条：竖排是横线（Width=40/Height=1），横排要转成竖线
                    if (compact)
                    {
                        sep.Width = 1;
                        sep.Height = 22;
                        sep.Margin = new Thickness(6, 0, 6, 0);
                    }
                    else
                    {
                        sep.Width = 40;
                        sep.Height = 1;
                        sep.Margin = new Thickness(0, 6, 0, 6);
                    }
                    break;
                }
            }
        }
    }

    /// <summary>
    /// 按排布方向设置单个工具按钮的尺寸与内容朝向。
    /// <para>
    /// compact=false：竖排，64×58 方块，图标在上、文字在下；
    /// compact=true ：横排，自适应宽 × 40 高，图标在左、文字在右。
    /// 40 高不是随手取的：微软触摸目标下限是 40×40。
    /// </para>
    /// </summary>
    private static void ApplyToolButtonSize(ButtonBase btn, bool compact)
    {
        if (compact)
        {
            btn.Width = double.NaN;      // 自适应
            btn.Height = 40;
            btn.MinWidth = 0;
            btn.Padding = new Thickness(10, 0, 10, 0);
        }
        else
        {
            btn.Width = 64;
            btn.Height = 58;
            btn.Padding = new Thickness(0);
        }

        // 按钮内容是一个 StackPanel（图标 + 文字）：横排时改成水平
        if (btn.Content is StackPanel sp)
        {
            sp.Orientation = compact ? Orientation.Horizontal : Orientation.Vertical;
            sp.Spacing = compact ? 8 : 4;
            sp.HorizontalAlignment = HorizontalAlignment.Center;
        }
    }

    /// <summary>工具栏位置下拉。</summary>
    private void ToolbarPos_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ToolbarPosBox is null) return;

        Vm.Settings.ToolbarPosition = ToolbarPosBox.SelectedIndex switch
        {
            1 => "Right",
            2 => "Top",
            3 => "Bottom",
            _ => "Left",
        };

        ApplyToolbarPosition();
    }

    /// <summary>默认设备下拉：记住用户指定的设备。</summary>
    private void DefaultDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DefaultDeviceBox?.SelectedItem is CameraDevice dev)
        {
            Vm.Settings.LastDeviceName = dev.Name;
            Vm.Settings.LastDeviceSymbolicLink = dev.SymbolicLink;
        }
    }

    /// <summary>
    /// 关闭系统标题栏（同时去掉右上角的「最小化 / 最大化 / 关闭」）。
    ///
    /// <para><b>⚠ 调用时机至关重要</b></para>
    /// <para>
    /// 这个设置必须在窗口【显示之前】生效，否则 Windows 已经把标题栏画出来了，
    /// 再调用就看不到任何变化 —— 之前放在 OnRootLoaded 里正是这个毛病。
    /// 现在改为构造函数中（InitializeComponent 之后）立即执行，
    /// 并在首帧后再补一次（某些系统上需要在 AppWindow 就绪后才起作用）。
    /// </para>
    /// </summary>
    private void ApplyWindowChrome()
    {
        try
        {
            if (AppWindow.Presenter is not OverlappedPresenter p) return;

            p.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
            AppLog.Write("[VP] 已关闭系统标题栏");
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 设置窗口外观失败：{ex}");
        }
    }

    /// <summary>
    /// 按住命令栏空白处拖动窗口。
    ///
    /// <para>
    /// 系统标题栏关掉后就没有可拖动区域了，这里用 Win32 的经典做法补回来：
    /// 释放捕获 + 向窗口发送"非客户区左键按下"，交给系统自己拖。
    /// </para>
    /// </summary>
    private void TitleBarArea_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        try
        {
            if (_hwnd == IntPtr.Zero || e.OriginalSource != sender) return;
            if (!e.GetCurrentPoint(RootGrid).Properties.IsLeftButtonPressed) return;
            Win32.ReleaseCapture();
            Win32.SendMessageW(_hwnd, Win32.WM_NCLBUTTONDOWN, (IntPtr)Win32.HTCAPTION, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 拖动窗口失败：{ex}");
        }
    }

// ══════════════════════ 画面缩放 / 平移 ══════════════════════
    //
    // 对标希沃的"画面缩放、移动"：老师看试卷细节、比对笔迹时要用。
    // 变换加在整个预览容器上（画面 + 批注一起走），保证批注不错位。
    //
    // 三种输入统一走 ApplyZoom(centerX, centerY, factor)：
    //   ① 触摸双指捏合（ManipulationDelta.Scale）—— 一体机触屏的主要用法
    //   ② 鼠标滚轮 —— 桌面有鼠标时用
    //   ③ 双击复位
    // 缩放锚点取"捏合中心 / 指针位置"，不是容器中心 —— 否则放大时画面会
    // 从手指下面跑掉，用户感觉"拉大没用"。
    private double _zoom = 1.0;
    private bool _panning;
    private Windows.Foundation.Point _panStart;
    private double _panOriginX, _panOriginY;
    private bool _manipulating;
    private double _manipAccumScale = 1.0;
    private const double MinZoom = 0.5;
    private const double MaxZoom = 12.0;

    /// <summary>
    /// 以容器内坐标 (centerX, centerY) 为锚点缩放 factor 倍。
    /// 锚点在缩放前后保持不动（手指按住的点不跑）。
    /// </summary>
    private void ApplyZoom(double centerX, double centerY, double factor)
    {
        if (PreviewContainer.ActualWidth <= 0 || PreviewContainer.ActualHeight <= 0) return;

        double next = Math.Clamp(_zoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(next - _zoom) < 0.0005) return;

        // 锚点相对原点（渲染原点在容器中心）的偏移
        double ox = centerX - PreviewContainer.ActualWidth / 2;
        double oy = centerY - PreviewContainer.ActualHeight / 2;

        // 保持锚点不动：translate' = center - (center - translate) * (next/zoom)
        double ratio = next / _zoom;
        PreviewTranslate.X = ox - (ox - PreviewTranslate.X) * ratio;
        PreviewTranslate.Y = oy - (oy - PreviewTranslate.Y) * ratio;

        _zoom = next;
        PreviewScale.ScaleX = _zoom;
        PreviewScale.ScaleY = _zoom;
        ClampTranslation();
    }

    /// <summary>
    /// 平移边界：不让画面被拖出可视区（留 20% 余量）。
    /// 没有这个，用户能把画面拖到完全看不见，以为程序坏了。
    /// </summary>
    private void ClampTranslation()
    {
        double w = PreviewContainer.ActualWidth, h = PreviewContainer.ActualHeight;
        if (w <= 0 || h <= 0) return;

        // 放大后的内容半宽；_zoom<=1 时内容不超出容器，平移应被限制在 0
        double halfW = Math.Max(0, (w * _zoom - w) / 2);
        double halfH = Math.Max(0, (h * _zoom - h) / 2);

        double limitX = halfW + w * 0.2;
        double limitY = halfH + h * 0.2;

        PreviewTranslate.X = Math.Clamp(PreviewTranslate.X, -limitX, limitX);
        PreviewTranslate.Y = Math.Clamp(PreviewTranslate.Y, -limitY, limitY);
    }

    /// <summary>触摸双指捏合开始：记下当前累计缩放。</summary>
    private void Preview_ManipulationStarted(object sender, ManipulationStartedRoutedEventArgs e)
    {
        _manipulating = true;
        _manipAccumScale = 1.0;
        // 注：这里【不】动批注模式。批注开启时 ManipulationMode 已被
        // SetAnnotationMode 设成 None，手势根本不会进来；反过来在手势里
        // 关批注，会让老师一捏就丢掉画笔状态，反而是 bug。
    }

    /// <summary>
    /// 触摸捏合 / 拖动。
    ///
    /// ManipulationDelta 的 Scale 是【相对上一次】的增量，所以要逐次累乘，
    /// 而不是拿它当绝对倍数 —— 这是 WinUI 手势的常见坑。
    /// </summary>
    private void Preview_ManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e)
    {
        // 事件顺序异常时（例如手势被系统取消后仍收到 Delta）直接忽略，
        // 避免把残留增量叠加到已经复位过的变换上。
        if (!_manipulating) return;

        var d = e.Delta;

        if (Math.Abs(d.Scale - 1.0) > 0.0001)
        {
            var p = e.Position;
            ApplyZoom(p.X, p.Y, d.Scale);
            _manipAccumScale *= d.Scale;
        }

        if (Math.Abs(d.Translation.X) > 0.01 || Math.Abs(d.Translation.Y) > 0.01)
        {
            PreviewTranslate.X += d.Translation.X;
            PreviewTranslate.Y += d.Translation.Y;
            ClampTranslation();
        }

        e.Handled = true;
    }

    /// <summary>捏合结束：刷新状态栏提示。</summary>
    private void Preview_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        _manipulating = false;
        if (Math.Abs(_manipAccumScale - 1.0) > 0.02)
        {
            Vm.SetStatus($"画面缩放 {_zoom * 100:F0}%（双击复位）");
        }
        _manipAccumScale = 1.0;
    }

    /// <summary>滚轮缩放（以指针位置为锚点）。聚光灯开着时滚轮改为调圆的大小。</summary>
    private void Preview_WheelChanged(object sender, PointerRoutedEventArgs e)
    {
        // 聚光灯模式下，滚轮是"调光圈"，不是"缩放画面"。
        // 两套语义共用一个滚轮时，必须按当前模式分流，否则老师在调光圈时
        // 画面整个跟着放大，会彻底蒙掉。
        if (HandleSpotlightWheel(e)) { e.Handled = true; return; }

        var pt = e.GetCurrentPoint(PreviewContainer);
        int delta = pt.Properties.MouseWheelDelta;
        double factor = delta > 0 ? 1.15 : 1 / 1.15;
        ApplyZoom(pt.Position.X, pt.Position.Y, factor);
        Vm.SetStatus($"画面缩放 {_zoom * 100:F0}%（双击复位）");
        e.Handled = true;
    }

    /// <summary>中键 / 右键拖动平移。</summary>
    private void Preview_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(PreviewContainer);
        bool middle = pt.Properties.IsMiddleButtonPressed;
        bool right = pt.Properties.IsRightButtonPressed;
        // 左键留给批注，这里只响应中键 / 右键
        if (!middle && !right) return;
        _panning = true;
        _panStart = pt.Position;
        _panOriginX = PreviewTranslate.X;
        _panOriginY = PreviewTranslate.Y;

        try { PreviewContainer.CapturePointer(e.Pointer); } catch { /* 忽略 */ }
        e.Handled = true;
    }
    private void Preview_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning) return;
        var pt = e.GetCurrentPoint(PreviewContainer);
        PreviewTranslate.X = _panOriginX + (pt.Position.X - _panStart.X);
        PreviewTranslate.Y = _panOriginY + (pt.Position.Y - _panStart.Y);
        ClampTranslation();
        e.Handled = true;
    }
    private void Preview_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning) return;
        _panning = false;
        try { PreviewContainer.ReleasePointerCapture(e.Pointer); } catch { /* 忽略 */ }
        e.Handled = true;
    }
    /// <summary>双击复位缩放与平移。</summary>
    private void Preview_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        ResetPreviewTransform();
        Vm.SetStatus("画面已复位");
        e.Handled = true;
    }

    /// <summary>
    /// 复位画面变换（缩放 100%、平移归零）。
    /// 双击预览区、按 Esc 都走这里 —— 老师放大看完某一段后，
    /// 需要一个"立刻回到原状"的动作，两个入口都留给它。
    /// </summary>
    private void ResetPreviewTransform()
    {
        _zoom = 1.0;
        PreviewScale.ScaleX = 1;
        PreviewScale.ScaleY = 1;
        PreviewTranslate.X = 0;
        PreviewTranslate.Y = 0;
        _manipAccumScale = 1.0;
    }
    /// <summary>
    /// 退出程序（带二次确认）。
    ///
    /// <para>
    /// 界面上已不再绘制关闭按钮（用户明确要求），
    /// 但保留这个方法：Alt+F4 会走窗口关闭流程，未来若要加菜单项也用它。
    /// </para>
    /// </summary>
    private async void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = "退出视频展台",
                Content = "确定要退出吗？",
                PrimaryButtonText = "退出",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Close,
            };

            if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        }
        catch (Exception ex)
        {
            // 确认框本身出错也不能卡住用户，直接退
            AppLog.Write($"[VP] 退出确认框失败：{ex}");
        }

        Close();
    }

    /// <summary>恢复默认设置（只重置"可调项"，不动上次设备等记忆值）。</summary>
    private async void ResetAllSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var confirm = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = "恢复默认设置",
                Content = "所有可调设置项将回到出厂默认值，此操作不可撤销。",
                PrimaryButtonText = "恢复",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Close,
            };

            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

            var s = Vm.Settings;

            s.StartFullScreen = true;
            s.AutoConnectSingleDevice = true;
            s.AutoDetectDevices = true;
            s.ShowBootTime = true;

            s.PhotoFormat = "PNG";
            s.JpegQuality = 92;
            s.CopyPhotoToClipboard = false;
            s.PhotoFolder = string.Empty;
            s.FileNamePrefix = "展台";
            s.BurstCount = 3;
            s.CaptureSound = false;
            s.OpenFolderAfterCapture = false;

            s.RecordFps = 30;
            s.RecordBitrateMbps = 8;
            s.RecordMaxMinutes = 0;

            s.InkColor = "#FFE53935";
            s.InkThickness = 4;
            s.EraserThickness = 20;
            s.BurnAnnotationsIntoPhoto = true;

            s.HotkeyCaptureEnabled = true;
            s.HotkeyFullScreenEnabled = true;

            s.RightPanelOpenByDefault = true;
            s.ShowGuides = false;
            s.RememberLastDevice = true;

            s.AutoStartWithWindows = false;

            // 立即把副作用同步出去（这些不是绑定能覆盖的）
            ApplyAutoStart(false);
            ApplyInkSettings();
            ApplyGuides();
            SyncSettingsControls();

            Vm.SetStatus("设置已恢复为默认值");
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 恢复默认设置失败：{ex}");
        }
    }

    /// <summary>「随 Windows 启动」开关：写 / 删 HKCU 下的 Run 项。</summary>
    private void AutoStart_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch sw) ApplyAutoStart(sw.IsOn);
    }

    private void ApplyAutoStart(bool enable)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);

            if (key is null) return;

            const string valueName = "VideoPresenter";

            if (enable)
            {
                // 自启动直接拉起主程序本体，跳过启动器（开机时不需要看那 380ms 的进度条）
                string exe = Path.Combine(AppContext.BaseDirectory, "VideoPresenter.exe");
                key.SetValue(valueName, $"\"{exe}\"");
                Vm.SetStatus("已设置随 Windows 启动");
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
                Vm.SetStatus("已取消随 Windows 启动");
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 设置开机自启失败：{ex}");
            Vm.SetStatus($"设置开机自启失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 按设置把状态栏放到 上 / 下 / 左 / 右。
    ///
    /// <para><b>为什么是"改坐标"而不是"搬 XAML"</b></para>
    /// <para>
    /// 所有元素都住在同一个 4 行 × 3 列 的网格里，换位置只需改
    /// Grid.SetRow / SetColumn 与行列尺寸。若真去重构 XAML 树，
    /// 一旦行列配错整个界面会错位 —— 而这里没有实机可测，风险太高。
    /// </para>
    ///
    /// <para><b>侧边状态栏为什么隐藏详细信息</b></para>
    /// <para>
    /// 左右两侧是窄条（限宽 180），设备名 + 分辨率 + 帧率 + 启动耗时
    /// 挤在一行里没法看。所以侧边时只保留主状态文本，并允许换行。
    /// </para>
    /// </summary>
    private void ApplyStatusBarPosition()
    {
        if (RootGrid is null || StatusBar is null || ContentArea is null) return;

        var rows = RootGrid.RowDefinitions;

        // ── ① 先还原成"底部"形态 ──
        StatusBar.Visibility = Visibility.Visible;
        StatusBar.Padding = new Thickness(16, 0, 16, 0);
        StatusBar.MinHeight = 30;
        StatusBar.MaxWidth = double.PositiveInfinity;
        StatusBar.VerticalAlignment = VerticalAlignment.Stretch;
        StatusBar.HorizontalAlignment = HorizontalAlignment.Stretch;

        StatusBarInfo.Visibility = Visibility.Visible;
        StatusBarText.TextWrapping = TextWrapping.NoWrap;

        rows[2].Height = new GridLength(1, GridUnitType.Star);
        rows[3].Height = GridLength.Auto;

        Grid.SetRow(StatusBar, 3);
        Grid.SetColumn(StatusBar, 0);
        Grid.SetColumnSpan(StatusBar, 3);

        Grid.SetRow(ContentArea, 2);
        Grid.SetColumn(ContentArea, 0);
        Grid.SetColumnSpan(ContentArea, 3);

        // ── ② 按设置调整 ──
        switch (Vm.Settings.StatusBarPosition)
        {
            case "Top":
            {
                // 状态栏占第 2 行（Auto），内容让到第 3 行
                rows[2].Height = GridLength.Auto;
                rows[3].Height = new GridLength(1, GridUnitType.Star);

                Grid.SetRow(StatusBar, 2);
                Grid.SetRow(ContentArea, 3);
                break;
            }

            case "Left":
            case "Right":
            {
                bool left = Vm.Settings.StatusBarPosition == "Left";

                // 窄竖条：只保留主状态文本
                StatusBarInfo.Visibility = Visibility.Collapsed;
                StatusBarText.TextWrapping = TextWrapping.Wrap;
                StatusBar.Padding = new Thickness(10, 12, 10, 12);
                StatusBar.MaxWidth = 190;
                StatusBar.MinHeight = 0;

                Grid.SetColumn(StatusBar, left ? 0 : 2);
                Grid.SetColumnSpan(StatusBar, 1);
                Grid.SetRow(StatusBar, 2);
                Grid.SetRowSpan(StatusBar, 1);

                Grid.SetColumn(ContentArea, 1);
                Grid.SetColumnSpan(ContentArea, 1);
                Grid.SetRow(ContentArea, 2);
                break;
            }
        }

        // 侧边 / 底部切换时，复原主体区域的行跨度
        Grid.SetRowSpan(ContentArea, 1);
    }

    /// <summary>显示 / 隐藏三分线辅助格。</summary>
    private void ApplyGuides()
    {
        if (GuidesLayer is null) return;
        GuidesLayer.Visibility = Vm.Settings.ShowGuides ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>状态栏位置下拉：写回设置并立即重排布局。</summary>
    private void StatusBarPos_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StatusBarPosBox is null) return;

        string pos = StatusBarPosBox.SelectedIndex switch
        {
            1 => "Top",
            2 => "Left",
            3 => "Right",
            _ => "Bottom",
        };

        Vm.Settings.StatusBarPosition = pos;

        // 立即生效（不等下次启动）
        ApplyStatusBarPosition();
    }

    /// <summary>把设置面板里的下拉框同步为当前设置值。</summary>
    private void SyncSettingsControls()
    {
        StatusBarPosBox.SelectedIndex = Vm.Settings.StatusBarPosition switch
        {
            "Top" => 1,
            "Left" => 2,
            "Right" => 3,
            _ => 0,
        };

        ToolbarPosBox.SelectedIndex = Vm.Settings.ToolbarPosition switch
        {
            "Right" => 1,
            "Top" => 2,
            "Bottom" => 3,
            _ => 0,
        };

        // 默认设备下拉：把当前记住的设备选中
        var match = Vm.Devices.FirstOrDefault(d => d.SymbolicLink == Vm.Settings.LastDeviceSymbolicLink)
            ?? (string.IsNullOrEmpty(Vm.Settings.LastDeviceSymbolicLink) && Vm.Devices.Count(d => d.Name == Vm.Settings.LastDeviceName) == 1
                ? Vm.Devices.First(d => d.Name == Vm.Settings.LastDeviceName) : null);
        if (match is not null) DefaultDeviceBox.SelectedItem = match;

        RecordFpsBox.SelectedIndex = Vm.Settings.RecordFps switch
        {
            15 => 0,
            60 => 2,
            _ => 1,
        };

        RecordBitrateBox.SelectedIndex = Vm.Settings.RecordBitrateMbps switch
        {
            4 => 0,
            16 => 2,
            24 => 3,
            _ => 1,
        };
    }

    // ───────────────────────── 设置面板事件 ─────────────────────────

    private async void PickPhotoFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            picker.FileTypeFilter.Add("*");

            // unpackaged 应用必须先把选择器关联到窗口句柄
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(this));

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                if (!AppPaths.IsInsideUsers(folder.Path))
                {
                    Vm.SetStatus("请选择应用目录 Users 内的文件夹；不会转存到 C 盘用户目录。");
                    return;
                }
                Vm.Settings.PhotoFolder = folder.Path;
                Vm.SetStatus($"素材目录已改为：{folder.Path}");
            }
        }
        catch (Exception ex)
        {
            Vm.SetStatus($"选择文件夹失败：{ex.Message}");
            AppLog.Write($"[VP] 选择文件夹失败：{ex}");
        }
    }

    private void ResetPhotoFolder_Click(object sender, RoutedEventArgs e)
    {
        Vm.Settings.PhotoFolder = string.Empty;
        Vm.SetStatus(@"素材目录已恢复为应用目录下的 Users/Media/Photos");
    }

    private void RecordFps_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RecordFpsBox is null) return;

        Vm.Settings.RecordFps = RecordFpsBox.SelectedIndex switch
        {
            0 => 15,
            2 => 60,
            _ => 30,
        };
    }

    private void RecordBitrate_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RecordBitrateBox is null) return;

        Vm.Settings.RecordBitrateMbps = RecordBitrateBox.SelectedIndex switch
        {
            0 => 4,
            2 => 16,
            3 => 24,
            _ => 8,
        };
    }

    private void SettingsInkColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;
        Vm.Settings.InkColor = hex.ToUpperInvariant();
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = Path.GetDirectoryName(WinRtCameraService.LogFilePath)!;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 打开日志目录失败：{ex}");
        }
    }

    private void OpenLicense_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/UNSA-studio/VideoDocumentCamera/blob/main/LICENSE",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 打开许可页失败：{ex}");
        }
    }

    /// <summary>
    /// 全屏：本应用<b>始终</b>以 AppWindow 原生 FullScreen 呈现器运行。
    ///
    /// <para>
    /// 2026-11-13 按用户要求改：去掉“小窗口 ↔ 全屏”的切换，展台就是一块
    /// 黑板/展台屏，不该出现可拖拽的标题栏窗口形态。工具栏原来的「全屏」
    /// 按钮已替换为「退出」。
    /// </para>
    /// <para>
    /// 保留参数是为了兼容旧调用点：传 false 一律忽略（不再退回 Default 呈现器）。
    /// 退出程序走 ExitApp_Click / Alt+F4。
    /// </para>
    /// </summary>
    private void SetFullScreen(bool fullScreen)
    {
        // 任何“退出全屏”的请求都不执行 —— 本应用没有非全屏形态
        if (!fullScreen) return;
        if (_isFullScreen) return;

        try
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 进入全屏失败：{ex}");
            return;
        }
        _isFullScreen = true;
        Vm.IsFullScreen = true;
        // 不自动置顶：全屏 + 置顶会让用户无法切到其他窗口（备课反而碍事）。
        // 需要钉在最上层时点工具栏「置顶」。
    }

    /// <summary>Esc / F11 —— 切换全屏。</summary>
    private void CenterOnScreen()
    {
        try
        {
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            var size = AppWindow.Size;
            var x = area.WorkArea.X + (area.WorkArea.Width - size.Width) / 2;
            var y = area.WorkArea.Y + (area.WorkArea.Height - size.Height) / 2;
            AppWindow.Move(new PointInt32(x, y));
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 窗口居中失败：{ex}");
        }
    }

    private async void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAllowed) return;
        args.Cancel = true;
        if (_closing) return;
        _closing = true;
        _watchdog?.Dispose();
        _deviceTimer?.Stop();
        _recordTimer?.Stop();
        _camera.FrameAvailable -= OnFrameAvailable;
        Vm.SetStatus("正在停止设备并保存设置…");
        try
        {
            await Vm.ShutdownAsync();
            await StopRecordingAsync();
            _recorder?.Dispose();
            if (_hwnd != IntPtr.Zero)
            {
                WindowApiService.UnregisterHotKey(_hwnd, WindowApiService.HotKeyCapture);
                WindowApiService.UnregisterHotKey(_hwnd, WindowApiService.HotKeyFullScreen);
                if (_subclassProc is not null) Win32.RemoveWindowSubclass(_hwnd, _subclassProc, 1);
            }
            Vm.Dispose();
        }
        catch (Exception ex) { AppLog.Error("Window shutdown cleanup", ex); }
        finally { _closeAllowed = true; Close(); }
    }

}
