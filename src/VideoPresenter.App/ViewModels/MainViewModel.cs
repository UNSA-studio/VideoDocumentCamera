// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
//
// 本文件属于视频展台（VideoPresenter）。分发时请随文件一并提供许可条款：
// https://polyformproject.org/licenses/noncommercial/1.0.0
//
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using VideoPresenter.App.Boot;
using VideoPresenter.App.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace VideoPresenter.App.ViewModels;

/// <summary>一条拍摄记录。</summary>
public sealed class SnapshotItem : ObservableObject
{
    public required BitmapImage Thumbnail { get; init; }
    public required string FilePath { get; init; }
    public required DateTime Timestamp { get; init; }
    public required int PixelWidth { get; init; }
    public required int PixelHeight { get; init; }
    public required long FileSize { get; init; }

    public string FileName => Path.GetFileName(FilePath);
    public string TimeText => Timestamp.ToString("HH:mm:ss");

    public string SizeText => FileSize < 1024 * 1024
        ? $"{FileSize / 1024.0:F0} KB"
        : $"{FileSize / 1024.0 / 1024.0:F1} MB";

    public string DimensionText => $"{PixelWidth}×{PixelHeight}";
}

/// <summary>
/// 一条功能状态（用于"设置"面板里集中展示）。
/// <para>
/// 存在的意义：界面上有些按钮是占位（尚未实现），有些是可用。
/// 用户应该有一个地方能【一眼看清哪些能用、哪些还没做】，
/// 而不是靠一个个去点、去猜。
/// </para>
/// </summary>
public sealed class FeatureStatus
{
    public required string Icon { get; init; }     // ✅ 可用 / 🚧 未实现
    public required string Name { get; init; }
    public required string Detail { get; init; }
}

