[CmdletBinding()]
param([switch]$Pack, [switch]$Stage)

$ErrorActionPreference = 'Stop'
$bundle = 'org.bilbop.desktranscript.sdPlugin'
$out = Join-Path $PSScriptRoot 'build'
$dest = Join-Path $out $bundle
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows .NET Framework 4.x compiler missing' }
foreach ($dir in @($out, $dest)) {
    if (Test-Path -LiteralPath $dir) {
        if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected build link' }
    } else { New-Item -ItemType Directory -Path $dir | Out-Null }
}
$tests = Join-Path $out 'Tests.exe'
$exe = Join-Path $dest 'DeskKey.exe'
$src = Join-Path $PSScriptRoot 'DeskKey.cs'
$common = @('/nologo', '/optimize+', '/warnaserror+', '/reference:System.Web.Extensions.dll')
& $csc @common '/target:exe' '/main:Tests' "/out:$tests" $src (Join-Path $PSScriptRoot 'Tests.cs')
if ($LASTEXITCODE) { throw "Test build failed ($LASTEXITCODE)" }
& $tests
if ($LASTEXITCODE) { throw "Checks failed ($LASTEXITCODE)" }
& $csc @common '/target:winexe' "/out:$exe" $src
if ($LASTEXITCODE) { throw "Plugin build failed ($LASTEXITCODE)" }
$assets = @('manifest.json', 'action.svg', 'key.svg')
foreach ($name in $assets) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot "plugin\$name") -Destination $dest }
# Elgato requires the installer icon in PNG at both densities. Render it with Windows GDI+.
Add-Type -AssemblyName System.Drawing
foreach ($size in @(256, 512)) {
    $name = if ($size -eq 256) { 'plugin.png' } else { 'plugin@2x.png' }
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(85, 229, 220), 5)
    try {
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform($size / 128, $size / 128)
        $g.Clear([Drawing.Color]::FromArgb(16, 26, 48))
        $g.DrawEllipse($pen, 10, 10, 108, 108)
        $pen.Color = [Drawing.Color]::White
        $pen.Width = 7
        $pen.StartCap = $pen.EndCap = 'Round'
        $x = 34
        foreach ($height in @(7, 18, 31, 16, 5)) {
            $g.DrawLine($pen, $x, (64 - $height), $x, (64 + $height))
            $x += 15
        }
        $bitmap.Save((Join-Path $dest $name), [Drawing.Imaging.ImageFormat]::Png)
        $assets += $name
    } finally { $pen.Dispose(); $g.Dispose(); $bitmap.Dispose() }
}
if (Compare-Object -ReferenceObject ($assets + 'DeskKey.exe') -DifferenceObject (Get-ChildItem -Force -LiteralPath $dest).Name) {
    throw 'Unexpected build contents'
}
if ($Pack) {
    # Only the packaging step needs the development CLI.
    & npm.cmd exec --yes --ignore-scripts --package=@elgato/cli@1.10.7 -- streamdeck pack $dest --output $out --no-update-check --force
    if ($LASTEXITCODE) { throw "Pack failed ($LASTEXITCODE)" }
}
if ($Stage) {
    # Add one new plugin directory. Never write profiles, restart Stream Deck or replace an installation.
    $plugins = Join-Path $env:APPDATA 'Elgato\StreamDeck\Plugins'
    $target = Join-Path $plugins $bundle
    if (-not (Test-Path -LiteralPath $plugins -PathType Container)) { throw 'Stream Deck must be installed first' }
    if (Get-Process -Name StreamDeck -ErrorAction SilentlyContinue) { throw 'Stream Deck must be closed to stage this plugin' }
    if (Test-Path -LiteralPath $target) { throw 'Plugin already present, will not overwrite it' }
    Copy-Item -LiteralPath $dest -Destination $target -Recurse
    foreach ($name in ($assets + 'DeskKey.exe')) {
        $a = (Get-FileHash -LiteralPath (Join-Path $dest $name)).Hash
        $b = (Get-FileHash -LiteralPath (Join-Path $target $name)).Hash
        if ($a -ne $b) { throw "Verification failed for $name" }
    }
    Write-Output "Staged $target for next Stream Deck launch"
}
