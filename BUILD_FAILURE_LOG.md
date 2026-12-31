# 构建失败日志

- 提交：ef4132986f7fdc8944cf69adb224cd446ec03c15
- 运行：52905796343
- 触发：push

## contract-identifiers.log

```text
Checked 23 declared identifiers; mismatches=0. This does not verify COM vtables or execution.
COM slot order: PASS

```

## contract-diagnostics.log

```text
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(477,45): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(220,17): warning CA1416: This call site is reachable on all platforms. 'Thread.SetApartmentState(ApartmentState)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(379,23): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(478,45): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(382,23): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(500,19): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.App\Services\RecordingService.cs(545,13): warning CA1416: This call site is reachable on all platforms. 'Marshal.ReleaseComObject(object)' is only supported on: 'windows'. (https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca1416) [D:\a\VideoDocumentCamera\VideoDocumentCamera\tests\Diagnostics.Tests\Diagnostics.Tests.csproj]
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
PASS H264 finalization succeeds
PASS Finalized MP4 has readable video dimensions and duration

```

## build-launcher.log

```text

视频展台 · 构建 (Stage=Launcher, Configuration=Release)
  工程根目录 : D:\a\VideoDocumentCamera\VideoDocumentCamera
  输出目录   : D:\a\VideoDocumentCamera\VideoDocumentCamera\dist

  图标：沿用已入库的 Assets 文件

========================================================================
  ① 编译启动器（原生 Win32 C++）
========================================================================
  VS 安装目录 : C:\Program Files\Microsoft Visual Studio\18\Enterprise
  VsDevCmd    : C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat  (存在: True)
  MSBuild     : C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe  (存在: True)
  项目        : D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.Launcher\Launcher.vcxproj

  cmd /c call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 >nul 2>&1 && "C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe" "D:\a\VideoDocumentCamera\VideoDocumentCamera\src\VideoPresenter.Launcher\Launcher.vcxproj" /p:Configuration=Release /p:Platform=x64 /nologo /v:minimal

::warning::[诊断] MSBuild 退出码 = 0，输出行数 = 9

  启动器编译完成：D:\a\VideoDocumentCamera\VideoDocumentCamera\build\out\x64\Release\VideoPresenter.Launcher.exe （166.5 KB）

========================================================================
  ①·5 校验 XAML 资源名（防 WinUI 2 残留）
========================================================================
✓ XAML 资源名校验通过（检查了 2 个文件，无 WinUI 2 残留）

  阶段 Launcher 完成。

```

## build-app.log

```text

视频展台 · 构建 (Stage=App, Configuration=Release)
  工程根目录 : D:\a\VideoDocumentCamera\VideoDocumentCamera
  输出目录   : D:\a\VideoDocumentCamera\VideoDocumentCamera\dist

  图标：沿用已入库的 Assets 文件

========================================================================
  ①·5 校验 XAML 资源名（防 WinUI 2 残留）
========================================================================
✓ XAML 资源名校验通过（检查了 2 个文件，无 WinUI 2 残留）

========================================================================
  ② 发布主程序（WinUI 3 / 自包含 / 体积优先）
========================================================================
  输出：D:\a\VideoDocumentCamera\VideoDocumentCamera\dist\app

::warning::[诊断] dotnet publish 退出码 = 0，输出行数 = 1626
  启动器已复制到发布目录。
  跳过代码混淆（默认关闭；如需启用请加 -Obfuscate）。
  许可协议（LICENSE.txt）已随程序分发。
  已裁剪 79 个非中英语言资源目录
  已整理 187 个托管程序集到 lib/

  发布完成：288 个文件，158.1 MB

  阶段 App 完成。

```

## build-msi.log

```text

视频展台 · 构建 (Stage=Msi, Configuration=Release)
  工程根目录 : D:\a\VideoDocumentCamera\VideoDocumentCamera
  输出目录   : D:\a\VideoDocumentCamera\VideoDocumentCamera\dist

  图标：沿用已入库的 Assets 文件

========================================================================
  ①·5 校验 XAML 资源名（防 WinUI 2 残留）
========================================================================
✓ XAML 资源名校验通过（检查了 2 个文件，无 WinUI 2 残留）

========================================================================
  ④ 打包 MSI（WiX v4）
========================================================================
  已生成许可协议：D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\EULA.rtf
  已生成 WiX 文件清单：D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\wix\GeneratedFiles.wxs （288 个文件 / 14 个目录）
  工程        : D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\wix\VideoPresenter.Msi.wixproj
  VpPublishDir: D:\a\VideoDocumentCamera\VideoDocumentCamera\dist\app\
  VpVersion   : 1.0.0

::warning::[诊断] WiX 退出码 = 0，输出行数 = 14
  MSI 打包完成。

  阶段 Msi 完成。

```

