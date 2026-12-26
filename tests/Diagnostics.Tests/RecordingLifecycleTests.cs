// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Required Notice: Copyright (C) 2026 UNSA Studio
using System.Reflection;
using VideoPresenter.App.Services;

internal static class RecordingLifecycleTests
{
    public static async Task RunAsync()
    {
        // Copying public API and ownership-transfer hot path have distinct contracts.
        using (var queuedRecorder = new RecordingService())
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var queue = new System.Collections.Concurrent.BlockingCollection<(byte[] Pixels, long Timestamp)>(6);
            typeof(RecordingService).GetField("_queue", flags)!.SetValue(queuedRecorder, queue);
            typeof(RecordingService).GetField("_width", flags)!.SetValue(queuedRecorder, 1);
            typeof(RecordingService).GetField("_height", flags)!.SetValue(queuedRecorder, 1);
            typeof(RecordingService).GetProperty(nameof(RecordingService.IsRecording))!.SetValue(queuedRecorder, true);
            byte[] pixels = [1, 2, 3, 255];
            queuedRecorder.WriteFrame(pixels);
            if (!queue.TryTake(out var copied) || ReferenceEquals(copied.Pixels, pixels))
                throw new Exception("Public frame API did not copy caller-owned memory");
            queuedRecorder.WriteOwnedFrame(pixels);
            if (!queue.TryTake(out var owned) || !ReferenceEquals(owned.Pixels, pixels))
                throw new Exception("Owned-frame path performed a redundant copy");
            var producer = Task.Run(() =>
            {
                for (int i = 0; i < 10000; i++) queuedRecorder.WriteOwnedFrame(pixels);
            });
            queuedRecorder.Stop();
            await producer;
            Console.WriteLine("PASS frame ownership contracts and concurrent stop/enqueue");
        }
        // Simulate a blocked native encoder without invoking any Windows APIs.
        using var release = new ManualResetEventSlim();
        using var recorder = new RecordingService();
        var worker = new Thread(() =>
        {
            release.Wait();
            // Simulate the owner thread's finally block; no native COM writer is allocated.
            typeof(RecordingService).GetMethod("FinishStop", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(recorder, null);
        }) { IsBackground = true };
        var threadField = typeof(RecordingService).GetField("_writeThread", BindingFlags.Instance | BindingFlags.NonPublic)!;
        threadField.SetValue(recorder, worker);
        typeof(RecordingService).GetProperty(nameof(RecordingService.IsRecording))!.SetValue(recorder, true);
        worker.Start();
        try
        {
            await Task.Run(recorder.Stop).WaitAsync(TimeSpan.FromSeconds(15));
            if (!ReferenceEquals(threadField.GetValue(recorder), worker))
                throw new Exception("Encoder ownership released before blocked worker exited");
            if (recorder.Start("must-not-open.mp4", 64, 48, 10))
                throw new Exception("Restart admitted while old encoder is still alive");
            if (recorder.LastStopSucceeded) throw new Exception("Unfinished recording reported success");
            Console.WriteLine("PASS blocked encoder retains ownership and rejects restart");
        }
        finally { release.Set(); worker.Join(); }
        if (!SpinWait.SpinUntil(() => threadField.GetValue(recorder) is null, TimeSpan.FromSeconds(5)))
            throw new Exception("Deferred encoder cleanup did not complete");
        Console.WriteLine("PASS encoder cleanup resumes after worker exit");
    }
}
