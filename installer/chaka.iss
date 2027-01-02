#ifndef MyAppVersion
  #define MyAppVersion "0.2.1"
#endif

#ifndef MyAppUserModelId
  #define MyAppUserModelId "xyz.asumi.chaka"
#endif

#ifndef MyArch
  #define MyArch "amd64"
#endif

#ifndef MySourceDir
  #define MySourceDir "..\build\Chaka-windows-" + MyArch
#endif

#ifndef MyOutputDir
  #define MyOutputDir "..\dist"
#endif

[Setup]
AppId={{7D8E5A2C-9C64-4B73-9F6A-3E1B24C6F1A8}
AppName=Chaka
AppVersion={#MyAppVersion}
AppVerName=Chaka {#MyAppVersion}
AppPublisher=Chaka
AppPublisherURL=https://github.com/asumi39/chaka-windows
AppSupportURL=https://github.com/asumi39/chaka-windows
AppUpdatesURL=https://github.com/asumi39/chaka-windows/releases
DefaultDirName={autopf}\Chaka
DefaultGroupName=Chaka
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
MinVersion=10.0.19041
#if MyArch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
#if VER >= 0x06030000
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
#else
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif
#endif
OutputDir={#MyOutputDir}
OutputBaseFilename=Chaka-{#MyAppVersion}-windows-{#MyArch}-setup
SetupIconFile=..\assets\chaka.ico
UninstallDisplayIcon={app}\Chaka.exe
UninstallDisplayName=Chaka
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ChangesEnvironment=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "addtopath"; Description: "Add Chaka CLI (chaka-cli) to user PATH"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#MySourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Chaka"; Filename: "{app}\Chaka.exe"; AppUserModelID: "{#MyAppUserModelId}"
Name: "{autodesktop}\Chaka"; Filename: "{app}\Chaka.exe"; Tasks: desktopicon; AppUserModelID: "{#MyAppUserModelId}"

[Registry]
Root: HKCU; Subkey: "Software\Classes\chaka"; ValueType: string; ValueName: ""; ValueData: "URL:chaka Protocol"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\chaka"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\chaka\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\Chaka.exe"",0"
Root: HKCU; Subkey: "Software\Classes\chaka\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Chaka.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\asumi"; ValueType: string; ValueName: ""; ValueData: "URL:asumi Protocol"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\asumi"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\asumi\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\Chaka.exe"",0"
Root: HKCU; Subkey: "Software\Classes\asumi\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Chaka.exe"" ""%1"""

[Run]
Filename: "{app}\Chaka.exe"; Description: "{cm:LaunchProgram,Chaka}"; Flags: nowait postinstall skipifsilent

[Code]
function EscapePsSingleQuote(const S: String): String;
begin
  Result := S;
  StringChangeEx(Result, '''', '''''', True);
end;

procedure StopRunningChaka(const InstallDir: String);
var
  ExePath: String;
  Prefix: String;
  PsCmd: String;
  ResultCode: Integer;
begin
  ExePath := AddBackslash(InstallDir) + 'Chaka.exe';
  if FileExists(ExePath) then
  begin
    Exec(ExePath, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;

  Prefix := EscapePsSingleQuote(AddBackslash(InstallDir));
  PsCmd := '-NoProfile -NonInteractive -WindowStyle Hidden -Command "' +
    '$prefix = ''' + Prefix + '''; ' +
    'for ($i = 0; $i -lt 25; $i++) { ' +
      '$procs = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | ' +
      'Where-Object { ($_.Name -eq ''Chaka.exe'' -or $_.Name -eq ''chaka-daemon.exe'') -and $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) }; ' +
      'if (-not $procs) { break }; ' +
      'Start-Sleep -Milliseconds 400 ' +
    '}; ' +
    'Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | ' +
    'Where-Object { ($_.Name -eq ''Chaka.exe'' -or $_.Name -eq ''chaka-daemon.exe'') -and $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) } | ' +
    'ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }' +
    '"';
  Exec('powershell.exe', PsCmd, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningChaka(ExpandConstant('{app}'));
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningChaka(ExpandConstant('{app}'));
  Result := True;
end;

function NormalizePathEntry(const P: String): String;
begin
  Result := Trim(P);
  if Length(Result) > 0 then
    Result := RemoveBackslashUnlessRoot(Result);
end;

procedure AddDirToUserPath(const Dir: String);
var
  Paths, Remain, Entry, Target, Updated: String;
  P: Integer;
  Found: Boolean;
begin
  Target := NormalizePathEntry(Dir);
  if Target = '' then Exit;
  if not RegQueryStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', Paths) then
    Paths := '';

  Found := False;
  Updated := '';
  Remain := Paths;
  while Remain <> '' do
  begin
    P := Pos(';', Remain);
    if P > 0 then
    begin
      Entry := Copy(Remain, 1, P - 1);
      Delete(Remain, 1, P);
    end
    else
    begin
      Entry := Remain;
      Remain := '';
    end;
    if Trim(Entry) = '' then Continue;
    if CompareText(NormalizePathEntry(Entry), Target) = 0 then
      Found := True;
    if Updated <> '' then
      Updated := Updated + ';';
    Updated := Updated + Trim(Entry);
  end;

  if not Found then
  begin
    if Updated <> '' then
      Updated := Updated + ';';
    Updated := Updated + Target;
    RegWriteExpandStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', Updated);
  end;
end;

procedure RemoveDirFromUserPath(const Dir: String);
var
  Paths, Remain, Entry, Target, Updated: String;
  P: Integer;
  Changed: Boolean;
begin
  Target := NormalizePathEntry(Dir);
  if Target = '' then Exit;
  if not RegQueryStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', Paths) then
    Exit;

  Changed := False;
  Updated := '';
  Remain := Paths;
  while Remain <> '' do
  begin
    P := Pos(';', Remain);
    if P > 0 then
    begin
      Entry := Copy(Remain, 1, P - 1);
      Delete(Remain, 1, P);
    end
    else
    begin
      Entry := Remain;
      Remain := '';
    end;
    if Trim(Entry) = '' then Continue;
    if CompareText(NormalizePathEntry(Entry), Target) = 0 then
    begin
      Changed := True;
      Continue;
    end;
    if Updated <> '' then
      Updated := Updated + ';';
    Updated := Updated + Trim(Entry);
  end;

  if Changed then
    RegWriteExpandStringValue(HKEY_CURRENT_USER, 'Environment', 'Path', Updated);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('addtopath') then
  begin
    AddDirToUserPath(ExpandConstant('{app}'));
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Chaka');
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    RemoveDirFromUserPath(ExpandConstant('{app}'));
  end;
end;
