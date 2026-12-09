# Signiert Windows-Dateien mit dem Code-Signing-Zertifikat CN=Lupus Malus Deviant und prüft die Signatur im selben Lauf.
#   scripts/sign.ps1 -Files artifacts/win-x64/app.exe[,weitere.dll]
# Woher das Zertifikat kommt:
#   CI:    SIGN_PFX_BASE64 + SIGN_PFX_PASSWORD (geschützte Secrets). Das PFX geht nie auf die Platte; es wird
#          nur für diesen Lauf in den Benutzer-Speicher gelegt und danach wieder entfernt.
#   lokal: Zertifikat mit Fingerabdruck 6FD35F81A08EFF9409E67355906FD1B793939A2D in Cert:\CurrentUser\My.
# In der CI wird nie unsigniert oder ohne Zeitstempel ausgeliefert: dann bricht das Skript ab.
param([Parameter(Mandatory = $true)][string[]]$Files)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$Subject = 'CN=Lupus Malus Deviant'
$Thumbprint = '6FD35F81A08EFF9409E67355906FD1B793939A2D'
$TimestampUrls = @('http://timestamp.digicert.com', 'http://timestamp.sectigo.com')
$ci = $env:CI -eq 'true'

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
$store.Open('ReadWrite')
$temporary = $null
try {
    if ($env:SIGN_PFX_BASE64) {
        if (-not $env:SIGN_PFX_PASSWORD) { throw 'SIGN_PFX_PASSWORD fehlt.' }
        $flags = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]'UserKeySet, PersistKeySet'
        $temporary = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(
            [Convert]::FromBase64String($env:SIGN_PFX_BASE64), $env:SIGN_PFX_PASSWORD, $flags)
        # Der Fingerabdruck bleibt fest: ein anderes PFX mit gleichem Namen lehnen die Clients ab, also hier schon.
        if ($temporary.Thumbprint -ne $Thumbprint) {
            throw "SIGN_PFX_BASE64 enthält Zertifikat $($temporary.Thumbprint), erwartet $Thumbprint; nichts signiert."
        }
        $store.Add($temporary)
    } elseif ($ci) {
        throw 'In der CI fehlen SIGN_PFX_BASE64 und SIGN_PFX_PASSWORD; unsigniert wird nichts ausgeliefert.'
    }

    $cert = $store.Certificates | Where-Object { $_.Thumbprint -eq $Thumbprint } | Select-Object -First 1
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
            if ($ci) { throw "Kein Zeitstempeldienst erreichbar; $file wird nicht ausgeliefert." }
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
    if ($temporary) { $store.Remove($temporary) }
    $store.Close()
}
