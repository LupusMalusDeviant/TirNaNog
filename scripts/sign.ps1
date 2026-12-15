# Signiert Windows-Dateien mit dem Code-Signing-Zertifikat CN=Lupus Malus Deviant und prüft die Signatur im selben Lauf.
#   scripts/sign.ps1 -Files artifacts/win-x64/app.exe[,weitere.dll]
# Das Zertifikat mit Fingerabdruck 6FD35F81A08EFF9409E67355906FD1B793939A2D liegt in Cert:\CurrentUser\My
# auf dem Rechner des Nutzers und nur dort: das Skript nimmt es aus keiner Datei und aus keiner Variablen
# (Plan 0006, Punkt 49). In einer CI läuft es deshalb nicht; dort wird nichts signiert.
param([Parameter(Mandatory = $true)][string[]]$Files)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$Subject = 'CN=Lupus Malus Deviant'
$Thumbprint = '6FD35F81A08EFF9409E67355906FD1B793939A2D'
$TimestampUrls = @('http://timestamp.digicert.com', 'http://timestamp.sectigo.com')

function Find-SignTool {
    $onPath = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem $kits -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+(\.\d+)+$' } |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $tool) { throw 'signtool.exe nicht gefunden (Windows SDK installieren).' }
    return $tool
}

$signtool = Find-SignTool
$store = New-Object System.Security.Cryptography.X509Certificates.X509Store('My', 'CurrentUser')
$store.Open('ReadOnly')
try {
    $cert =$store.Certificates | Where-Object { $_.Thumbprint -eq $Thumbprint } | Select-Object -First 1
    if (-not $cert) { throw "Code-Signing-Zertifikat $Thumbprint ($Subject) fehlt in Cert:\CurrentUser\My." }
    if ($cert.Subject -ne $Subject) { throw "Zertifikat $Thumbprint gehört '$($cert.Subject)', erwartet '$Subject'." }

    foreach ($file in $Files) {
        if (-not (Test-Path $file)) { throw "Datei fehlt: $file" }
        $signed = $false
        foreach ($url in $TimestampUrls) {
            & $signtool sign /fd SHA256 /td SHA256 /tr $url /sha1 $Thumbprint $file | Out-Host
            if ($LASTEXITCODE -eq 0) { $signed = $true; break }
            Write-Host "Zeitstempel über $url fehlgeschlagen, versuche den nächsten Dienst."
        }
        if (-not $signed) {
            Write-Warning 'Kein Zeitstempeldienst erreichbar: signiere OHNE Zeitstempel (die Signatur läuft mit dem Zertifikat ab).'
            & $signtool sign /fd SHA256 /sha1 $Thumbprint $file | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "signtool sign fehlgeschlagen: $file" }
        }

        # Prüfung (Vertrag 0003). Selbstsigniert: auf Rechnern, die dem Zertifikat nicht vertrauen, meldet Windows
        # UnknownError (Kette endet in einer nicht vertrauten Wurzel). Entscheidend sind Unterzeichner und Hash;
        # ein veränderter Inhalt hieße HashMismatch.
        $sig = Get-AuthenticodeSignature $file
        $status = $sig.Status.ToString()
        if (@('Valid', 'UnknownError') -notcontains $status -or $sig.SignerCertificate.Thumbprint -ne $Thumbprint) {
            throw "Signaturprüfung fehlgeschlagen: $file ($status`: $($sig.StatusMessage))"
        }
        $ts = if ($sig.TimeStamperCertificate) { 'mit Zeitstempel' } else { 'OHNE Zeitstempel' }
        Write-Host "== sign: $file, signiert von $($sig.SignerCertificate.Subject), $ts, Status $status"
    }
} finally {
    $store.Close()
}
