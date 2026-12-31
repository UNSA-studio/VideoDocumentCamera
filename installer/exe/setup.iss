; ============================================================================
;  视频展台 · EXE 安装包脚本（Inno Setup 6）
;  开发商 / 发布者：UNSA Studio
;
;  编译：
;      ISCC.exe installer\exe\setup.iss
;  或：
;      .\build\build.ps1 -Package Exe
;
;  与 MSI 版本的关系
;  ────────────────────────────────────────────────────────────────────────
;      两者功能等价，任选其一：
;        · MSI —— 适合企业批量部署（支持组策略 / SCCM / 静默安装）
;        · EXE —— 适合个人用户（向导更友好，中文体验更完整）
; ============================================================================

; ── 产品信息 ─────────────────────────────────────────────────────────────────
;  用 #ifndef 包裹：命令行可以用 ISCC /DMyAppName="…" /DMyAppVersion="…" 覆盖；
;  若不包裹，命令行定义与这里的 #define 同名会触发 ISPP 的重复符号错误。
#ifndef MyAppName
  #define MyAppName "视频展台"
#endif

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#ifndef MyAppPublisher
  #define MyAppPublisher "UNSA Studio"
#endif

#ifndef MyAppURL
  #define MyAppURL "https://www.unsa.studio/"
#endif

#ifndef MyAppExeName
  #define MyAppExeName "VideoPresenter.Launcher.exe"
#endif

; 工作室统一目录：C:\\Program Files\\UNSA-Studio\\VDC
;  所有 UNSA Studio 的软件都装在 <父目录>\\UNSA-Studio\\<产品缩写>。
#ifndef AppStudioFolder
  #define AppStudioFolder "UNSA-Studio"
#endif
#ifndef AppDirName
  #define AppDirName "VDC"
#endif

