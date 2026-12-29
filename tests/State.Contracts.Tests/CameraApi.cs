using Windows.Graphics.Imaging;
using static VideoPresenter.App.Services.MediaFoundationInterop;
namespace VideoPresenter.App.Services;

/// <summary>视频展台设备（高拍仪 / USB 摄像头 / 采集卡 …）。</summary>
public sealed record CameraDevice(int Index, string Name, string SymbolicLink)
{
    public override string ToString() => Name;
}

/// <summary>采集服务抽象。</summary>
public interface ICameraService : IDisposable
{
    IReadOnlyList<CameraDevice> Devices { get; }
    string DiagnosticsText { get; }
    bool IsRunning { get; }
    double Fps { get; }
    event EventHandler? FrameAvailable;
    event EventHandler<string>? StatusChanged;
    Task RefreshDevicesAsync(CancellationToken cancellationToken = default);
    Task<bool> StartAsync(CameraDevice device, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    SoftwareBitmap? GrabStill(); // Caller owns and disposes the snapshot.

    /// <summary>
    /// 在后台线程取一张当前帧的独立副本（调用方负责 Dispose）。
    ///
    /// <para>
    /// 与 <see cref="GrabStill"/> 的区别：整图内存拷贝发生在哪个线程。
    /// 1080p 一帧 8MB，UI 线程上拷贝一次 2~4ms，每帧都拷就会让界面发涩。
    /// 相机节拍与预览显示走这个版本，把拷贝摊到线程池上。
    /// </para>
    /// </summary>
    Task<SoftwareBitmap?> GrabStillAsync();

    /// <summary>取当前帧的 BGRA8 原始字节（给录像用）。</summary>
    byte[]? GrabFrameBytes();
}
