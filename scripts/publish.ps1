# Baut Befehlszeile (Native AOT) und Oberflaeche in einen Ordner und signiert die Programme.
#   scripts\publish.ps1                 -> dist\
#   scripts\publish.ps1 -Out C:\Pfad    -> dorthin
# Die Oberflaeche braucht die .NET-10-Desktop-Laufzeit und die WebView2-Laufzeit von Edge.
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\dist'),
    # Das Signier-Skript des Hauses; fehlt es, bleiben die Programme unsigniert und das wird gesagt.
    [string]$SignScript = (Join-Path $env:USERPROFILE '.claude\skills\sign-binary\sign.ps1')
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path

# Ein laufender Dienst haelt tirnanog.exe fest; ueberschreiben ginge schief.
$running = Get-Process tirnanog -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Out, [StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    throw "Aus $Out laeuft noch ein Dienst (Prozess $($running.Id -join ', ')). Erst beenden, dann veroeffentlichen."
}

# Native AOT sucht den Linker ueber vswhere; der liegt oft nicht im PATH.
$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (-not (Get-Command vswhere.exe -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $installer 'vswhere.exe'))) {
    $env:PATH = "$installer;$env:PATH"
}

Write-Host '== Befehlszeile (Native AOT)'
dotnet publish (Join-Path $root 'src\TirNaNog\TirNaNog.csproj') -c Release -r win-x64 -o $Out --nologo
if ($LASTEXITCODE -ne 0) { throw 'Veroeffentlichen der Befehlszeile gescheitert.' }

Write-Host '== Oberflaeche'
dotnet publish (Join-Path $root 'src\TirNaNog.App\TirNaNog.App.csproj') -c Release -r win-x64 --self-contained false -o $Out --nologo
if ($LASTEXITCODE -ne 0) { throw 'Veroeffentlichen der Oberflaeche gescheitert.' }

$programs = @('tirnanog.exe', 'TirNaNog.App.exe') | ForEach-Object { Join-Path $Out $_ }
if (Test-Path $SignScript) {
    Write-Host '== Signieren'
    foreach ($program in $programs) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File $SignScript -Exe $program
        if ($LASTEXITCODE -ne 0) { throw "Signieren gescheitert: $program" }
    }
} else {
    Write-Warning "Signier-Skript nicht gefunden ($SignScript): die Programme sind unsigniert."
}

foreach ($program in $programs) {
    Write-Host ("{0}: {1}" -f (Split-Path $program -Leaf), (Get-AuthenticodeSignature $program).Status)
}
Write-Host "== fertig: $Out"