/// <summary>
/// 主界面视图模型（WinUI 3）。
///
/// <para>
/// <b>配色策略</b>：本类不持有任何颜色，也不提供"切换主题"开关。
/// 全部颜色由 XAML 的 <c>ThemeResource</c> 引用系统主题资源，
/// WinUI 运行时负责跟随系统深浅色与系统强调色自动刷新。
/// 这里只维护一个状态栏文本，告知用户"配色正在跟随系统"。
/// </para>
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ICameraService _camera;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher;

    private CameraDevice? _selectedDevice;
    private bool _isPreviewing;
    private bool _isRefreshing;
    private bool _isCapturing;
    private bool _shuttingDown;
    private TaskCompletionSource<bool>? _captureCompletion;
    public Func<Task>? BeforeCameraChangeAsync { get; set; }
    private CancellationTokenSource? _switchCts;
    private bool _isRightPanelOpen = false;
    private bool _isComparing;
    private bool _isAnnotating;
    private bool _isTopmost;
    private bool _isFullScreen;
    private string _statusText = "就绪";
    private string _deviceText = "未连接设备";
    private string _fpsText = "—";
    private string _resolutionText = "—";
    private string _themeModeText = "跟随系统";
    private SnapshotItem? _selectedSnapshot;

    /// <summary>应用设置（JSON 持久化，改动立即生效）。</summary>
    public AppSettings Settings { get; }

    public MainViewModel(ICameraService camera)
    {
        _camera = camera;
        _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

        Settings = AppSettings.Load();
        Settings.PropertyChanged += OnSettingPropertyChanged;

        // 素材栏的初始展开状态由设置决定
        IsRightPanelOpen = Settings.RightPanelOpenByDefault;

        _camera.StatusChanged += OnCameraStatus;

        RefreshDevicesCommand = new RelayCommand(() => _ = ObserveAsync(RefreshDevicesAsync, "刷新设备"), () => !_isRefreshing && !_shuttingDown);
        TogglePreviewCommand = new RelayCommand(() => _ = ObserveAsync(TogglePreviewAsync, "暂停/继续"), () => SelectedDevice is not null && !_shuttingDown);
        CaptureCommand = new RelayCommand(() => _ = CaptureOperationAsync(CaptureAsync), () => _isPreviewing && !_isCapturing && !_shuttingDown);
        BurstCaptureCommand = new RelayCommand(() => _ = CaptureOperationAsync(BurstCaptureAsync), () => _isPreviewing && !_isCapturing && !_shuttingDown);
        ScanCommand = new RelayCommand(() => _ = CaptureOperationAsync(ScanAsync), () => _isPreviewing && !_isCapturing && !_shuttingDown);
        DeleteSnapshotCommand = new RelayCommand(DeleteSnapshot, () => _selectedSnapshot is not null);
        ClearSnapshotsCommand = new RelayCommand(ClearSnapshots, () => Snapshots.Count > 0);
        OpenFolderCommand = new RelayCommand(OpenSnapshotFolder);
        ToggleRightPanelCommand = new RelayCommand(() => IsRightPanelOpen = !IsRightPanelOpen);
        ToggleTopmostCommand = new RelayCommand(() => IsTopmost = !IsTopmost);
    }

    /// <summary>窗口级动作由 View 负责（本类不再承载全屏请求）。</summary>
    // 全屏事件已移除：程序恒定全屏，窗口模态由 MainWindow 在首帧后自行确定。

    // ───────────────────────── 集合与状态 ─────────────────────────

    public ObservableCollection<CameraDevice> Devices { get; } = new();
    public ObservableCollection<SnapshotItem> Snapshots { get; } = new();

    public CameraDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (!SetProperty(ref _selectedDevice, value)) return;
            (TogglePreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
            AppLog.Write("Device selection: " + (value?.Name ?? "none"), category: "UI");
            if (value is not null && !_shuttingDown) _ = ObserveAsync(() => StartPreviewAsync(value), "切换设备");
        }
    }

    public SnapshotItem? SelectedSnapshot
    {
        get => _selectedSnapshot;
        set
        {
            if (SetProperty(ref _selectedSnapshot, value))
                (DeleteSnapshotCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool IsPreviewing
    {
        get => _isPreviewing;
        private set
        {
            if (!SetProperty(ref _isPreviewing, value)) return;

            OnPropertyChanged(nameof(PreviewHintVisibility));
            OnPropertyChanged(nameof(PreviewVisibility));
            (CaptureCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (BurstCaptureCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (ScanCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private bool _isSwitching;
    /// <summary>
    /// 是否处于"切换设备"过渡期。
    /// 切换时中间必然有一小段既没旧画面也没新画面的空档，
    /// 若不区分这一段，就会先闪一下"未连接视频展台"再跳回新画面。
    /// </summary>
    public bool IsSwitching
    {
        get => _isSwitching;
        private set
        {
            if (!SetProperty(ref _isSwitching, value)) return;
            OnPropertyChanged(nameof(PreviewHintVisibility));
        }
    }

    /// <summary>"未连接"引导层可见性（切换过渡期保持隐藏）。</summary>
    public Visibility PreviewHintVisibility => (_isPreviewing || _isSwitching) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>实时画面层可见性。</summary>
    public Visibility PreviewVisibility => _isPreviewing ? Visibility.Visible : Visibility.Collapsed;

    public bool IsRightPanelOpen
    {
        get => _isRightPanelOpen;
        set
        {
            if (SetProperty(ref _isRightPanelOpen, value))
                OnPropertyChanged(nameof(RightPanelWidth));
        }
    }

    /// <summary>素材栏宽度（折叠时为 0）。</summary>
    public GridLength RightPanelWidth => _isRightPanelOpen ? new GridLength(252) : new GridLength(0);

    public bool IsComparing
    {
        get => _isComparing;
        set => SetProperty(ref _isComparing, value);
    }

    public bool IsAnnotating
    {
        get => _isAnnotating;
        set => SetProperty(ref _isAnnotating, value);
    }

    public bool IsTopmost
    {
        get => _isTopmost;
        set => SetProperty(ref _isTopmost, value);
    }

    public bool IsFullScreen
    {
        get => _isFullScreen;
        internal set => SetProperty(ref _isFullScreen, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>供 View（如旋转、批注等纯 UI 操作）回写状态栏文本。</summary>
    public void SetStatus(string text) => StatusText = text;

    public string DeviceText
    {
        get => _deviceText;
        private set => SetProperty(ref _deviceText, value);
    }

    public string FpsText
    {
        get => _fpsText;
        private set => SetProperty(ref _fpsText, value);
    }

    public string ResolutionText
    {
        get => _resolutionText;
        private set => SetProperty(ref _resolutionText, value);
    }

    /// <summary>状态栏中的"跟随系统"指示（浅色 / 深色）。</summary>
    public string ThemeModeText
    {
        get => _themeModeText;
        set => SetProperty(ref _themeModeText, value);
    }

    public int SnapshotCount => Snapshots.Count;

    /// <summary>
    /// 数量的字符串形式。
    /// <para>
    /// 存在的理由：x:Bind 是<b>编译期强类型</b>绑定，不会像传统 Binding 那样自动
    /// 调用 ToString()。把 int 直接绑到 TextBlock.Text 会编译失败，
    /// 因此这里显式提供 string。
    /// </para>
    /// </summary>
    public string SnapshotCountText => Snapshots.Count.ToString();

    /// <summary>设备枚举的诊断信息（显示在"未连接"引导层里，便于用户直接反馈）。</summary>
    public string DeviceDiagnosticsText => _camera.DiagnosticsText;

    /// <summary>设置面板里那行"上次设备"说明文字。</summary>
    public string LastDeviceText
    {
        get
        {
            string name = Settings.LastDeviceName;
            return string.IsNullOrWhiteSpace(name)
                ? "尚未记录（成功连接一次设备后会自动记住）"
                : $"上次设备：{name}";
        }
    }

    /// <summary>启动耗时（体现"启动器 1 秒内出界面"；可在设置里关闭显示）。</summary>
    public string BootInfoText
    {
        get
        {
            if (!Settings.ShowBootTime) return string.Empty;

            return BootSignal.Instance.HasSession
                ? $"启动耗时 {BootSignal.Instance.ElapsedMs} ms"
                : "开发模式";
        }
    }

    /// <summary>
    /// 诊断日志的完整路径（显示在"未连接设备"的引导层里）。
    /// <para>
    /// 相机枚举失败的原因（系统缺 Media Foundation、设备被占用、驱动异常）
    /// 只靠界面没法判断，日志文件才是排查依据。
    /// </para>
    /// </summary>
    public string LogFilePathText => "诊断日志目录：" + AppPaths.Logs;

    /// <summary>版本信息（设置面板里展示）。</summary>
    public string VersionText => "视频展台 v1.0.0  ·  UNSA Studio";

    /// <summary>
    /// 拍照帧的合成钩子。
    /// <para>
    /// 当画面上有批注时，View 在这里把「实时画面 + 批注」渲染成一张图，
    /// 交给 ViewModel 保存 —— 这样批注才会被烧录进截图。
    /// 返回 null 表示没有批注（那就用原始帧，保持全分辨率）。
    /// </para>
    /// </summary>
    public Func<Task<SoftwareBitmap?>>? CaptureComposer { get; set; }

    /// <summary>
    /// 功能状态清单（设置面板里展示）。
    /// <para>
    /// 诚实列出"已实现 / 尚未实现"，避免用户对着占位按钮反复尝试。
    /// 每完成一项，把它从 🚧 改成 ✅ 即可。
    /// </para>
    /// </summary>
    public ObservableCollection<FeatureStatus> Features { get; } = new()
    {
        new() { Icon = "✅", Name = "拍照",       Detail = "全局快捷键 Ctrl+Alt+P，PNG 无损保存到「图片\\视频展台」" },
        new() { Icon = "✅", Name = "连拍",       Detail = "按配置连拍" },
        new() { Icon = "✅", Name = "素材管理",   Detail = "右侧栏：缩略图、删除、清空、打开文件夹" },
        new() { Icon = "✅", Name = "全屏",       Detail = "Esc / F11 切换；全局快捷键 Ctrl+Alt+F" },
        new() { Icon = "✅", Name = "窗口置顶",   Detail = "命令栏「置顶」按钮" },
        new() { Icon = "✅", Name = "跟随系统配色", Detail = "深浅色与系统强调色自动同步" },
        new() { Icon = "✅", Name = "设备热插拔", Detail = "命令栏「刷新」按钮重新扫描设备" },

        new() { Icon = "✅", Name = "批注",       Detail = "鼠标 / 触摸 / 手写笔；5 色 + 粗细可调；撤销 / 清空" },
        new() { Icon = "✅", Name = "旋转",       Detail = "选择左转或右转，每次 90°" },
        new() { Icon = "✅", Name = "对比",       Detail = "左侧为选中素材、右侧为实时画面，并排查看" },
        new() { Icon = "✅", Name = "OCR",        Detail = "识别画面文字，结果可复制" },
        new() { Icon = "✅", Name = "录像",       Detail = "录制为 MP4（H.264，系统自带编码器），保存到「图片\\视频展台\\录像」" },
    };

    // ───────────────────────── 命令 ─────────────────────────

    public ICommand RefreshDevicesCommand { get; }
    public ICommand TogglePreviewCommand { get; }
    public ICommand CaptureCommand { get; }
    public ICommand BurstCaptureCommand { get; }

    /// <summary>
    /// 扫描：自动裁边 + 透视矫正（对标希沃的一键扫描）。
    /// </summary>
    public ICommand ScanCommand { get; }

    /// <summary>
    /// 扫描实现：取当前帧 → 找纸张四边 → 拉正 → 作为新素材保存。
    /// </summary>
    private async Task ScanAsync()
    {
        using var still = await AcquireFrameAsync();
        if (still is null)
        {
            Services.WinRtCameraService.Log("[VP] 扫描失败：拿不到当前帧");
            StatusText = "无可用画面";
            return;
        }

        StatusText = "正在扫描…";

        // 扫描算法需要 BGRA8 像素
        using var bgra = Windows.Graphics.Imaging.SoftwareBitmap.Convert(
            still,
            Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);

        var result = await Task.Run(() => Services.DocumentScanner.Scan(bgra));

        Services.WinRtCameraService.Log($"[VP] 扫描：{result.Message}");

        if (!result.Found || result.Rectified is null)
        {
            StatusText = $"扫描：{result.Message}";
            return;
        }

        using var rectified = result.Rectified;

        // 与普通拍照走同一条保存路径（格式 / 目录 / 命名都由设置决定）
        string path = await SaveBitmapAsync(rectified, "扫描");

        if (!string.IsNullOrEmpty(path)) StatusText = $"扫描完成：{System.IO.Path.GetFileName(path)}";
    }
    public ICommand DeleteSnapshotCommand { get; }
    public ICommand ClearSnapshotsCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ToggleRightPanelCommand { get; }
    public ICommand ToggleTopmostCommand { get; }

    // ───────────────────────── 设备与预览 ─────────────────────────

    /// <summary>
    /// 首帧渲染完成后再执行的重活：枚举设备、自动连接。
    /// 让"能看见界面"与"能看见画面"解耦 —— 启动器能更早收到 AppReady 并自杀。
    /// </summary>
    public void Initialize()
    {
        _ = ObserveAsync(RefreshDevicesAsync, "启动扫描设备");
        OnPropertyChanged(nameof(BootInfoText));
    }

    /// <summary>
    /// 启动扫描：把设备枚举从"首帧之前"挪到"首帧之后的低优先级任务"。
    ///
    /// <para>
    /// 与 <see cref="Initialize"/> 的区别是它先让出一次 UI 回合再开始枚举，
    /// 保证窗口先真正刷新出来。调用方用 <c>_ = Vm.BeginStartupScanAsync()</c>
    /// 即可，不 await —— 启动路径不该等它。
    /// </para>
    /// </summary>
    public async Task BeginStartupScanAsync()
    {
        // 让出一帧，保证 Splash 已经消失、界面已经画出来
        await Task.Yield();

        OnPropertyChanged(nameof(BootInfoText));
        await ObserveAsync(RefreshDevicesAsync, "启动扫描设备");
    }

    /// <summary>由 View 在每帧到达时调用（已在 UI 线程）。</summary>
    public void UpdateFrameInfo(int width, int height)
    {
        ResolutionText = $"{width}×{height}";

        // 显示两个帧率：
        //   前一个 = 采集帧率（设备实际给帧速度，反映设备能力）
        //   后一个 = 显示帧率（渲染上屏速度，远程桌面下会明显偏低）
        // 两者差距大 → 瓶颈在界面/网络，而不是设备。
        if (_camera.Fps <= 0)
        {
            FpsText = "—";
        }
        else if (_camera is Services.WinRtCameraService winrt)
        {
            FpsText = $"采集 {_camera.Fps:F0} / 提交 {winrt.DisplayFps:F0} fps";
        }
        else
        {
            FpsText = $"{_camera.Fps:F0} fps";
        }
    }

    private async Task ObserveAsync(Func<Task> action, string operation)
    {
        try { await action(); }
        catch (OperationCanceledException) { AppLog.Write(operation + " cancelled", category: "UI"); }
        catch (Exception ex) { AppLog.Error(operation, ex); StatusText = operation + "失败：" + ex.Message; }
    }

    private async Task CaptureOperationAsync(Func<Task> action)
    {
        if (_isCapturing || _shuttingDown || !_camera.IsRunning) return;
        _isCapturing = true;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _captureCompletion = completion;
        foreach (var command in new[] { CaptureCommand, BurstCaptureCommand, ScanCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
        try { await ObserveAsync(action, "拍照/扫描"); }
        finally
        {
            _isCapturing = false;
            foreach (var command in new[] { CaptureCommand, BurstCaptureCommand, ScanCommand })
                (command as RelayCommand)?.RaiseCanExecuteChanged();
            completion.TrySetResult(true);
        }
    }

    private async Task RefreshDevicesAsync()
    {
        if (_isRefreshing || _shuttingDown) return;
        _isRefreshing = true;
        (RefreshDevicesCommand as RelayCommand)?.RaiseCanExecuteChanged();
        try
        {
            await _camera.RefreshDevicesAsync();
            if (_shuttingDown) return;
            Devices.Clear();
            foreach (var device in _camera.Devices) Devices.Add(device);
            StatusText = _camera.DiagnosticsText;
            if (SelectedDevice is null)
            {
                var remembered = Settings.RememberLastDevice
                    ? Devices.FirstOrDefault(d => d.SymbolicLink == Settings.LastDeviceSymbolicLink)
                      ?? (string.IsNullOrEmpty(Settings.LastDeviceSymbolicLink) && Devices.Count(d => d.Name == Settings.LastDeviceName) == 1
                          ? Devices.First(d => d.Name == Settings.LastDeviceName) : null) : null;
                if (remembered is not null) SelectedDevice = remembered;
                else if (Settings.AutoConnectSingleDevice && Devices.Count == 1) SelectedDevice = Devices[0];
            }
        }
        finally
        {
            _isRefreshing = false;
            (RefreshDevicesCommand as RelayCommand)?.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(DeviceDiagnosticsText));
        }
    }

    private async Task StartPreviewAsync(CameraDevice device)
    {
        _switchCts?.Cancel();
        var cancellation = new CancellationTokenSource();
        _switchCts = cancellation;
        IsSwitching = true;   // 过渡期：抑制"未连接"引导层
        IsPreviewing = false;
        StatusText = "正在连接：" + device.Name;
        try
        {
            if (BeforeCameraChangeAsync is not null) await BeforeCameraChangeAsync();
            cancellation.Token.ThrowIfCancellationRequested();
            bool started = await _camera.StartAsync(device, cancellation.Token);
            if (_switchCts != cancellation || _shuttingDown) return;
            IsPreviewing = started;
            DeviceText = started ? device.Name : "连接失败";
            StatusText = _camera.DiagnosticsText;
            OnPropertyChanged(nameof(DeviceDiagnosticsText));
            if (started && Settings.RememberLastDevice)
            {
                Settings.LastDeviceName = device.Name;
                Settings.LastDeviceSymbolicLink = device.SymbolicLink;
                OnPropertyChanged(nameof(LastDeviceText));
            }
        }
        finally
        {
            // 只由"当前这一次"切换负责收尾：连续切设备时，
            // 旧任务的 finally 不能把新任务刚设上的过渡期标志清掉。
            if (_switchCts == cancellation)
            {
                _switchCts = null;
                IsSwitching = false;
            }
            cancellation.Dispose();
        }
    }

    private async Task TogglePreviewAsync()
    {
        if (_isPreviewing || _switchCts is not null)
        {
            _switchCts?.Cancel();
            if (BeforeCameraChangeAsync is not null) await BeforeCameraChangeAsync();
            await _camera.StopAsync();
            IsPreviewing = false;
            StatusText = "预览已暂停";
            FpsText = "—";
        }
        else if (SelectedDevice is not null) await StartPreviewAsync(SelectedDevice);
    }

    private void OnCameraStatus(object? sender, string message)
        => _dispatcher.TryEnqueue(() => { if (_shuttingDown) return; if (!_camera.IsRunning) IsPreviewing = false; StatusText = message; OnPropertyChanged(nameof(DeviceDiagnosticsText)); });
    private void OnSettingPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.ShowBootTime)) OnPropertyChanged(nameof(BootInfoText));
        if (e.PropertyName == nameof(AppSettings.LastDeviceName)) OnPropertyChanged(nameof(LastDeviceText));
    }

    public async Task ShutdownAsync()
    {
        _shuttingDown = true;
        foreach (var command in new[] { CaptureCommand, BurstCaptureCommand, ScanCommand, TogglePreviewCommand, RefreshDevicesCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
        _switchCts?.Cancel();
        if (_captureCompletion is not null) await _captureCompletion.Task;
        await _camera.StopAsync();
        IsPreviewing = false;
        Settings.Dispose();
    }

    // ───────────────────────── 拍摄 ─────────────────────────

    /// <summary>素材保存目录（由设置决定，留空则用默认的「图片\视频展台」）。</summary>
    private string SnapshotFolder => AppPaths.PhotoDirectory(Settings.PhotoFolder);

    private async Task CaptureAsync()
    {
        string path = await SaveCurrentFrameAsync();
        if (!string.IsNullOrEmpty(path)) StatusText = $"已拍摄：{Path.GetFileName(path)}";
    }

    /// <summary>
    /// 取得要保存的一帧。
    /// <para>
    /// 优先让 View 合成（画面上有批注时），失败或没有批注则退回相机原始帧。
    /// </para>
    /// </summary>
    private async Task<SoftwareBitmap?> AcquireFrameAsync()
    {
        if (_shuttingDown || !_camera.IsRunning) return null;
        if (CaptureComposer is not null)
        {
            try
            {
                var composed = await CaptureComposer();
                if (composed is not null) { if (!_shuttingDown && _camera.IsRunning) return composed; composed.Dispose(); return null; }
            }
            catch (Exception ex)
            {
                AppLog.Write($"[VP] 批注合成失败，回退到原始帧：{ex}");
            }
        }

        return _camera.GrabStill();
    }

    /// <summary>连拍时的顶部提示（空串则隐藏）。</summary>
    private string _burstHint = string.Empty;
    public string BurstHint
    {
        get => _burstHint;
        private set
        {
            if (!SetProperty(ref _burstHint, value)) return;
            OnPropertyChanged(nameof(BurstHintVisibility));
        }
    }
    public Visibility BurstHintVisibility
        => string.IsNullOrEmpty(_burstHint) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>模糊度阈值：拉普拉斯方差低于此值视为没对上焦。</summary>
    private const double FocusBlurThreshold = 45.0;

    private async Task BurstCaptureAsync()
    {
        int count = Math.Max(1, (int)Math.Round(Settings.BurstCount));
        int intervalMs = Math.Max(0, Settings.BurstIntervalMs);
        bool focusGuard = Settings.BurstFocusGuard;
        int succeeded = 0;

        for (int i = 0; i < count; i++)
        {
            if (_shuttingDown) break;

            while (focusGuard && !_shuttingDown)
            {
                double? blur = await MeasureBlurAsync();
                if (blur is null || blur.Value >= FocusBlurThreshold) break;
                BurstHint = "画面对焦验证失败，重计时";
                StatusText = "画面对焦验证失败，重计时";
                Services.WinRtCameraService.Log($"[VP] 连拍对焦保护：模糊度 {blur.Value:F1} < {FocusBlurThreshold:F1}，拒拍并重计时");
                await Task.Delay(Math.Max(120, intervalMs));
            }
            BurstHint = string.Empty;
            if (_shuttingDown) break;

            if (!string.IsNullOrEmpty(await SaveCurrentFrameAsync())) succeeded++;
            if (i < count - 1) await Task.Delay(intervalMs);
        }

        BurstHint = string.Empty;
        // 报告真实成功数：中间有帧拿不到时，"N 张"会骗用户以为全存上了
        StatusText = succeeded == count
            ? $"连拍完成（{count} 张）"
            : $"连拍：{succeeded}/{count} 张";
    }

    /// <summary>取当前帧估算模糊度：拉普拉斯响应的方差（无可用帧时返回 null）。</summary>
    private async Task<double?> MeasureBlurAsync()
    {
        try
        {
            using var frame = await AcquireFrameAsync();
            if (frame is null) return null;
            using var bgra = SoftwareBitmap.Convert(frame, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            byte[] pixels = Services.BitmapPixels.ReadBgra(bgra);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            if (w < 8 || h < 8) return null;

            // 下采样到最多 160 宽：够判模糊，也省时间
            int step = Math.Max(1, w / 160);
            int gw = 0;
            for (int x = 0; x < w; x += step) gw++;
            int gh = 0;
            for (int y = 0; y < h; y += step) gh++;
            if (gw < 3 || gh < 3) return null;

            var gray = new double[gw * gh];
            int gi = 0;
            for (int y = 0; y < h; y += step)
                for (int x = 0; x < w; x += step)
                {
                    int idx = (y * w + x) * 4;
                    gray[gi++] = 0.114 * pixels[idx] + 0.587 * pixels[idx + 1] + 0.299 * pixels[idx + 2];
                }

            double sum = 0, sumSq = 0;
            int n = 0;
            for (int y = 1; y < gh - 1; y++)
                for (int x = 1; x < gw - 1; x++)
                {
                    double lap = gray[(y - 1) * gw + x] + gray[(y + 1) * gw + x]
                               + gray[y * gw + x - 1] + gray[y * gw + x + 1] - 4 * gray[y * gw + x];
                    sum += lap;
                    sumSq += lap * lap;
                    n++;
                }
            if (n == 0) return null;
            double mean = sum / n;
            return sumSq / n - mean * mean;
        }
        catch (Exception ex)
        {
            AppLog.Error("MeasureBlur", ex);
            return null;
        }
    }

    private async Task<string> SaveCurrentFrameAsync()
    {
        // GrabStill 返回副本，避免采集线程改写导致撕裂
        using var still = await AcquireFrameAsync();
        if (still is null)
        {
            Services.WinRtCameraService.Log("[VP] 拍照失败：拿不到当前帧（GrabStill 返回 null）");
            StatusText = "无可用画面";
            return string.Empty;
        }

        Services.WinRtCameraService.Log($"[VP] 拍照：取得帧 {still.PixelWidth}×{still.PixelHeight}");

        return await SaveBitmapAsync(still, null);
    }

    /// <summary>
    /// 把一张位图保存到素材目录（拍照与扫描共用）。
    ///
    /// <para>
    /// 格式 / 质量 / 目录 / 文件名前缀都取自设置；
    /// prefixOverride 非空时用它做本次文件名前缀（扫描件用"扫描"）。
    /// </para>
    /// </summary>
    private async Task<string> SaveBitmapAsync(SoftwareBitmap bitmap, string? prefixOverride)
    {
        StorageFile? incompleteFile = null;
        try
        {
            var now = DateTime.Now;

            // ── 输出格式由设置决定（PNG 无损 / JPEG 体积小且可调质量）──
            bool jpeg = Settings.IsJpeg;
            string ext = jpeg ? ".jpg" : ".png";
            string prefix = prefixOverride
                            ?? (string.IsNullOrWhiteSpace(Settings.FileNamePrefix) ? "展台" : Settings.FileNamePrefix);

            string fileName = $"{prefix}_{now:yyyyMMdd_HHmmss_fff}{ext}";
            string folderPath = prefixOverride == "扫描" ? AppPaths.Scans : SnapshotFolder;
            string path = Path.Combine(folderPath, fileName);

            Services.WinRtCameraService.Log($"[VP] 保存目标：{path}");

            // Publish only after encoding succeeds; never replace a photo with a same-millisecond name.
            var folder = await StorageFolder.GetFolderFromPathAsync(folderPath);
            var newFile = await folder.CreateFileAsync(".pending-" + Guid.NewGuid().ToString("N") + ext, CreationCollisionOption.FailIfExists);
            incompleteFile = newFile;

            using (var stream = await newFile.OpenAsync(FileAccessMode.ReadWrite))
            {
                BitmapEncoder encoder;

                if (jpeg)
                {
                    var props = new BitmapPropertySet
                    {
                        ["ImageQuality"] = new BitmapTypedValue((float)(Settings.JpegQuality / 100.0), Windows.Foundation.PropertyType.Single),
                    };
                    encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, props);
                }
                else
                {
                    encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                }

                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync();
            }

            await newFile.RenameAsync(fileName, NameCollisionOption.GenerateUniqueName);
            path = newFile.Path;
            fileName = newFile.Name;
            incompleteFile = null;
            Services.WinRtCameraService.Log($"[VP] 保存成功：{fileName}");

            // 拍照提示音（可在设置里开关）
            if (Settings.CaptureSound)
            {
                try { Services.AppSounds.Capture(); }
                catch (Exception ex) { AppLog.Write($"[VP] 提示音失败：{ex}"); }
            }

            // 拍完自动打开文件夹
            if (Settings.OpenFolderAfterCapture)
            {
                try { Process.Start("explorer.exe", SnapshotFolder); }
                catch (Exception ex) { AppLog.Write($"[VP] 打开文件夹失败：{ex}"); }
            }

            // 可选：把文件放进剪贴板，方便直接粘进课件
            if (Settings.CopyPhotoToClipboard)
            {
                try
                {
                    var file = await StorageFile.GetFileFromPathAsync(path);
                    var dp = new DataPackage();
                    dp.SetStorageItems(new[] { file });
                    Clipboard.SetContent(dp);
                }
                catch (Exception ex)
                {
                    AppLog.Write($"[VP] 复制到剪贴板失败：{ex}");
                }
            }

            Snapshots.Insert(0, new SnapshotItem
            {
                Thumbnail = new BitmapImage(new Uri(path)),
                FilePath = path,
                Timestamp = now,
                PixelWidth = bitmap.PixelWidth,
                PixelHeight = bitmap.PixelHeight,
                FileSize = new FileInfo(path).Length,
            });

            OnPropertyChanged(nameof(SnapshotCount));
            OnPropertyChanged(nameof(SnapshotCountText));
            (ClearSnapshotsCommand as RelayCommand)?.RaiseCanExecuteChanged();

            return path;
        }
        catch (Exception ex)
        {
            if (incompleteFile is not null)
            {
                try { await incompleteFile.DeleteAsync(StorageDeleteOption.PermanentDelete); }
                catch (Exception cleanup) { AppLog.Error("Remove incomplete photo", cleanup); }
            }
            StatusText = $"保存失败";
            AppLog.Write($"[VP] 保存照片失败：{ex}");
            Services.WinRtCameraService.Log($"[VP] 保存失败：{ex}");
            return string.Empty;
        }
    }

    private void DeleteSnapshot()
    {
        if (_selectedSnapshot is null) return;

        try
        {
            if (File.Exists(_selectedSnapshot.FilePath))
                File.Delete(_selectedSnapshot.FilePath);
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 删除文件失败：{ex}");
            StatusText = $"删除失败";
            return;
        }

        Snapshots.Remove(_selectedSnapshot);
        SelectedSnapshot = null;
        OnPropertyChanged(nameof(SnapshotCount));
        OnPropertyChanged(nameof(SnapshotCountText));
        (ClearSnapshotsCommand as RelayCommand)?.RaiseCanExecuteChanged();
        StatusText = "已删除素材";
    }

    private void ClearSnapshots()
    {
        int failed = 0;
        foreach (var snapshot in Snapshots.ToList())
        {
            try
            {
                File.Delete(snapshot.FilePath);
                Snapshots.Remove(snapshot);
                if (ReferenceEquals(SelectedSnapshot, snapshot)) SelectedSnapshot = null;
            }
            catch (Exception ex)
            {
                failed++;
                AppLog.Error("Delete snapshot", ex);
            }
        }
        OnPropertyChanged(nameof(SnapshotCount));
        OnPropertyChanged(nameof(SnapshotCountText));
        (ClearSnapshotsCommand as RelayCommand)?.RaiseCanExecuteChanged();
        StatusText = failed == 0 ? "已清空素材" : $"{failed} 个素材未删除";
    }

    private void OpenSnapshotFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SnapshotFolder,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppLog.Write($"[VP] 打开文件夹失败：{ex}");
        }
    }

    public void Dispose()
    {
        Settings.PropertyChanged -= OnSettingPropertyChanged;
        _camera.StatusChanged -= OnCameraStatus;
        _camera.Dispose();
    }
}
