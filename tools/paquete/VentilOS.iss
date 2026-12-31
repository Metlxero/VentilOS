; Instalador de VentilOS, con Inno Setup 6. Antes hay que ejecutar tools/paquete/crear.sh.
; Uso: ISCC /DVersion=0.1.0 tools\paquete\VentilOS.iss
#ifndef Version
  #error Falta la version
#endif
#define Name "VentilOS"
#define Repo "https://github.com/Metlxero/VentilOS"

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

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
es.Desktop=Crear un acceso en el escritorio
en.Desktop=Create a desktop shortcut
es.Startup=Abrir junto al reloj al encender la computadora
en.Startup=Open by the clock when the computer starts
es.Open=Abrir VentilOS
en.Open=Open VentilOS
es.Found=Esta es tu computadora
en.Found=This is your computer
es.FoundSub=VentilOS la reconoció y revisó qué puede hacer en ella.
en.FoundSub=VentilOS recognized it and checked what it can do on it.
es.Control=Este modelo es compatible. Al abrir VentilOS te explicará qué cambia y te pedirá permiso antes de mover el ventilador.
en.Control=This model is supported. When you open VentilOS, it will explain what changes and ask for permission before moving the fan.
es.NeedsDriver=Este modelo es compatible, pero falta PawnIO, un componente gratuito que permite hablar con el ventilador. Al abrir VentilOS verás un botón que lleva a su página oficial.
en.NeedsDriver=This model is supported, but PawnIO is missing. It is a free component needed to talk to the fan. When you open VentilOS, a button will take you to its official page.
es.DesktopPc=En una PC de escritorio depende de la placa. Al abrir VentilOS verás qué ventiladores se pueden controlar.
en.DesktopPc=On a desktop PC it depends on the board. When you open VentilOS, you will see which fans can be controlled.
es.ReadOnly=Este modelo todavía no está en la lista de equipos compatibles. Podrás ver sus temperaturas, pero no cambiar la velocidad del ventilador.
en.ReadOnly=This model is not on the list of supported computers yet. You will be able to see its temperatures, but not change the fan speed.
es.Unknown=No se pudo reconocer el modelo. Al abrir VentilOS se intentará otra vez.
en.Unknown=The model could not be recognized. VentilOS will try again when you open it.
es.StopFailed=No se pudo detener la versión anterior. Reinicia la computadora y vuelve a intentarlo.
en.StopFailed=The previous version could not be stopped. Restart the computer and try again.
es.ServiceFailed=VentilOS se instaló, pero su servicio no arrancó. Ábrelo y pulsa Activar.
en.ServiceFailed=VentilOS was installed, but its service did not start. Open it and press Activate.

[Tasks]
Name: "desktop"; Description: "{cm:Desktop}"; Flags: unchecked
Name: "startup"; Description: "{cm:Startup}"

[InstallDelete]
; Restos de otra version. Los datos estan en la carpeta Datos y no se tocan.
Type: files; Name: "{app}\*.dll"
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
var
  Found: TOutputMsgWizardPage;
  ServiceOk: Boolean;

function RunService(Parameters: String): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{app}\VentilOS.Service.exe'), Parameters, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure InitializeWizard;
begin
  Found := CreateOutputMsgPage(wpInfoAfter, CustomMessage('Found'), CustomMessage('FoundSub'), CustomMessage('Unknown'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\VentilOS.Service.exe')) then
    if not RunService('detener') then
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
  if CurStep = ssPostInstall then
  begin
    ServiceOk := RunService('instalar');
    Recognize;
    if not ServiceOk then
      Found.MsgLabel.Caption := Found.MsgLabel.Caption + #13#10#13#10 + CustomMessage('ServiceFailed');
  end;
end;
