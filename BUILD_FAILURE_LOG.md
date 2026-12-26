# 构建失败日志

- 提交：b7bbb7edd94f6e5f99b8134849427a20ae42f850
- 运行：51978970148
- 触发：push

## contract-identifiers.log

```text
Checked 23 declared identifiers; mismatches=0. This does not verify COM vtables or execution.
COM slot order: PASS

```

## contract-diagnostics.log

```text
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(499,19): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(216,17): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(477,45): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(476,45): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(228,17): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(544,13): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
PASS IMFSample native vtable slots
PASS timeout does not complete/cancel native task
PASS reject overlap before invoking native factory
PASS cleanup waits for timed-out native operation
PASS retirement is idempotent
PASS native completion releases exactly once
PASS retired session cannot be reused
PASS cancel only waiting; ownership retained
PASS late native failure observed before cleanup
PASS late-created resource is retained and reclaimed
PASS normal generic native result preserved
PASS cleanup failure remains visible to reconnect barrier
PASS frame ownership contracts and concurrent stop/enqueue
PASS blocked encoder retains ownership and rejects restart
PASS encoder cleanup resumes after worker exit
PASS photos beneath Users
PASS reject traversal
PASS reject sibling prefix
PASS users root exists
PASS fallback is explained
PASS layout is describable
PASS archive completed month
PASS retain current month
PASS archive Unicode integrity
PASS idempotent retry
PASS merge late import
PASS conflict retains originals
PASS 100 concurrent log records
PASS daily filename
PASS fatal exception details
ALL DIAGNOSTICS TESTS PASSED

```

## contract-windows.log

```text
PASS BGRA buffer byte order/length 4x3
PASS PNG encoder produced bytes 4x3
PASS encoded image decodes with original dimensions, jpeg=False
PASS PNG lossless pixel roundtrip
PASS JPEG encoder produced bytes 4x3
PASS encoded image decodes with original dimensions, jpeg=True
PASS BGRA buffer byte order/length 13x5
PASS PNG encoder produced bytes 13x5
PASS encoded image decodes with original dimensions, jpeg=False
PASS PNG lossless pixel roundtrip
PASS JPEG encoder produced bytes 13x5
PASS encoded image decodes with original dimensions, jpeg=True
PASS BGRA straight-to-premultiplied alpha conversion
PASS reject invalid BGRA byte count
PASS publishing colliding photo preserves old file
PASS publishing uses actual unique file path
PASS temporary photo name disappears after successful publish
ALL WINDOWS BITMAP/STORAGE CONTRACTS PASSED (NOT A CAMERA OR WINUI DISPLAY TEST)
PASS H264 recorder starts
2026-12-26 16:59:14.902 +00:00 [INFO] [Recording] [pid=1380 tid=8 session=167581f398e44403b771dbfaef1e3877] [VP-REC] MFStartup 成功
2026-12-26 16:59:15.385 +00:00 [INFO] [Recording] [pid=1380 tid=8 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 开始录制：D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Windows.Contracts.Tests\bin\Release\net8.0-windows10.0.19041.0\win-x64\RecordingContracts\fdbce72c5cac4f1688659e00865fd2c3\contract.mp4（64×48@10, 0Mbps）
2026-12-26 16:59:15.418 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:15.502 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:15.601 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:15.709 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:15.820 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:15.923 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.026 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.138 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.249 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.361 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.471 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.572 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入帧异常：Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.682 +00:00 [INFO] [Recording] [pid=1380 tid=10 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 写入线程退出，共写入 0 帧，末帧时间戳 1.78s
2026-12-26 16:59:16.698 +00:00 [INFO] [Recording] [pid=1380 tid=5 session=167581f398e44403b771dbfaef1e3877] [VP-REC] Finalize 失败：System.InvalidCastException: Unable to cast COM object of type 'System.__ComObject' to interface type 'IMFSinkWriter'. This operation failed because the QueryInterface call on the COM component for the interface with IID '{3137F1CD-FE5E-4805-A5D8-FB477448CB3D}' failed due to the following error: No such interface supported (0x80004002 (E_NOINTERFACE)).
2026-12-26 16:59:16.698 +00:00 [INFO] [Recording] [pid=1380 tid=5 session=167581f398e44403b771dbfaef1e3877] |    at System.StubHelpers.StubHelpers.GetCOMIPFromRCW(Object objSrc, IntPtr pCPCMD, IntPtr& ppTarget, Boolean& pfNeedsRelease)
2026-12-26 16:59:16.698 +00:00 [INFO] [Recording] [pid=1380 tid=5 session=167581f398e44403b771dbfaef1e3877] |    at VideoPresenter.App.Services.RecordingService.IMFSinkWriter.Finalize_()
2026-12-26 16:59:16.698 +00:00 [INFO] [Recording] [pid=1380 tid=5 session=167581f398e44403b771dbfaef1e3877] |    at VideoPresenter.App.Services.RecordingService.FinishStop() in D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs:line 377
2026-12-26 16:59:16.709 +00:00 [INFO] [Recording] [pid=1380 tid=5 session=167581f398e44403b771dbfaef1e3877] [VP-REC] 录制结束：D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Windows.Contracts.Tests\bin\Release\net8.0-windows10.0.19041.0\win-x64\RecordingContracts\fdbce72c5cac4f1688659e00865fd2c3\contract.mp4（写入 0 帧，丢帧 0，实际时长 1.8s）

Unhandled exception. System.Exception: FAIL H264 finalization succeeds
   at Program.<<Main>$>g__Check|0_0(Boolean condition, String label) in D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Windows.Contracts.Tests\Program.cs:line 8
   at Program.<Main>$(String[] args) in D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Windows.Contracts.Tests\Program.cs:line 93
   at Program.<Main>(String[] args)

```


