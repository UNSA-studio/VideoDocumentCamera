// Diagnostic doubles. No COM, real devices or actual media encoding.
using Windows.Graphics.Imaging;
using Windows.Storage;
namespace Microsoft.UI.Dispatching {
    public sealed class DispatcherQueue {
        public static DispatcherQueue GetForCurrentThread() => new();
        public bool TryEnqueue(Action callback) { callback(); return true; }
    }
}
namespace Microsoft.UI.Xaml { public enum Visibility { Visible, Collapsed } public record GridLength(double Length); }
namespace Microsoft.UI.Xaml.Media.Imaging { public record BitmapImage(Uri Source); }
namespace Windows.Foundation { public enum PropertyType { Single } }
namespace Windows.Graphics.Imaging {
    public enum BitmapPixelFormat { Bgra8 } public enum BitmapAlphaMode { Premultiplied }
    public sealed record SoftwareBitmap(int Serial) : IDisposable {
        public int PixelWidth => 2; public int PixelHeight => 2;
        public void Dispose() { }
        public static SoftwareBitmap Convert(SoftwareBitmap b, BitmapPixelFormat f, BitmapAlphaMode a) => new(b.Serial);
    }
    public class BitmapPropertySet : Dictionary<string,BitmapTypedValue> { }
    public record BitmapTypedValue(float Q, Windows.Foundation.PropertyType T);
    public sealed class BitmapEncoder {
        public static Guid PngEncoderId => Guid.Empty; public static Guid JpegEncoderId => Guid.Empty;
        public static readonly List<int> Seen = new();
        public static TaskCompletionSource? Block;
        public static Task<BitmapEncoder> CreateAsync(Guid g, Stream s, BitmapPropertySet? p=null) => Task.FromResult(new BitmapEncoder());
        public void SetSoftwareBitmap(SoftwareBitmap b) { Seen.Add(b.Serial); }
        public Task FlushAsync() => Block?.Task ?? Task.CompletedTask;
    }
}
namespace Windows.Storage.Streams { class StreamStub {} }
namespace Windows.Storage {
    public enum FileAccessMode { ReadWrite } public enum StorageDeleteOption { PermanentDelete }
    public enum CreationCollisionOption { FailIfExists } public enum NameCollisionOption { GenerateUniqueName }
    public sealed class StorageFolder(string path) {
        public static Task<StorageFolder> GetFolderFromPathAsync(string path) => Task.FromResult(new StorageFolder(path));
        public Task<StorageFile> CreateFileAsync(string fileName, CreationCollisionOption o) => Task.FromResult(new StorageFile(System.IO.Path.Combine(path,fileName)));
    }
    public sealed class StorageFile(string path) {
        public string Path {get; private set;} = path; public string Name => System.IO.Path.GetFileName(Path);
        public static Task<StorageFile> GetFileFromPathAsync(string path) => Task.FromResult(new StorageFile(path));
        public Task<Stream> OpenAsync(FileAccessMode mode) => Task.FromResult<Stream>(File.Create(Path));
        public Task DeleteAsync(StorageDeleteOption option) { File.Delete(Path); return Task.CompletedTask; }
        public Task RenameAsync(string name, NameCollisionOption option) {
            var newPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!,name);
            if (File.Exists(newPath)) newPath += Guid.NewGuid().ToString("N");
            File.Move(Path,newPath); Path=newPath; return Task.CompletedTask;
        }
    }
}
namespace Windows.ApplicationModel.DataTransfer {
    public sealed class DataPackage { public void SetStorageItems(StorageFile[] files) {} }
    public static class Clipboard { public static void SetContent(DataPackage d) {} }
}
namespace VideoPresenter.App.Boot { public class BootSignal { public static BootSignal Instance => new(); public bool HasSession=>false; public int ElapsedMs=>0; } }
namespace VideoPresenter.App.Services {
    public static class BitmapPixels {
        // Stub: the real reader needs WinRT buffer APIs; tests only need the blur path to run.
        public static byte[] ReadBgra(SoftwareBitmap bitmap) => new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
    }
    public static class AppSounds { public static void Capture() {} }
    public static class DocumentScanner { public record Result(bool Found, SoftwareBitmap? Rectified, string Message); public static Result Scan(SoftwareBitmap b)=>new(true,b,"ok"); }
    public class WinRtCameraService : ICameraService {
        public static void Log(string s) { }
        public IReadOnlyList<CameraDevice> Devices {get; set;} = [];
        public double DisplayFps => 30; public double Fps => 30;
        public string DiagnosticsText {get; private set;} = "ok";
        public bool IsRunning {get; private set;}
        public int Latest = 7;
        public string? SelectedId;
        public event EventHandler? FrameAvailable { add {} remove {} }
        public event EventHandler<string>? StatusChanged;
        public Task RefreshDevicesAsync(CancellationToken cancellationToken=default) => Task.CompletedTask;
        public Task<bool> StartAsync(CameraDevice device, CancellationToken cancellationToken=default) { SelectedId=device.SymbolicLink; IsRunning=true; return Task.FromResult(true); }
        public Task StopAsync(CancellationToken cancellationToken=default) { IsRunning=false; Latest=-1; return Task.CompletedTask; }
        // Model the post-first-frame CaptureFailed path: clear IsRunning but retain latest, send StatusChanged.
        public void Fail() { IsRunning=false; DiagnosticsText="采集失败：断开"; StatusChanged?.Invoke(this, DiagnosticsText); }
        public SoftwareBitmap? GrabStill() => Latest<0 ? null : new(Latest);
        public Task<SoftwareBitmap?> GrabStillAsync() => Task.FromResult(GrabStill());
        public byte[]? GrabFrameBytes() => null;
        public void Dispose() {}
    }
}
