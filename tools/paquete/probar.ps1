# Instala, usa y quita el programa de verdad. Pensado para una máquina desechable de GitHub Actions.
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Solo en GitHub Actions: instala y quita VentilOS en este equipo.' }

function Check($condition, $what) {
  if (-not $condition) { throw "Falló: $what" }
  Write-Host "Bien: $what"
}

function Install([switch]$Pawn, [switch]$Clean, [int]$Wait) {
  $setup = Get-Item artifacts\*-instalador.exe
  $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/TASKS=startup,pawnio', "/LOG=$env:RUNNER_TEMP\instalar.log")
  if ($Pawn) { $arguments += '/PAWNIO=1' }
  if ($Clean) { $arguments += '/LIMPIO=1' }
  if ($Wait) { $arguments += "/ESPERA=$Wait" }
  $process = Start-Process $setup -ArgumentList $arguments -PassThru
  # Sin -Wait: esperaría también a VentilOS, que el instalador deja abierto.
  $null = $process.Handle
  if (-not $process.WaitForExit(180000)) { Get-Content "$env:RUNNER_TEMP\instalar.log" -Tail 60; throw 'El instalador no terminó en 3 minutos' }
  if ($process.ExitCode -ne 0) { Get-Content "$env:RUNNER_TEMP\instalar.log" -Tail 60 }
  Check ($process.ExitCode -eq 0) 'el instalador termina'
}

