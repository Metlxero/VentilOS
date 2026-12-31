; Instalador de VentilOS, con Inno Setup 6. Antes hay que ejecutar tools/paquete/crear.sh.
; Uso: ISCC /DVersion=0.1.0 tools\paquete\VentilOS.iss
#ifndef Version
  #error Falta la version
#endif
#define Name "VentilOS"
#define Repo "https://github.com/Metlxero/VentilOS"
; Version oficial y su huella SHA-256. Al cambiar una hay que cambiar la otra: docs/PUBLICAR.md
#define PawnUrl "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
#define PawnHash "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"

[Setup]
AppId={{6E0B2C53-9B0F-4C57-8F0E-5A7C5B1D2E41}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher={#Name}
AppPublisherURL={#Repo}
VersionInfoVersion={#Version}
DefaultDirName={autopf}\{#Name}
; Siempre en Archivos de programa: el servicio tiene privilegios y su carpeta debe estar protegida.
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
LicenseFile=..\..\LICENSE
SetupIconFile=..\..\src\VentilOS.App\Assets\VentilOS.ico
UninstallDisplayIcon={app}\VentilOS.App.exe
OutputDir=..\..\artifacts
OutputBaseFilename=VentilOS-{#Version}-instalador
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
; La aplicacion se cierra con "detener", que antes devuelve los ventiladores a automatico.
CloseApplications=no
; Dos instaladores a la vez se pisan los archivos.
SetupMutex=VentilOS.Instalador,Global\VentilOS.Instalador
; Queda en la carpeta temporal, para saber en que paso fallo.
SetupLogging=yes

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
es.Desktop=Crear un acceso en el escritorio
en.Desktop=Create a desktop shortcut
es.Startup=Abrir junto al reloj al encender la computadora
en.Startup=Open by the clock when the computer starts
es.Pawn=Instalar PawnIO, necesario para ver la temperatura del procesador y controlar el ventilador. Es gratis y se descarga de su página oficial
en.Pawn=Install PawnIO, needed to see the processor temperature and control the fan. It is free and downloaded from its official page
es.PawnGroup=Componente adicional:
en.PawnGroup=Additional component:
es.PawnFailed=No se pudo instalar PawnIO. VentilOS funciona, pero le faltarán lecturas. Al abrirlo verás un botón para instalarlo desde su página oficial.
en.PawnFailed=PawnIO could not be installed. VentilOS works, but some readings will be missing. When you open it, a button will let you install it from its official page.
es.Open=Abrir VentilOS
en.Open=Open VentilOS
es.Found=Esta es tu computadora
en.Found=This is your computer
es.FoundSub=VentilOS la reconoció y revisó qué puede hacer en ella.
en.FoundSub=VentilOS recognized it and checked what it can do on it.
es.Control=Este modelo es compatible. Al abrir VentilOS te explicará qué cambia y te pedirá permiso antes de mover el ventilador.
en.Control=This model is supported. When you open VentilOS, it will explain what changes and ask for permission before moving the fan.
es.NeedsDriver=Este modelo es compatible, pero falta PawnIO, un componente gratuito que permite hablar con el ventilador.
en.NeedsDriver=This model is supported, but PawnIO is missing. It is a free component needed to talk to the fan.
es.DesktopPc=En una PC de escritorio depende de la placa. Al abrir VentilOS verás qué ventiladores se pueden controlar.
en.DesktopPc=On a desktop PC it depends on the board. When you open VentilOS, you will see which fans can be controlled.
es.ReadOnly=Este modelo todavía no está en la lista de equipos compatibles. Podrás ver sus temperaturas, pero no cambiar la velocidad del ventilador.
en.ReadOnly=This model is not on the list of supported computers yet. You will be able to see its temperatures, but not change the fan speed.
es.Unknown=No se pudo reconocer el modelo. Al abrir VentilOS se intentará otra vez.
en.Unknown=The model could not be recognized. VentilOS will try again when you open it.
es.Already=VentilOS ya está instalado
en.Already=VentilOS is already installed
es.AlreadySub=Tienes la versión %1. Este instalador trae la %2.
en.AlreadySub=You have version %1. This installer has %2.
es.AlreadyAsk=En los dos casos se cierra VentilOS y se reemplazan todos sus archivos. ¿Qué quieres hacer?
en.AlreadyAsk=Either way, VentilOS is closed and all its files are replaced. What do you want to do?
es.Replace=Reemplazarlo y conservar mis ajustes (recomendado)
en.Replace=Replace it and keep my settings (recommended)
es.Clean=Reinstalar desde cero: borra mis ajustes y los permisos de los ventiladores
en.Clean=Reinstall from scratch: deletes my settings and fan permissions
es.StatusPawn=Instalando PawnIO. Puede tardar un par de minutos.
en.StatusPawn=Installing PawnIO. This can take a couple of minutes.
es.StatusService=Activando VentilOS…
en.StatusService=Activating VentilOS…
es.StatusMachine=Reconociendo tu computadora…
en.StatusMachine=Recognizing your computer…
es.StopFailed=La versión anterior sigue abierta y no se pudo cerrar. Reinicia la computadora y vuelve a intentarlo.
en.StopFailed=The previous version is still open and could not be closed. Restart the computer and try again.
es.ServiceFailed=VentilOS se instaló, pero su servicio no arrancó. Ábrelo y pulsa Activar.
en.ServiceFailed=VentilOS was installed, but its service did not start. Open it and press Activate.

[Tasks]
Name: "pawnio"; Description: "{cm:Pawn}"; GroupDescription: "{cm:PawnGroup}"; Check: not HasPawn
Name: "desktop"; Description: "{cm:Desktop}"; Flags: unchecked
Name: "startup"; Description: "{cm:Startup}"

[InstallDelete]
; Restos de otra version. Los datos estan en la carpeta Datos y no se tocan.
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\VentilOS.*.exe"
Type: files; Name: "{app}\ventilos.exe"
Type: filesandordirs; Name: "{app}\Servicio"

[Files]
Source: "..\..\artifacts\VentilOS\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\VentilOS.App.exe"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\VentilOS.App.exe"; Tasks: desktop

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#Name}"; ValueData: """{app}\VentilOS.App.exe"" --bandeja"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\VentilOS.App.exe"; Description: "{cm:Open}"; Flags: nowait postinstall runasoriginaluser

[UninstallRun]
Filename: "{app}\VentilOS.Service.exe"; Parameters: "quitar"; Flags: runhidden waituntilterminated; RunOnceId: "Servicio"

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Code]
type
  TShellExecuteInfo = record
    cbSize: DWORD;
    fMask: Cardinal;
    Wnd: HWND;
    lpVerb: String;
    lpFile: String;
    lpParameters: String;
    lpDirectory: String;
    nShow: Integer;
    hInstApp: THandle;
    lpIDList: DWORD;
    lpClass: String;
    hkeyClass: THandle;
    dwHotKey: DWORD;
    hMonitor: THandle;
    hProcess: THandle;
  end;
  TMsg = record
    hwnd: HWND;
    message: UINT;
    wParam: Longint;
    lParam: Longint;
    time: DWORD;
    X: Longint;
    Y: Longint;
  end;

const
  SEE_MASK_NOCLOSEPROCESS = $40;
  WAIT_TIMEOUT = $102;
  PM_REMOVE = 1;

var
  Found: TOutputMsgWizardPage;
  AlreadyPage: TInputOptionWizardPage;
  PawnPage: TDownloadWizardPage;
  ServiceOk, ServiceDisabled, PawnReady, PawnFailed, PawnRestart: Boolean;

function ShellExecuteEx(var Info: TShellExecuteInfo): BOOL; external 'ShellExecuteExW@shell32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: DWORD): DWORD; external 'WaitForSingleObject@kernel32.dll stdcall';
function GetExitCodeProcess(Handle: THandle; var Code: DWORD): BOOL; external 'GetExitCodeProcess@kernel32.dll stdcall';
function TerminateProcess(Handle: THandle; Code: UINT): BOOL; external 'TerminateProcess@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';
function PeekMessage(var Msg: TMsg; Wnd: HWND; First, Last, Remove: UINT): BOOL; external 'PeekMessageW@user32.dll stdcall';
function TranslateMessage(const Msg: TMsg): BOOL; external 'TranslateMessage@user32.dll stdcall';
function DispatchMessage(const Msg: TMsg): Longint; external 'DispatchMessageW@user32.dll stdcall';

{ Como Exec, pero con limite: ningun paso puede dejar la ventana pegada. -1: no abrio. -2: se acabo el tiempo. }
function RunLimited(FileName, Parameters: String; Seconds: Integer; KillLate: Boolean): Integer;
var
  Info: TShellExecuteInfo;
  Msg: TMsg;
  Code: DWORD;
  Slices: Integer;
begin
  Result := -1;
  Log('Paso: ' + ExtractFileName(FileName) + ' ' + Parameters);
  Info.cbSize := SizeOf(Info);
  Info.fMask := SEE_MASK_NOCLOSEPROCESS;
  Info.Wnd := 0;
  Info.lpVerb := '';
  Info.lpFile := FileName;
  Info.lpParameters := Parameters;
  Info.lpDirectory := '';
  Info.nShow := SW_HIDE;
  if not ShellExecuteEx(Info) then
    Log('No se pudo abrir')
  else if Info.hProcess <> 0 then
  begin
    Slices := Seconds * 10;
    while (WaitForSingleObject(Info.hProcess, 100) = WAIT_TIMEOUT) and (Slices > 0) do
    begin
      Slices := Slices - 1;
      while PeekMessage(Msg, 0, 0, 0, PM_REMOVE) do
      begin
        TranslateMessage(Msg);
        DispatchMessage(Msg);
      end;
    end;
    if WaitForSingleObject(Info.hProcess, 0) = WAIT_TIMEOUT then
    begin
      Result := -2;
      if KillLate then TerminateProcess(Info.hProcess, 1);
    end
    else if GetExitCodeProcess(Info.hProcess, Code) then
      Result := Code;
    CloseHandle(Info.hProcess);
  end;
  Log('Resultado: ' + IntToStr(Result));
end;

function RunService(Parameters: String): Boolean;
begin
  Result := RunLimited(ExpandConstant('{app}\VentilOS.Service.exe'), Parameters, StrToIntDef(ExpandConstant('{param:ESPERA|90}'), 90), True) = 0;
end;

function Sc(Parameters: String): Integer;
begin
  Result := RunLimited(ExpandConstant('{sys}\sc.exe'), Parameters, 40, True);
end;

{ Si "instalar" no responde, el servicio que ya estaba registrado se arranca con las ordenes de Windows. }
function StartDirectly: Boolean;
var
  Code: Integer;
begin
  Result := False;
  if Sc('config VentilOS start= auto') <> 0 then exit;
  ServiceDisabled := False;
  Code := Sc('start VentilOS');
  { 1056: ya estaba en marcha. }
  Result := (Code = 0) or (Code = 1056);
end;

{ Un programa abierto no deja escribir en sus archivos. }
function IsFree(Name: String): Boolean;
var
  Stream: TFileStream;
begin
  Result := True;
  if not FileExists(ExpandConstant('{app}\') + Name) then exit;
  try
    Stream := TFileStream.Create(ExpandConstant('{app}\') + Name, fmOpenReadWrite or fmShareExclusive);
    Stream.Free;
  except
    Result := False;
  end;
end;

{ coreclr.dll lo usan todos los programas de VentilOS. }
function WaitUntilFree(Seconds: Integer): Boolean;
var
  Slices: Integer;
begin
  Slices := Seconds * 4;
  Result := IsFree('coreclr.dll') and IsFree('VentilOS.Service.exe') and IsFree('VentilOS.App.exe');
  while not Result and (Slices > 0) do
  begin
    Sleep(250);
    Slices := Slices - 1;
    Result := IsFree('coreclr.dll') and IsFree('VentilOS.Service.exe') and IsFree('VentilOS.App.exe');
  end;
end;

{ Lo anota el servicio mientras mueve un ventilador. Con uno en manual no se cierra nada a la fuerza. }
function FanInUse: Boolean;
var
  Names: TArrayOfString;
begin
  Result := RegGetValueNames(HKLM64, 'SOFTWARE\VentilOS\EnUso', Names) and (GetArrayLength(Names) > 0);
end;

{ La version anterior puede estar colgada o a medio copiar: no basta con pedirle que se cierre. }
function CloseEverything: Boolean;
begin
  RunService('detener');
  Result := WaitUntilFree(15);
  if Result or FanInUse then exit;
  Log('Siguen abiertos: se cierran a la fuerza');
  { Si no, Windows volveria a abrir el servicio a los 5 segundos. "instalar" lo deja otra vez en automatico. }
  ServiceDisabled := True;
  Sc('config VentilOS start= disabled');
  RunLimited(ExpandConstant('{sys}\taskkill.exe'), '/F /IM VentilOS.App.exe /IM VentilOS.Service.exe /IM ventilos.exe', 15, True);
  Result := WaitUntilFree(15);
end;

function HasPawn: Boolean;
begin
  Result := RegValueExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO', 'DisplayVersion');
end;

{ Una actualizacion silenciosa no muestra la casilla: sin /PAWNIO=1 no se agrega un driver. }
function WantsPawn: Boolean;
begin
  Result := WizardIsTaskSelected('pawnio') and not HasPawn and (not WizardSilent or (ExpandConstant('{param:PAWNIO|0}') = '1'));
end;

{ Se descarga antes de instalar. Si falla o se cancela, VentilOS se instala igual. }
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or not WantsPawn then exit;
  PawnPage.Clear;
  { La huella se comprueba aqui: otro archivo se rechaza. }
  PawnPage.Add('{#PawnUrl}', 'PawnIO_setup.exe', '{#PawnHash}');
  PawnPage.Show;
  try
    try
      PawnPage.Download;
      PawnReady := True;
      PawnFailed := False;
    except
      Log('PawnIO: ' + GetExceptionMessage);
      PawnFailed := True;
    end;
  finally
    PawnPage.Hide;
  end;
end;

procedure InstallPawn;
var
  Code: Integer;
begin
  if not PawnReady then exit;
  WizardForm.StatusLabel.Caption := CustomMessage('StatusPawn');
  { No se corta a la mitad: esta instalando un controlador. Se sigue sin esperarlo. }
  Code := RunLimited(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', 180, False);
  Log('PawnIO: codigo ' + IntToStr(Code));
  PawnRestart := Code = 3010;
  PawnFailed := (Code <> 0) and not PawnRestart;
end;

{ Pase lo que pase, incluso si se cancela, el servicio no se queda deshabilitado. }
procedure DeinitializeSetup;
begin
  if ServiceDisabled then Sc('config VentilOS start= auto');
end;

function NeedRestart: Boolean;
begin
  Result := PawnRestart;
end;

function InstalledVersion: String;
begin
  if not RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6E0B2C53-9B0F-4C57-8F0E-5A7C5B1D2E41}_is1', 'DisplayVersion', Result) then
    Result := '';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = AlreadyPage.ID) and (InstalledVersion = '');
end;

{ Solo si se pidio empezar de cero. Los ventiladores ya volvieron a automatico al cerrar la version anterior. }
procedure DeleteSettings;
begin
  if AlreadyPage.SelectedValueIndex <> 1 then exit;
  Log('Se borran los ajustes');
  DelTree(ExpandConstant('{app}\Datos'), True, True, True);
  DelTree(ExpandConstant('{userappdata}\VentilOS'), True, True, True);
end;

procedure InitializeWizard;
begin
  AlreadyPage := CreateInputOptionPage(wpWelcome, CustomMessage('Already'), FmtMessage(CustomMessage('AlreadySub'), [InstalledVersion, '{#Version}']), CustomMessage('AlreadyAsk'), True, False);
  AlreadyPage.Add(CustomMessage('Replace'));
  AlreadyPage.Add(CustomMessage('Clean'));
  AlreadyPage.SelectedValueIndex := StrToIntDef(ExpandConstant('{param:LIMPIO|0}'), 0);
  PawnPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
  Found := CreateOutputMsgPage(wpInfoAfter, CustomMessage('Found'), CustomMessage('FoundSub'), CustomMessage('Unknown'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\VentilOS.Service.exe')) then
    if not CloseEverything then
      Result := CustomMessage('StopFailed');
end;

procedure Recognize;
var
  Lines: TArrayOfString;
  Path, Answer: String;
begin
  Path := ExpandConstant('{tmp}\equipo.txt');
  if not RunService('reconocer "' + Path + '"') then exit;
  if not LoadStringsFromFile(Path, Lines) or (GetArrayLength(Lines) < 2) then exit;
  case Lines[1] of
    'control': Answer := CustomMessage('Control');
    'falta-pawnio': Answer := CustomMessage('NeedsDriver');
    'escritorio': Answer := CustomMessage('DesktopPc');
  else
    Answer := CustomMessage('ReadOnly');
  end;
  Found.MsgLabel.Caption := Lines[0] + #13#10#13#10 + Answer;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then DeleteSettings;
  if CurStep = ssPostInstall then
  begin
    InstallPawn;
    WizardForm.StatusLabel.Caption := CustomMessage('StatusService');
    ServiceOk := RunService('instalar');
    if ServiceOk then ServiceDisabled := False else ServiceOk := StartDirectly;
    WizardForm.StatusLabel.Caption := CustomMessage('StatusMachine');
    Recognize;
    if PawnFailed then
      Found.MsgLabel.Caption := Found.MsgLabel.Caption + #13#10#13#10 + CustomMessage('PawnFailed');
    if not ServiceOk then
      Found.MsgLabel.Caption := Found.MsgLabel.Caption + #13#10#13#10 + CustomMessage('ServiceFailed');
  end;
end;
