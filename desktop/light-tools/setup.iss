#ifndef BuildVersion
  #error BuildVersion must be supplied by build-installer.ps1
#endif

[Setup]
AppId={{8B56110F-EA54-4377-AB76-662E3A33E835}
AppName=轻工具
AppVersion={#BuildVersion}
AppPublisher=gpalw
VersionInfoVersion={#NumericVersion}
VersionInfoProductTextVersion={#BuildVersion}
DefaultDirName={localappdata}\Programs\LightTools
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=no
RestartApplications=no
SetupMutex=Local\LightTools.Setup.1
UsePreviousTasks=no
UninstallDisplayIcon={app}\LightTools.exe
SetupIconFile=app.ico
OutputBaseFilename=LightTools-Setup-{#BuildVersion}
WizardStyle=modern
SolidCompression=yes

[Languages]
Name: "zh"; MessagesFile: "{#ChineseMessages}"

[Files]
Source: "bin\LightTools.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\LightCapture.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\LightAudio.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"

[Tasks]
Name: "startup"; Description: "登录 Windows 时启动轻工具"; Flags: unchecked

[Icons]
Name: "{userprograms}\轻工具"; Filename: "{app}\LightTools.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\LightTools.exe"; Description: "立即运行轻工具"; Flags: nowait postinstall skipifsilent unchecked

[Code]
const
  HostMutex = 'Local\LightTools.Singleton.1';

function OwnsStartup(const Executable: String): Boolean;
var
  Shell, Shortcut: Variant;
  Link: String;
begin
  Result := False;
  Link := ExpandConstant('{userstartup}\LightTools.lnk');
  if not FileExists(Link) then
    Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Shortcut := Shell.CreateShortcut(Link);
    Result := (CompareText(Shortcut.TargetPath, Executable) = 0) and
      (Shortcut.Arguments = '--startup');
  except
    Log('Unable to read the existing LightTools startup shortcut.');
  end;
end;

procedure InitializeWizard;
var
  Params: String;
begin
  { Prefer the live shortcut over a task choice saved by an earlier installer. }
  Params := Lowercase(GetCmdTail);
  if (Pos('/tasks=', Params) = 0) and (Pos('/mergetasks=', Params) = 0) and
    OwnsStartup(AddBackslash(WizardDirValue) + 'LightTools.exe') then
    WizardSelectTasks('startup');
end;

function StopLightTools(const Executable: String): Boolean;
var
  Attempt, ExitCode: Integer;
begin
  Result := not CheckForMutexes(HostMutex);
  if Result then
    Exit;
  if not Exec(Executable, '--quit', ExtractFileDir(Executable), SW_HIDE, ewNoWait, ExitCode) then
    Exit;
  for Attempt := 1 to 120 do
  begin
    Sleep(250);
    if not CheckForMutexes(HostMutex) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes(HostMutex) then
  begin
    ExtractTemporaryFile('LightTools.exe');
    if not StopLightTools(ExpandConstant('{tmp}\LightTools.exe')) then
      Result := '轻工具尚未退出。请等待录音保存，再从托盘退出轻工具并重试。';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Executable, Args: String;
  ExitCode: Integer;
begin
  if CurStep <> ssPostInstall then
    Exit;
  Executable := ExpandConstant('{app}\LightTools.exe');
  if WizardIsTaskSelected('startup') then
    Args := '--enable-startup'
  else if OwnsStartup(Executable) then
    Args := '--disable-startup'
  else
    Exit;
  if not Exec(Executable, Args + ' --startup', ExtractFileDir(Executable), SW_HIDE, ewWaitUntilTerminated, ExitCode) or
    (ExitCode <> 0) then
  begin
    Log('LightTools startup preference could not be applied.');
    SuppressibleMsgBox('程序已安装。登录启动设置未保存，请在轻工具的设置中重试。', mbError, MB_OK, IDOK);
  end;
end;

function PromptForDataRemoval(var RemoveData: Boolean): Boolean;
var
  Dialog: TSetupForm;
  Choice: TNewCheckBox;
  ContinueButton, CancelButton: TNewButton;
begin
  RemoveData := False;
  Result := True;
  if UninstallSilent then
    Exit;
  Dialog := CreateCustomForm(420, 115, True, True);
  try
    Dialog.Caption := '卸载轻工具';
    Dialog.Position := poScreenCenter;
    Choice := TNewCheckBox.Create(Dialog);
    Choice.Parent := Dialog;
    Choice.SetBounds(ScaleX(14), ScaleY(16), ScaleX(392), ScaleY(36));
    Choice.Caption := '同时永久删除本机截图、录音和轻工具设置';
    Choice.Checked := False;
    ContinueButton := TNewButton.Create(Dialog);
    ContinueButton.Parent := Dialog;
    ContinueButton.SetBounds(ScaleX(224), ScaleY(73), ScaleX(86), ScaleY(26));
    ContinueButton.Caption := '继续卸载';
    ContinueButton.Default := True;
    ContinueButton.ModalResult := mrOk;
    CancelButton := TNewButton.Create(Dialog);
    CancelButton.Parent := Dialog;
    CancelButton.SetBounds(ScaleX(320), ScaleY(73), ScaleX(86), ScaleY(26));
    CancelButton.Caption := '取消';
    CancelButton.Cancel := True;
    CancelButton.ModalResult := mrCancel;
    Result := Dialog.ShowModal = mrOk;
    RemoveData := Result and Choice.Checked;
  finally
    Dialog.Free;
  end;
end;

var
  RemoveUserData: Boolean;

procedure DeleteDataFolder(const Name: String);
var
  Folder: String;
begin
  Folder := ExpandConstant('{localappdata}') + '\' + Name;
  if DirExists(Folder) and not DelTree(Folder, True, True, True) then
  begin
    Log('Unable to remove the selected LightTools data directory: ' + Name);
    SuppressibleMsgBox('部分数据未删除。请确认相关文件未被占用。', mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Executable, Link: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    if not PromptForDataRemoval(RemoveUserData) then
      Abort;
    Executable := ExpandConstant('{app}\LightTools.exe');
    if not StopLightTools(Executable) then
    begin
      SuppressibleMsgBox('请等待录音保存，并从托盘退出轻工具后再卸载。', mbError, MB_OK, IDOK);
      Abort;
    end;
    if OwnsStartup(Executable) then
    begin
      Link := ExpandConstant('{userstartup}\LightTools.lnk');
      if not DeleteFile(Link) and FileExists(Link) then
      begin
        SuppressibleMsgBox('无法移除轻工具的登录启动项。请关闭占用该快捷方式的程序后重试。', mbError, MB_OK, IDOK);
        Abort;
      end;
    end;
  end
  else if (CurUninstallStep = usPostUninstall) and RemoveUserData then
  begin
    DeleteDataFolder('LightCapture');
    DeleteDataFolder('LightAudio');
    DeleteDataFolder('LightTools');
  end;
end;