$app = "$env:ProgramFiles\VentilOS"
$pawn = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO'
try {
  # Una actualización silenciosa trae la casilla marcada, pero no debe agregar un driver sin que nadie lo vea.
  Install
  Check (-not (Test-Path $pawn)) 'sin pedirlo no se instala PawnIO'
  Install -Pawn
  Get-Content "$env:RUNNER_TEMP\instalar.log" | Where-Object { $_ -match 'PawnIO' } | Select-Object -Last 8
  Check (Test-Path $pawn) 'PawnIO se descarga y se instala'
  Write-Host "PawnIO $((Get-ItemProperty $pawn).DisplayVersion)"
  Check ((Get-Service VentilOS).Status -eq 'Running') 'el servicio está en marcha'
  Check ((Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run).VentilOS -like '*--bandeja') 'el inicio con Windows queda activado'

  & "$app\ventilos.exe" equipo
  Check ($LASTEXITCODE -eq 0) 'el servicio informa el equipo'
  Check ((& "$app\ventilos.exe" equipo) -contains 'PawnIO: sí') 'el servicio reconoce PawnIO'
  $state = & "$app\ventilos.exe" estado --json | ConvertFrom-Json
  Check ($LASTEXITCODE -eq 0 -and $null -ne $state.sensors) 'el servicio informa el estado'
  & "$app\ventilos.exe" perfil maximo
  Check ($LASTEXITCODE -eq 3) 'sin permiso no se cambia nada'

  & "$app\VentilOS.Service.exe" reconocer "$env:RUNNER_TEMP\equipo.txt"
  Get-Content "$env:RUNNER_TEMP\equipo.txt"
  Check ((Get-Content "$env:RUNNER_TEMP\equipo.txt").Count -eq 2) 'el instalador reconoce el equipo'

  # Un usuario sin privilegios no debe poder cambiar el servicio ni sus datos.
  $rights = (Get-Acl $app).Access | Where-Object { $_.IdentityReference -match 'Users|Everyone|Authenticated' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }
  Check (-not $rights) 'la carpeta está protegida'

  # La abre el propio instalador al terminar.
  Start-Sleep 12
  $window = Get-Process VentilOS.App -ErrorAction SilentlyContinue | Select-Object -First 1
  Check ($null -ne $window) 'el instalador abre la aplicación y sigue abierta'
  $null = $window.Handle
  Check ($window.Responding -and $window.MainWindowTitle -eq 'VentilOS') 'la ventana se muestra y responde'
  $service = Get-Process VentilOS.Service | Sort-Object StartTime | Select-Object -First 1
  $cpu = $service.CPU; Start-Sleep 20; $service.Refresh()
  Write-Host ("Servicio: {0:N1} % de un núcleo, {1:N0} MB. Aplicación: {2:N0} MB." -f (($service.CPU - $cpu) / 20 * 100), ($service.PrivateMemorySize64 / 1MB), ($window.PrivateMemorySize64 / 1MB))

  # Un cierre de golpe del servicio: Windows lo vuelve a abrir.
  Stop-Process -Id $service.Id -Force
  Start-Sleep 15
  Check ((Get-Service VentilOS).Status -eq 'Running') 'el servicio se recupera de un cierre inesperado'

  # Reinstalar encima, con la aplicación abierta y otra copia que se quedó colgada con los archivos ocupados.
  $stuck = Start-Process "$app\VentilOS.Service.exe" -PassThru -WindowStyle Hidden
  $null = $stuck.Handle
  Start-Sleep 4
  Check (-not $stuck.HasExited) 'hay una copia ocupando los archivos'
  (Get-Item "$app\LICENSE.txt").LastWriteTime = '2001-01-01'
  $marks = "$app\Datos\marca.txt", "$env:APPDATA\VentilOS\marca.txt"
  $marks | ForEach-Object { $null = New-Item $_ -Force }
  $null = New-Item "$app\Vieja.dll"
  Install
  Get-Content "$env:RUNNER_TEMP\instalar.log" | Where-Object { $_ -match 'Paso:|Resultado:|Siguen' }
  $stuck.Refresh()
  Check ($stuck.HasExited) 'el instalador cierra la copia colgada'
  Check ((Get-Item "$app\LICENSE.txt").LastWriteTime.Year -gt 2001 -and -not (Test-Path "$app\Vieja.dll")) 'los archivos se reemplazan todos'
  Check (-not ($marks | Where-Object { -not (Test-Path $_) })) 'reemplazar conserva los ajustes'
  Check ((Get-CimInstance Win32_Service -Filter "Name='VentilOS'").StartMode -eq 'Auto') 'el servicio vuelve a arrancar con Windows'
  $window.Refresh()
  Check ($window.HasExited) 'la actualización cierra la aplicación'
  Check ((Get-Service VentilOS).Status -eq 'Running') 'el servicio sigue tras actualizar'

  # El programa del servicio se congela, como pasó en una laptop real: no debe quedar deshabilitado.
  $freeze = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\VentilOS.Service.exe'
  Stop-Service VentilOS
  $null = & sc.exe config VentilOS start= disabled
  $null = New-Item $freeze -Force
  Set-ItemProperty $freeze Debugger "$env:SystemRoot\System32\cmd.exe /k rem"
  try { Install -Wait 8 } finally { Remove-Item $freeze }
  Get-Content "$env:RUNNER_TEMP\instalar.log" | Where-Object { $_ -match 'Paso:|Resultado:|Siguen' }
  Check ((Get-CimInstance Win32_Service -Filter "Name='VentilOS'").StartMode -eq 'Auto') 'un servicio congelado no queda deshabilitado'

  Install -Clean
  Check (-not ($marks | Where-Object { Test-Path $_ })) 'reinstalar desde cero borra los ajustes'
  Check ((Get-Service VentilOS).Status -eq 'Running') 'el servicio sigue tras reinstalar desde cero'

  # Justo después de instalar: la aplicación todavía está arrancando y aun así debe cerrarse.
  $process = Start-Process "$app\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait -PassThru
  Check ($process.ExitCode -eq 0) 'el desinstalador termina'
  Start-Sleep 5
  Check (-not (Get-Service VentilOS -ErrorAction SilentlyContinue)) 'no queda el servicio'
  Check (-not (Get-Process VentilOS* -ErrorAction SilentlyContinue)) 'no queda ningún proceso'
  Check (-not (Test-Path $app)) 'no queda la carpeta'
  Check (Test-Path $pawn) 'PawnIO se conserva: otros programas pueden usarlo'
  Check (-not (Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -ErrorAction SilentlyContinue).VentilOS) 'no queda el inicio automático'
}
catch {
  Write-Host '--- Procesos y servicio'
  Get-Process VentilOS* -ErrorAction SilentlyContinue | Format-Table Id, Name, StartTime
  sc.exe query VentilOS
  Write-Host '--- Registro de eventos'
  Get-WinEvent -LogName Application -MaxEvents 40 | Where-Object { $_.Message -match 'VentilOS' } | Select-Object -First 8 | ForEach-Object { $_.TimeCreated; $_.Message }
  if (Test-Path $app) { Get-ChildItem $app -Recurse | Select-Object -First 20 FullName }
  throw
}
