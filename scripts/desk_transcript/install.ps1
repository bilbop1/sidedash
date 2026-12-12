[CmdletBinding()]
param([string]$Destination = (Join-Path $env:LOCALAPPDATA 'DeskTranscript'), [switch]$AtLogin,
      [switch]$FastLocal)
$ErrorActionPreference='Stop'
$python = (Get-Command python.exe -ErrorAction Stop).Source
$pythonw = Join-Path (Split-Path -Parent $python) 'pythonw.exe'
if (!(Test-Path -LiteralPath $pythonw)) {throw 'This Python install is missing pythonw.exe'}
if (Test-Path -LiteralPath $Destination) {
    if ((Get-Item -LiteralPath $Destination).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected link'}
    $status = Join-Path $Destination 'status.json'
    if (Test-Path -LiteralPath $status) {
        $s = Get-Content -Raw -LiteralPath $status | ConvertFrom-Json
        if ($s.state -in 'ready','buffering','copying' -and ([DateTimeOffset]::Now.ToUnixTimeSeconds()-$s.updated) -lt 10) {
            throw 'A live session is still running'
        }
    }
}
$env:OMP_NUM_THREADS='1'
$env:OPENBLAS_NUM_THREADS='1'
$env:MKL_NUM_THREADS='1'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $python -E -B -c "import numpy, av, win32clipboard, win32job, win32crypt, pyaudiowpatch, importlib.util; from desk_audio import find_model; assert importlib.util.find_spec('faster_whisper'); find_model()"
    if ($LASTEXITCODE) {throw 'Check Python dependencies or local speech model'}
} finally {Pop-Location}
$null = New-Item -Path $Destination -ItemType Directory -Force
$exe = Join-Path $Destination 'DeskTranscript.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /warnaserror+ /target:winexe /reference:System.Web.Extensions.dll "/out:$exe" (Join-Path $PSScriptRoot 'DeskTranscript.cs')
if ($LASTEXITCODE) {throw 'Launcher build failed'}
foreach ($name in 'desk_worker.py','desk_audio.py','desk_scribe.py') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $Destination
}
if ($FastLocal) {
    $null = New-Item -Path (Join-Path $Destination 'fast-local') -ItemType File -Force
}
$c = @{pythonw=$pythonw} | ConvertTo-Json -Compress
[IO.File]::WriteAllText((Join-Path $Destination 'local.json'),$c,[Text.UTF8Encoding]::new($false))
if ($AtLogin) {
    if ($Destination -ne (Join-Path $env:LOCALAPPDATA 'DeskTranscript')) { throw 'Use the default location for login startup' }
    $run='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    New-ItemProperty -Path $run -Name DeskTranscript -Value ('"' + $exe + '" resume') -PropertyType String -Force | Out-Null
}
Write-Output "Installed at $Destination. Capture starts only on explicit Start."
& $python -E -B (Join-Path $Destination 'desk_scribe.py') status
