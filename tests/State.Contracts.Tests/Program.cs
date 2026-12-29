// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
// State contracts only: simulated UI/camera/encoder, production ViewModel and services.
using System.Collections.Concurrent;
using System.Reflection;
using VideoPresenter.App.Services;
using VideoPresenter.App.ViewModels;
using Windows.Graphics.Imaging;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
static void Field(object target, string name, object value) => target.GetType()
    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

string sandbox = Path.Combine(AppContext.BaseDirectory, "state-contract-" + Guid.NewGuid().ToString("N"));
typeof(AppPaths).GetField("_usersRoot", BindingFlags.Static | BindingFlags.NonPublic)!
    .SetValue(null, Path.Combine(sandbox, "Users"));
AppPaths.Initialize();
// Use the disposable Windows runner's legacy profile; preserve any pre-existing files.
string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "UNSA Studio", "VideoDocumentCamera", "Data", "Users", AppPaths.UserKey, "Media", "Photos");
Directory.CreateDirectory(legacy);
string fixture = "contract-" + Guid.NewGuid().ToString("N") + ".png";
File.WriteAllText(Path.Combine(legacy, fixture), "legacy fixture");
File.WriteAllText(Path.Combine(AppPaths.Logs, "startup-contract.log"), "startup already wrote logs");
await AppPaths.ImportLegacyDataAsync();
Check(File.Exists(Path.Combine(AppPaths.Photos, fixture)), "startup logs must not suppress legacy media import");
File.WriteAllText(Path.Combine(AppPaths.Photos, fixture), "current fixture");
await AppPaths.ImportLegacyDataAsync();
Check(File.ReadAllText(Path.Combine(AppPaths.Photos, fixture)) == "current fixture", "migration preserves current files");
File.Delete(Path.Combine(legacy, fixture));

using (var recorder = new RecordingService())
{
    using var queue = new BlockingCollection<(byte[] Pixels, long Timestamp)>(6);
    Field(recorder, "_width", 640);
    Field(recorder, "_height", 480);
    Field(recorder, "_queue", queue);
    typeof(RecordingService).GetProperty(nameof(RecordingService.IsRecording))!.SetValue(recorder, true);
    byte[] frame = new byte[640 * 480 * 4];
    recorder.WriteOwnedFrame(frame);
    Check(queue.TryTake(out var accepted) && ReferenceEquals(accepted.Pixels, frame), "matching frame retains ownership");
    recorder.WriteOwnedFrame(new byte[1280 * 720 * 4]);
    for (int i = 0; i < 5; i++) recorder.WriteOwnedFrame(new byte[320 * 240 * 4]);
    Check(queue.Count == 0 && recorder.DroppedFrames == 6, "reject and count both larger and smaller frames");
    recorder.WriteFrame(new byte[1280 * 720 * 4]);
    Check(queue.Count == 0 && recorder.DroppedFrames == 7, "copying entry point also rejects size mismatch");
    recorder.Stop();
}

var a = new CameraDevice(0, "USB Camera", "A");
var b = new CameraDevice(1, "USB Camera", "B");
var camera = new WinRtCameraService { Devices = [a, b] };
using (var vm = new MainViewModel(camera))
{
    vm.Settings.AutoConnectSingleDevice = false;
    vm.Settings.RememberLastDevice = true;
    vm.Settings.LastDeviceName = string.Empty;
    vm.Settings.LastDeviceSymbolicLink = string.Empty;
    vm.Settings.OpenFolderAfterCapture = false;
    vm.Settings.CopyPhotoToClipboard = false;
    vm.Settings.CaptureSound = false;
    int commandEvents = 0, bootEvents = 0, deviceEvents = 0;
    vm.TogglePreviewCommand.CanExecuteChanged += (_, _) => commandEvents++;
    vm.PropertyChanged += (_, e) => {
        if (e.PropertyName == nameof(vm.BootInfoText)) bootEvents++;
        if (e.PropertyName == nameof(vm.LastDeviceText)) deviceEvents++;
    };
    await vm.BeginStartupScanAsync();
    var stopGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    vm.BeforeCameraChangeAsync = () => stopGate.Task;
    vm.SelectedDevice = b;
    Check(camera.SelectedId is null && vm.IsSwitching, "camera change waits for recording finalization");
    stopGate.SetResult(true);
    for (int i = 0; i < 300 && !vm.IsPreviewing; i++) await Task.Delay(10);
    Check(camera.SelectedId == "B" && vm.IsPreviewing, "camera starts after finalization");
    Check(commandEvents > 0 && vm.TogglePreviewCommand.CanExecute(null), "selection refreshes pause command");
    bootEvents = 0;
    vm.Settings.ShowBootTime = !vm.Settings.ShowBootTime;
    Check(bootEvents == 1, "boot setting notifies dependent binding");
    deviceEvents = 0;
    vm.Settings.LastDeviceName = "Document Camera";
    Check(deviceEvents == 1, "remembered name notifies dependent binding");
    vm.Settings.LastDeviceName = b.Name;
    camera.Latest = 73;
    vm.CaptureCommand.Execute(null);
    Check(vm.SnapshotCount == 1 && BitmapEncoder.Seen.Last() == 73, "connected camera captures a photo");
    camera.Fail();
    Check(!vm.IsPreviewing && !vm.CaptureCommand.CanExecute(null)
        && !vm.ScanCommand.CanExecute(null) && !vm.BurstCaptureCommand.CanExecute(null), "disconnect disables acquisition commands");
    vm.CaptureCommand.Execute(null);
    Check(vm.SnapshotCount == 1 && BitmapEncoder.Seen.Count == 1, "forced command cannot save stale frame");
    await vm.ShutdownAsync();
}

var restored = new WinRtCameraService { Devices = [a, b] };
using (var vm = new MainViewModel(restored))
{
    await vm.BeginStartupScanAsync();
    Check(restored.SelectedId == "B" && vm.IsPreviewing, "restore same-name devices by symbolic link");
    restored.Latest = 89;
    BitmapEncoder.Block = new(TaskCreationOptions.RunContinuationsAsynchronously);
    vm.CaptureCommand.Execute(null);
    Check(BitmapEncoder.Seen.Last() == 89, "photo save entered encoder");
    var shutdown = vm.ShutdownAsync();
    await Task.WhenAny(shutdown, Task.Delay(150));
    bool waited = !shutdown.IsCompleted;
    BitmapEncoder.Block.SetResult();
    await shutdown.WaitAsync(TimeSpan.FromSeconds(10));
    Check(waited, "shutdown waits for pending encoder flush");
    Check(vm.SnapshotCount == 1 && !Directory.EnumerateFiles(AppPaths.Photos, ".pending-*").Any(), "shutdown completes atomic photo save");
    Check(!vm.CaptureCommand.CanExecute(null), "shutdown leaves capture disabled");
}
Console.WriteLine("ALL STATE CONTRACTS PASSED; NOT A REAL CAMERA, ENCODER, OR WINUI DISPLAY TEST");
