# Builds "Fisch Macro.exe" with the C# compiler that ships with Windows.
param([string]$Work = "$env:TEMP\fisch-build")
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf = "$fw\WPF"
$out = Join-Path (Split-Path $PSScriptRoot) 'Fisch Macro.exe'
New-Item -ItemType Directory -Force $Work | Out-Null
# Windows' own text reader
$winrt = @('System.Runtime', 'System.Runtime.WindowsRuntime', 'System.Runtime.InteropServices.WindowsRuntime', 'System.Threading.Tasks' | ForEach-Object { "/r:$fw\$_.dll" }) +
    @('Foundation', 'Media', 'Graphics', 'Globalization', 'Storage' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" })
$ico = Join-Path $Work 'app.ico'
function Invoke-Csc([string]$Target, [string[]]$Extra) {
    & "$fw\csc.exe" /nologo /target:winexe /optimize /platform:x64 "/out:$Target" "/resource:$PSScriptRoot\Window.xaml,Window.xaml" `
        "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$fw\System.Xaml.dll" /r:System.Drawing.dll `
        $winrt $Extra (Get-ChildItem "$PSScriptRoot\*.cs").FullName
    if ($LASTEXITCODE) { throw "Build failed" }
}
# First pass draws the icon from the app's own artwork, second pass builds it in.
$first = Join-Path $Work 'first.exe'
Invoke-Csc $first @()
Start-Process $first -ArgumentList '--shots', "`"$Work`"" -Wait
$sizes = 16, 24, 32, 48, 64, 256
$png = $sizes | ForEach-Object { , [IO.File]::ReadAllBytes("$Work\icon$_.png") }
$w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $b = [byte]($sizes[$i] % 256)
    $w.Write($b); $w.Write($b); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png[$i].Length); $w.Write([uint32]$at)
    $at += $png[$i].Length
}
$png | ForEach-Object { $w.Write([byte[]]$_) }
$w.Close()
Invoke-Csc $out @("/win32icon:$ico", "/resource:$ico,app.ico")
"Built $out"
