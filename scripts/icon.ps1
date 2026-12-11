# Erzeugt das Programmsymbol der Oberflaeche aus seiner SVG-Vorlage.
#   scripts\icon.ps1        -> src\TirNaNog.App\tirnanog.ico aus src\TirNaNog.App\tirnanog.svg
# Edge zeichnet die Vorlage ohne Fenster in jeder Groesse einzeln (kein Herunterrechnen aus einem grossen
# Bild); daraus entsteht eine .ico mit 16 bis 256 Pixel. Noetig nur, wenn sich die Vorlage aendert: die
# .ico ist eingecheckt, der Bau braucht dieses Skript nicht.
param(
    [string]$Svg = (Join-Path $PSScriptRoot '..\src\TirNaNog.App\tirnanog.svg'),
    [string]$Out = (Join-Path $PSScriptRoot '..\src\TirNaNog.App\tirnanog.ico'),
    # Zum Ansehen: legt die einzelnen Groessen zusaetzlich als PNG in diesen Ordner.
    [string]$Frames = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 256, 64, 48, 40, 32, 24, 20, 16
$edge = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'),
    (Join-Path $env:ProgramFiles 'Microsoft\Edge\Application\msedge.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Edge nicht gefunden; es zeichnet die Vorlage.' }

$work = Join-Path ([IO.Path]::GetTempPath()) ('tirnanog-icon-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $work | Out-Null
try {
    # Alle Groessen nebeneinander auf durchsichtigem Grund, jede an einer bekannten Stelle.
    $source = [IO.File]::ReadAllText((Resolve-Path $Svg).Path)
    $data = 'data:image/svg+xml;base64,' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($source))
    $left = 0
    $places = @{}
    $images = foreach ($size in $sizes) {
        $places[$size] = $left
        '<img src="{0}" width="{1}" height="{1}" style="position:absolute;left:{2}px;top:0" alt="">' -f $data, $size, $left
        $left += $size + 8
    }
    $page = Join-Path $work 'bogen.html'
    $html = '<!DOCTYPE html><html><head><meta charset="utf-8"><style>html,body{margin:0;background:transparent}</style></head><body>' +
        ($images -join '') + '</body></html>'
    [IO.File]::WriteAllText($page, $html, (New-Object Text.UTF8Encoding($false)))

    $shot = Join-Path $work 'bogen.png'
    $arguments = @(
        '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1',
        '--default-background-color=00000000', "--user-data-dir=$(Join-Path $work 'profil')",
        "--window-size=$left,256", "--screenshot=$shot", ('file:///' + ($page -replace '\\', '/'))
    )
    $process = Start-Process -FilePath $edge -ArgumentList $arguments -PassThru -Wait
    if ($process.ExitCode -ne 0 -or -not (Test-Path $shot)) { throw "Edge hat kein Bild geliefert (Exit $($process.ExitCode))." }

    $sheet = New-Object System.Drawing.Bitmap($shot)
    try {
        if ($sheet.GetPixel(0, 0).A -ne 0) { throw 'Der Grund des Bildes ist nicht durchsichtig; die Ecken der Kachel waeren gefuellt.' }

        $entries = New-Object System.Collections.Generic.List[object]
        foreach ($size in $sizes) {
            $area = New-Object System.Drawing.Rectangle($places[$size], 0, $size, $size)
            $frame = $sheet.Clone($area, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            try {
                if ($Frames) {
                    New-Item -ItemType Directory -Force $Frames | Out-Null
                    $frame.Save((Join-Path $Frames "icon-$size.png"), [System.Drawing.Imaging.ImageFormat]::Png)
                }

                $stream = New-Object IO.MemoryStream
                if ($size -ge 256) {
                    # Ab 256 Pixel steht das Bild als PNG in der Datei.
                    $frame.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
                }
                else {
                    # Darunter als unkomprimiertes Bild mit Maske: das liest jedes Programm.
                    $writer = New-Object IO.BinaryWriter($stream)
                    $maskRow = [int]([Math]::Floor(($size + 31) / 32) * 4)
                    $writer.Write([int]40); $writer.Write([int]$size); $writer.Write([int]($size * 2))
                    $writer.Write([int16]1); $writer.Write([int16]32); $writer.Write([int]0)
                    $writer.Write([int]($size * $size * 4 + $maskRow * $size))
                    $writer.Write([int]0); $writer.Write([int]0); $writer.Write([int]0); $writer.Write([int]0)
                    for ($y = $size - 1; $y -ge 0; $y--) {
                        for ($x = 0; $x -lt $size; $x++) {
                            $pixel = $frame.GetPixel($x, $y)
                            $writer.Write([byte]$pixel.B); $writer.Write([byte]$pixel.G)
                            $writer.Write([byte]$pixel.R); $writer.Write([byte]$pixel.A)
                        }
                    }
                    for ($y = $size - 1; $y -ge 0; $y--) {
                        $row = New-Object byte[] $maskRow
                        for ($x = 0; $x -lt $size; $x++) {
                            if ($frame.GetPixel($x, $y).A -eq 0) {
                                $row[[int][Math]::Floor($x / 8)] = $row[[int][Math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8))
                            }
                        }
                        $writer.Write($row)
                    }
                    $writer.Flush()
                }
                $entries.Add(@{ Size = $size; Bytes = $stream.ToArray() })
            }
            finally { $frame.Dispose() }
        }
    }
    finally { $sheet.Dispose() }

    $file = New-Object IO.MemoryStream
    $ico = New-Object IO.BinaryWriter($file)
    $ico.Write([int16]0); $ico.Write([int16]1); $ico.Write([int16]$entries.Count)
    $offset = 6 + 16 * $entries.Count
    foreach ($entry in $entries) {
        $edgeLength = if ($entry.Size -ge 256) { 0 } else { $entry.Size }
        $ico.Write([byte]$edgeLength); $ico.Write([byte]$edgeLength); $ico.Write([byte]0); $ico.Write([byte]0)
        $ico.Write([int16]1); $ico.Write([int16]32); $ico.Write([int]$entry.Bytes.Length); $ico.Write([int]$offset)
        $offset += $entry.Bytes.Length
    }
    foreach ($entry in $entries) { $ico.Write([byte[]]$entry.Bytes) }
    $ico.Flush()
    $target = [IO.Path]::GetFullPath($Out)
    [IO.File]::WriteAllBytes($target, $file.ToArray())
    Write-Host ("{0}: {1} Groessen ({2}), {3} Bytes" -f $target, $entries.Count, ($sizes -join ', '), $file.Length)
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
