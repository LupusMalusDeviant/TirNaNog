# Baut Befehlszeile (Native AOT) und Oberflaeche in einen Ordner, signiert die Programme und packt den
# Ordner auf Wunsch in ein Archiv.
#   scripts\publish.ps1                 -> dist\
#   scripts\publish.ps1 -Out C:\Pfad    -> dorthin
#   scripts\publish.ps1 -Out artifacts\win-x64 -Archive artifacts\tirnanog-0.1.0-win-x64.zip
#                                       -> dazu das Archiv fuer ein Release
#   scripts\publish.ps1 -Out artifacts\win-x64 -Archive ... -PackOnly
#                                       -> nur pruefen und packen, was im Ordner liegt (etwa nachdem
#                                          scripts\sign.ps1 von Hand signiert hat)
# Das Archiv fuer ein Release entsteht so am Rechner des Nutzers, nie in einer CI: dort gibt es das Zertifikat
# nicht (docs\runbooks\signing.md).
# Die Oberflaeche braucht die .NET-10-Desktop-Laufzeit und die WebView2-Laufzeit von Edge.
# CmdletBinding: ein Parameter, den es nicht gibt, ist ein Fehler. Ohne das liefe das Skript mit den Vorgaben.
[CmdletBinding()]
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\dist'),
    # Das Signier-Skript des Hauses; fehlt es, bleiben die Programme unsigniert und das wird gesagt.
    [string]$SignScript = (Join-Path $env:USERPROFILE '.claude\skills\sign-binary\sign.ps1'),
    # Packt den fertigen Ordner ohne Debug-Dateien in dieses Archiv (.zip). Im Archiv liegt alles in einem
    # Ordner, der wie das Archiv heisst. Ein Archiv gibt es nur von signierten Programmen.
    [string]$Archive,
    # Baut und signiert nichts: prueft und packt den Ordner, wie er ist. Braucht -Archive.
    [switch]$PackOnly
)

$ErrorActionPreference = 'Stop'
# Der Fingerabdruck des Zertifikats CN=Lupus Malus Deviant (docs\runbooks\signing.md).
$Thumbprint = '6FD35F81A08EFF9409E67355906FD1B793939A2D'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if ($PackOnly -and -not $Archive) { throw '-PackOnly braucht -Archive.' }
if ($PackOnly -and -not (Test-Path $Out)) { throw "Den Ordner $Out gibt es nicht; ohne -PackOnly wird er gebaut." }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path.TrimEnd('\')
if ($Archive) {
    $Archive = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Archive)
    if ($Archive.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Das Archiv $Archive laege in dem Ordner, den es packt. Einen Ort ausserhalb von $Out nennen."
    }
}
$programs = @('tirnanog.exe', 'TirNaNog.App.exe') | ForEach-Object { Join-Path $Out $_ }

if (-not $PackOnly) {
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
}

# Was zum Programm gehoert: fehlt etwas davon, startet es nicht oder nur halb. Geprueft vor dem Signieren
# und vor dem Archiv, damit nichts Halbes ausgeliefert wird.
$needed = @('tirnanog.exe', 'TirNaNog.App.exe', 'tnn.cmd', 'e_sqlite3.dll', 'WebView2Loader.dll', 'web\terminal.html', 'clis\*.json')
$missing = @($needed | Where-Object { -not (Test-Path (Join-Path $Out $_)) })
if ($missing.Count -gt 0) { throw "Im Ordner $Out fehlt: $($missing -join ', ')" }
$version = & (Join-Path $Out 'tirnanog.exe') --version
if ($LASTEXITCODE -ne 0 -or -not $version) { throw 'tirnanog.exe startet nicht.' }
Write-Host "tirnanog.exe meldet die Fassung $version"

if (-not $PackOnly) {
    if (Test-Path $SignScript) {
        Write-Host '== Signieren'
        foreach ($program in $programs) {
            & powershell -NoProfile -ExecutionPolicy Bypass -File $SignScript -Exe $program
            if ($LASTEXITCODE -ne 0) { throw "Signieren gescheitert: $program" }
        }
    } else {
        Write-Warning "Signier-Skript nicht gefunden ($SignScript): die Programme sind unsigniert."
    }
}

foreach ($program in $programs) {
    Write-Host ("{0}: {1}" -f (Split-Path $program -Leaf), (Get-AuthenticodeSignature $program).Status)
}

if ($Archive) {
    Write-Host '== Archiv'
    # Unsigniert wird nichts ausgeliefert, und nichts ohne Zeitstempel. Selbstsigniert: auf einem Rechner,
    # der dem Zertifikat nicht vertraut, meldet Windows UnknownError; entscheidend sind Unterzeichner und Hash.
    foreach ($program in $programs) {
        $signature = Get-AuthenticodeSignature $program
        $status = $signature.Status.ToString()
        if (@('Valid', 'UnknownError') -notcontains $status -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint) {
            throw "Kein Archiv: $program traegt nicht die Signatur des Hauses (Stand $status). Erst signieren (scripts\sign.ps1)."
        }
        # Ohne Zeitstempel laeuft die Signatur mit dem Zertifikat ab; das Signier-Skript faellt darauf zurueck,
        # wenn kein Zeitstempeldienst antwortet. Fuer ein Archiv genuegt das nicht.
        if (-not $signature.TimeStamperCertificate) {
            throw "Kein Archiv: die Signatur von $program hat keinen Zeitstempel. Noch einmal signieren, wenn ein Zeitstempeldienst antwortet."
        }
    }

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Force (Split-Path $Archive -Parent) | Out-Null
    if (Test-Path $Archive) { [System.IO.File]::Delete($Archive) }
    $top = [System.IO.Path]::GetFileNameWithoutExtension($Archive)
    # Debug-Dateien (.pdb) braucht niemand zum Starten; sie sind der groesste Teil des Ordners.
    $files = @(Get-ChildItem $Out -Recurse -File | Where-Object { $_.Extension -ne '.pdb' } | Sort-Object FullName)
    $zip = [System.IO.Compression.ZipFile]::Open($Archive, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            $name = $top + '/' + $file.FullName.Substring($Out.Length + 1).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $file.FullName, $name, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $zip.Dispose()
    }
    Write-Host ("{0}: {1} Dateien, {2} Bytes" -f $Archive, $files.Count, (Get-Item $Archive).Length)
}

Write-Host "== fertig: $Out"