## build-exe.log

```text

视频展台 · 构建 (Stage=Exe, Configuration=Release)
  工程根目录 : D:\a\VideoDocumentCamera\VideoDocumentCamera
  输出目录   : D:\a\VideoDocumentCamera\VideoDocumentCamera\dist

  图标：沿用已入库的 Assets 文件

========================================================================
  ①·5 校验 XAML 资源名（防 WinUI 2 残留）
========================================================================
✓ XAML 资源名校验通过（检查了 2 个文件，无 WinUI 2 残留）

========================================================================
  ⑤ 打包 EXE（Inno Setup 6）
========================================================================
  已生成许可协议：D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\EULA.rtf
  ISCC: C:\Program Files (x86)\Inno Setup 6\ISCC.exe
  脚本: D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\exe\setup.iss

::warning::[诊断] ISCC 退出码 = 2，输出行数 = 85
::error::[ISCC#1] Parsing [Setup] section, line 56 / Parsing [Setup] section, line 57 / Parsing [Setup] section, line 58 / Parsing [Setup] section, line 59 / Parsing [Setup] section, line 60 / Parsing [Setup] section, line 61 / Parsing [Setup] section, line 62 / Parsing [Setup] section, line 68 / Parsing [Setup] section, line 73 / Parsing [Setup] section, line 74
::error::[ISCC#2] Parsing [Setup] section, line 75 / Parsing [Setup] section, line 76 / Parsing [Setup] section, line 77 / Parsing [Setup] section, line 78 / Parsing [Setup] section, line 80 / Parsing [Setup] section, line 83 / Parsing [Setup] section, line 84 / Parsing [Setup] section, line 85 / Parsing [Setup] section, line 86 / Parsing [Setup] section, line 88
::error::[ISCC#3] Parsing [Setup] section, line 89 / Parsing [Setup] section, line 90 / Parsing [Setup] section, line 91 / Parsing [Setup] section, line 93 / Parsing [Setup] section, line 94 / Parsing [Setup] section, line 96 / Parsing [Setup] section, line 97 / Parsing [Setup] section, line 98 / Parsing [Setup] section, line 99 / Parsing [Setup] section, line 100
::error::[ISCC#4] Parsing [Setup] section, line 102 / Reading file (LicenseFile) / Reading file (WizardImageFile) / Reading file (WizardSmallImageFile) / Preparing Setup program executable / Verification successful / Updating icons (Setup.e32) / Updating version info (Setup.e32) / Determining language code pages / Parsing [Languages] section, line 124
::error::[ISCC#5] Reading file: C:\Program Files (x86)\Inno Setup 6\Default.isl / Parsing [Languages] section, line 127 / Reading file: D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\Languages\ChineseSimplified.isl / Messages in script file / Reading default messages from Default.isl / Parsing [Languages] section, line 124 / Reading file: C:\Program Files (x86)\Inno Setup 6\Default.isl / Parsing [Languages] section, line 127 / Reading file: D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\Languages\ChineseSimplified.isl / Parsing [LangOptions], [Messages], and [CustomMessages] sections
::error::[ISCC#6] Messages in script file / Reading [Code] section / Parsing [Tasks] section, line 133 / Parsing [Tasks] section, line 134 / Parsing [Dirs] section, line 137 / Parsing [Dirs] section, line 138 / Parsing [Icons] section, line 145 / Parsing [Icons] section, line 146 / Parsing [Icons] section, line 147 / Parsing [Registry] section, line 156
::error::[ISCC#7] Parsing [Registry] section, line 158 / Parsing [Registry] section, line 162 / Parsing [Registry] section, line 163 / Parsing [Registry] section, line 164 / Parsing [Registry] section, line 165 / Parsing [Registry] section, line 166 / Parsing [Registry] section, line 167 / Parsing [Run] section, line 150 / Parsing [Files] section, line 142 / Compiling [Code] section
::error::[ISCC#8] Error on line 324 in D:\a\VideoDocumentCamera\VideoDocumentCamera\installer\exe\setup.iss: Column 4: / Semicolon (';') expected. / Compile aborted.
::error::[build.ps1] EXE 打包失败（ISCC exit code = 2）。
::error::[位置] 行 871 : throw "EXE 打包失败（ISCC exit code = $isccExit）。"

```