[Setup]
; AppId 一旦发布不可更改，否则会被视为另一个产品。
; 这里刻意【不写花括号】—— Inno 里 { 是常量起始符，{{ 表示字面 {，
; 写成 {{GUID} 会在部分版本上产生解析歧义（实测 Inno Setup 6.7 报
; "Parsing [Setup] section, line 42"）。AppId 允许是任意字符串，
; 用纯 GUID 文本最稳。
AppId=9C4B7A21-6E58-4D33-A1F7-2B8E5C90D6A4
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

; 许可协议：使用 build.ps1 从 EULA.txt 转换出的 RTF。
;  为什么不用 .txt：Inno 读取无 BOM 的文本文件时按【系统 ANSI 代码页】解析，
;  而 CI runner 是英文 Windows（代码页 1252）—— 中文会变乱码。
;  RTF 里中文以 \u<码点>? 转义并声明 \ansicpg936，任何系统都能正确显示。
LicenseFile=..\EULA.rtf

; 安装目录：C:\Program Files\UNSA-Studio\VDC
;  UNSA-Studio = 工作室统一目录；VDC = VideoDocumentCamera 缩写，纯 ASCII。
;  用户可见的名称（开始菜单 / 桌面快捷方式 / 控制面板）仍然是中文「视频展台」。
DefaultDirName={autopf}\{#AppStudioFolder}\{#AppDirName}
DefaultGroupName=UNSA Studio
AppendDefaultDirName=no
UsePreviousAppDir=no
DisableProgramGroupPage=yes
AllowNoIcons=yes

OutputDir=..\..\dist
; 安装包文件名用缩写 vdc（VideoDocumentCamera），短、好敲、纯 ASCII。
; 用户可见的产品名仍然是中文「视频展台」，见 AppName。
OutputBaseFilename=vdc-{#MyAppVersion}-x64-setup
SetupIconFile=..\..\src\VideoPresenter.App\Assets\VideoPresenter.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}（UNSA Studio）

Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
; 用传统值 x64（而非 Inno Setup 6.3+ 才引入的 x64compatible），兼容性最好
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64

MinVersion=10.0.17763
VersionInfoVersion=1.0.0.0
VersionInfoCompany=UNSA Studio
VersionInfoDescription=视频展台 安装程序
VersionInfoProductName=视频展台
; 产品名后的 (C) 行会显示在文件属性中
VersionInfoCopyright=Copyright (C) 2026 UNSA Studio. All rights reserved.

; ── 数字签名（主体必须为 UNSA Studio）───────────────────────────────────
;  在 Inno Setup 中配置 SignTool：
;      Tools → Configure Sign Tools… → Name: unsa
;      Command: "C:\Program Files (x86)\Windows Kits\10\bin\x64\signtool.exe" sign
;               /fd SHA256 /f "C:\certs\unsa-studio.pfx" /p <密码>
;               /tr http://timestamp.digicert.com /td SHA256 $f
;  配置后取消下面一行的注释即可自动签名。
;SignTool=unsa

; ── 语言 ─────────────────────────────────────────────────────────────────────
;  简体中文语言文件随仓库提供：installer/Languages/ChineseSimplified.isl
;  （取自 Inno Setup 官方源码仓库 jrsoftware/issrc 的 Files/Languages/）
;
;  为什么不直接引用构建机自带的语言目录：各版本 Inno Setup 的安装包里
;  是否附带该文件并不稳定 —— CI 上就实际报过
;      Couldn't open include file "...\Inno Setup 6\Languages\ChineseSimplified.isl"
;  自带一份才能保证任何机器上构建出来的安装包语言都一致。
;
;  优先级：仓库自带 > 构建机自带 > 仅英文（三种情况都不会报错）
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

#if FileExists("..\Languages\ChineseSimplified.isl")
Name: "chinesesimplified"; MessagesFile: "..\Languages\ChineseSimplified.isl"
#elif FileExists(AddBackslash(CompilerPath) + "Languages\ChineseSimplified.isl")
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："
Name: "launchafter"; Description: "安装完成后立即运行 视频展台"; GroupDescription: "附加任务："; Flags: unchecked

[Dirs]
Name: "{app}\Users"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{app}\Users\Shared\CrashDumps"; Permissions: users-modify; Flags: uninsneveruninstall

[Files]
; 打包整个发布目录（含启动器、主程序与运行时）
Source: "..\..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "Users\*"

[Icons]
Name: "{group}\视频展台"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\卸载 视频展台"; Filename: "{uninstallexe}"
Name: "{autodesktop}\视频展台"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 视频展台"; Flags: nowait postinstall skipifsilent; Tasks: launchafter

 ; User data in Users is NEVER removed by upgrade or uninstall.

[Registry]
; 供主程序读取「安装来源」，便于诊断
Root: HKLM; Subkey: "Software\UNSA Studio\视频展台"; ValueType: string; \
    ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\UNSA Studio\视频展台"; ValueType: string; \
    ValueName: "LauncherExe"; ValueData: "{app}\{#MyAppExeName}"; Flags: uninsdeletekey
; WER configuration is per executable, not the global LocalDumps policy.
; Keep minidumps on the installation drive rather than the default AppData path.
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.exe"; ValueType: expandsz; ValueName: "DumpFolder"; ValueData: "{app}\Users\Shared\CrashDumps"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.exe"; ValueType: dword; ValueName: "DumpType"; ValueData: "1"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.exe"; ValueType: dword; ValueName: "DumpCount"; ValueData: "5"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.Launcher.exe"; ValueType: expandsz; ValueName: "DumpFolder"; ValueData: "{app}\Users\Shared\CrashDumps"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.Launcher.exe"; ValueType: dword; ValueName: "DumpType"; ValueData: "1"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\VideoPresenter.Launcher.exe"; ValueType: dword; ValueName: "DumpCount"; ValueData: "5"; Flags: uninsdeletekey

[CustomMessages]
english.SelectParent=Select a parent folder for UNSA-Studio / VDC. You may also type a complete destination.
chinesesimplified.SelectParent=请选择安装父目录，将自动补齐 UNSA-Studio / VDC；也可手动输入完整路径。

[Code]
function InstallationDestination(Parent: String): String;
var
  Name, Up: String;
begin
  Parent := RemoveBackslashUnlessRoot(Parent);
  Name := ExtractFileName(Parent);
  Up := ExtractFileDir(Parent);

  // 1) 已经以 VDC 结尾：上一级必须是 UNSA-Studio（旧名 UNSA Studio / 其他则纠正）
  if CompareText(Name, '{#AppDirName}') = 0 then
  begin
    if CompareText(ExtractFileName(Up), 'UNSA-Studio') = 0 then
      Result := Parent
    else if CompareText(ExtractFileName(Up), 'UNSA Studio') = 0 then
      Result := AddBackslash(ExtractFileDir(Up)) + 'UNSA-Studio\{#AppDirName}'
    else
      Result := AddBackslash(Parent) + 'UNSA-Studio\{#AppDirName}';
    Exit;
  end;

  // 2) 直接选了 UNSA Studio / UNSA-Studio 目录：规范成 UNSA-Studio 再追加 VDC
  if CompareText(Name, 'UNSA Studio') = 0 then
  begin
    Result := AddBackslash(Up) + 'UNSA-Studio\{#AppDirName}';
    Exit;
  end;
  if CompareText(Name, 'UNSA-Studio') = 0 then
  begin
    Result := AddBackslash(Parent) + '{#AppDirName}';
    Exit;
  end;

  // 3) 选了旧的产品目录名 vdc：回退到上一层再按规定拼
  if CompareText(Name, 'vdc') = 0 then
  begin
    if CompareText(ExtractFileName(Up), 'UNSA Studio') = 0 then
      Result := AddBackslash(ExtractFileDir(Up)) + 'UNSA-Studio\{#AppDirName}'
    else
      Result := AddBackslash(Up) + 'UNSA-Studio\{#AppDirName}';
    Exit;
  end;

  // 4) 其他任意父目录：追加 UNSA-Studio\VDC
  Result := AddBackslash(Parent) + 'UNSA-Studio\{#AppDirName}';
end;
procedure SelectInstallationParent(Sender: TObject);
var
  Parent: String;
begin
  Parent := WizardDirValue;
  if (CompareText(ExtractFileName(RemoveBackslashUnlessRoot(Parent)), '{#AppDirName}') = 0) and
     (CompareText(ExtractFileName(ExtractFileDir(RemoveBackslashUnlessRoot(Parent))), 'UNSA-Studio') = 0) then
    Parent := ExtractFileDir(ExtractFileDir(RemoveBackslashUnlessRoot(Parent)));
  if BrowseForFolder(CustomMessage('SelectParent'), Parent, False) then
    WizardForm.DirEdit.Text := InstallationDestination(Parent);
end;
function CopyTree(const Src, Dst: String): Boolean;
var
  FindRec: TFindRec;
  SrcPath, DstPath: String;
begin
  Result := True;
  if not ForceDirectories(Dst) then begin Result := False; Exit; end;
  if FindFirst(AddBackslash(Src) + '*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          SrcPath := AddBackslash(Src) + FindRec.Name;
          DstPath := AddBackslash(Dst) + FindRec.Name;
          if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then
          begin
            if not CopyTree(SrcPath, DstPath) then begin Result := False; Exit; end;
          end
          else
          begin
            if FileExists(DstPath) then DeleteFile(DstPath);
            if not FileCopy(SrcPath, DstPath, False) then begin Result := False; Exit; end;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;
function ReadPreviousInstallDir: String;
var
  S: String;
begin
  Result := '';
  if RegQueryStringValue(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{9C4B7A21-6E58-4D33-A1F7-2B8E5C90D6A4}_is1',
     'InstallLocation', S) then
    Result := RemoveBackslashUnlessRoot(S);
end;
function FindOldInstallDir: String;
var
  S: String;
begin
  Result := '';
  S := ReadPreviousInstallDir;
  if (S <> '') and (S <> ExpandConstant('{app}')) and FileExists(AddBackslash(S) + '{#MyAppExeName}') then begin Result := S; Exit; end;
  S := ExpandConstant('{autopf}\UNSA Studio\vdc');
  if FileExists(AddBackslash(S) + '{#MyAppExeName}') then begin Result := S; Exit; end;
  S := ExpandConstant('{autopf}\UNSA Studio\VDC');
  if FileExists(AddBackslash(S) + '{#MyAppExeName}') then begin Result := S; Exit; end;
  S := ExpandConstant('{autopf}\UNSA-Studio\vdc');
  if FileExists(AddBackslash(S) + '{#MyAppExeName}') then begin Result := S; Exit; end;
end;
procedure MigrateOldInstall;
var
  OldDir, NewDir: String;
begin
  OldDir := FindOldInstallDir;
  NewDir := ExpandConstant('{app}');
  if OldDir = '' then Exit;
  if CompareText(OldDir, NewDir) = 0 then Exit;
  if not DirExists(OldDir) then Exit;
  if not CopyTree(OldDir, NewDir) then
  begin
    if not WizardSilent then MsgBox('旧版本迁移失败，旧目录保留。', mbError, MB_OK);
    Exit;
  end;
  DelTree(OldDir, True, True, True);
end;
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then MigrateOldInstall;
end;
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Norm: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    Norm := InstallationDestination(WizardDirValue);
    if CompareText(Norm, WizardDirValue) <> 0 then
      WizardForm.DirEdit.Text := Norm;
  end;
end;
procedure InitializeWizard;
begin
  if InstallationDestination('D:\') <> 'D:\UNSA-Studio\VDC' then RaiseException('Installer path rule failed');
  if InstallationDestination('D:\Tools') <> 'D:\Tools\UNSA-Studio\VDC' then RaiseException('Installer path rule failed');
  if InstallationDestination('D:\UNSA-Studio') <> 'D:\UNSA-Studio\VDC' then RaiseException('Installer path rule failed');
  if InstallationDestination('D:\UNSA-Studio\VDC') <> 'D:\UNSA-Studio\VDC' then RaiseException('Installer path rule failed');
  Log('VDC installer destination rules passed');
  WizardForm.DirBrowseButton.OnClick := @SelectInstallationParent;
end;
