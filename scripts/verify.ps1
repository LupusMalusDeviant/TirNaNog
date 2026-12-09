# Der Pruefbefehl von TirNaNog: lokal und in der CI derselbe (Vertrag 0003).
# Laeuft in Windows PowerShell 5.1 und in pwsh.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

function Step([string]$name, [scriptblock]$cmd) {
    Write-Host "== $name"
    & $cmd
    if ($LASTEXITCODE -ne 0) { Write-Host "== verify: ROT ($name, Exit $LASTEXITCODE)"; exit $LASTEXITCODE }
}

# Meldet die Testzahlen in einer Zeile, die brokkr verify liest. Summiert ueber alle Zusammenfassungen:
# Microsoft.Testing.Platform (mehrzeilig), sonst dotnet test mit Terminal-Logger, sonst VSTest je Projekt.
# Farbcodes (ESC [ ... m), die dotnet test in der CI auch in eine Pipe schreibt, fallen vor dem Zaehlen weg.
function Count($lines) {
    $n = @{ m = @(0, 0, 0, 0); t = @(0, 0, 0, 0); v = @(0, 0, 0, 0) }
    $seen = @{}
    $at = @{ total = 0; succeeded = 1; failed = 2; skipped = 3 }
    $in = $false
    $csi = [string][char]27 + '\[[0-9;?]*[A-Za-z]'
    foreach ($line in $lines) {
        $l = [string]$line -replace $csi, ''
        if ($l -cmatch 'Test run summary:') { $in = $true }
        elseif ($in -and $l -cmatch '^\s*(total|succeeded|failed|skipped): (\d+)\s*$') { $n.m[$at[$Matches[1]]] += [int]$Matches[2]; $seen.m = $true }
        elseif ($in -and $l -cmatch '^\s*duration:') { $in = $false }
        elseif ($l -cmatch 'Test summary: total: (\d+)[;,] failed: (\d+)[;,].*?succeeded: (\d+).*?skipped: (\d+)') {
            $n.t[0] += [int]$Matches[1]; $n.t[1] += [int]$Matches[3]; $n.t[2] += [int]$Matches[2]; $n.t[3] += [int]$Matches[4]; $seen.t = $true
        }
        elseif ($l -cmatch 'Failed: +(\d+), Passed: +(\d+), Skipped: +(\d+), Total: +(\d+)') {
            $n.v[0] += [int]$Matches[4]; $n.v[1] += [int]$Matches[2]; $n.v[2] += [int]$Matches[1]; $n.v[3] += [int]$Matches[3]; $seen.v = $true
        }
    }
    foreach ($k in 'm', 't', 'v') {
        if ($seen[$k]) { Write-Host ('== tests: total={0} passed={1} failed={2} skipped={3}' -f $n[$k]); return }
    }
}

# Ignoriert das Repo bin/ und obj/ nicht (uebernommene Repos), geht die Bauausgabe in einen Wegwerfordner:
# der Arbeitsbaum bleibt nach dem Prueflauf sauber. Exit 1 von check-ignore heisst: nicht ignoriert.
$out = $null
if (Get-Command git -ErrorAction SilentlyContinue) {
    $open = $false
    foreach ($probe in 'bin/x', 'obj/x') {
        $ErrorActionPreference = 'Continue'
        git check-ignore -q $probe 2>$null
        $ErrorActionPreference = 'Stop'
        if ($LASTEXITCODE -eq 1) { $open = $true }
    }
    if ($open) {
        $out = Join-Path ([IO.Path]::GetTempPath()) ('verify-' + [guid]::NewGuid().ToString('N'))
        $env:ArtifactsPath = $out
    }
}
try {
    Step 'format' { dotnet format TirNaNog.slnx --verify-no-changes }
    Step 'build'  { dotnet build TirNaNog.slnx -c Release --nologo }
    # Die Zusammenfassung von dotnet test ist lokalisiert; gezaehlt wird die englische.
    $env:DOTNET_CLI_UI_LANGUAGE = 'en'
    Step 'test'   { dotnet test --solution TirNaNog.slnx -c Release --no-build | Tee-Object -Variable lines | Out-Host; Count $lines }
    Write-Host '== verify: gruen'
}
finally { if ($out -and (Test-Path $out)) { Remove-Item -Recurse -Force $out } }
