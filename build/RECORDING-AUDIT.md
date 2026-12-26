# Recording and snapshot audit

Version remains 1.0.0. Existing toolbar placement, full-screen controls, capture cadence and automatic development publishing are retained.

## Changes

- Consolidate the duplicate Media Foundation attribute, sample and buffer declarations. `ComImport` sample methods now explicitly include the 30 inherited native attribute slots before the 14 sample slots. Identifier checks alone cannot detect this ABI error.
- Validate slot order offline and selected method indices with reflection. The Windows contract suite now creates an H.264 MP4, finalizes it and reads its dimensions and duration through Windows media properties.
- Stop and finalize recording outside the UI dispatcher. Repeated stop requests share the same in-flight task; closing waits for that task.
- A blocked writer retains its queue, COM writer and MFStartup reference until its thread actually exits. A background continuation finalizes and releases resources afterward. Restarting that service during deferred cleanup is rejected.
- Enqueue and stop use the same lock to avoid adding after `CompleteAdding`. Queue identity checks prevent an old producer from entering a new session.
- Record enqueue timestamps rather than encoder processing timestamps. Check sample/buffer HRESULTs and do not display a successful save after an unfinished or failed finalization.
- Transfer fresh capture arrays into the bounded recording queue rather than copying an entire frame a second time. The public `WriteFrame` API still copies caller-owned memory. Ownership contracts are regression tested.
- Failed snapshot deletions remain visible and report an error. Clearing a collection removes only successfully deleted files.

## Local validation

- Diagnostics console suite: passed, including frame ownership, concurrent stop/enqueue, blocked-writer ownership and deferred cleanup tests. These tests simulate native blocking without calling Windows APIs.
- Media Foundation identifier and explicit sample-slot checks: passed (23 declarations checked after deduplication).
- Windows contract test project: cross-compiles successfully, zero warnings/errors. Actual WinRT/Media Foundation execution still requires Windows.
- Complete WinUI application build: cannot execute the Windows-only XAML compiler in this Linux/Android environment. Windows CI remains required.
- Linking native recording code into the cross-platform diagnostics project produces CA1416 warnings for COM release calls. The portable tests deliberately never acquire native COM objects.

## Still requires Windows/device validation

Camera hot-plug/reconnect, rapid device switching during recording, orientation and stride on actual UVC devices, disk-full/access-denied paths, full-screen UI behavior, and long-duration recordings. A native encoder that never returns cannot safely be force-released in-process; closing the process while it remains stuck may leave an incomplete file. This audit does not claim that every application bug has been eliminated.
