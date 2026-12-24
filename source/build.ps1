# Builds "All Sheba Video Downloader Setup.exe" and the zip to share, with the C# compiler that ships with Windows.
# -Tools is a folder with ffmpeg.exe, ffprobe.exe, deno.exe and yt-dlp-<version>\ ; an installed copy of the app has one.
param(
    [string]$Tools = "$env:LOCALAPPDATA\AllShebaVideoDownloader\bin",
    [string]$Work = "$env:TEMP\AllShebaVideoDownloader-build"
)
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$root = Split-Path $src
$Tools = (Get-Item $Tools).FullName.TrimEnd('\')
New-Item -ItemType Directory -Force $Work | Out-Null

# Draw the icon: white download arrow on a blue tile, stored as a PNG inside an .ico
Add-Type -AssemblyName System.Drawing, System.IO.Compression, System.IO.Compression.FileSystem
$bmp = New-Object Drawing.Bitmap 256, 256
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$path = New-Object Drawing.Drawing2D.GraphicsPath
$path.AddArc(8, 8, 90, 90, 180, 90); $path.AddArc(158, 8, 90, 90, 270, 90)
$path.AddArc(158, 158, 90, 90, 0, 90); $path.AddArc(8, 158, 90, 90, 90, 90); $path.CloseFigure()
$g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(24, 95, 165))), $path)
$w = [Drawing.Brushes]::White
$g.FillRectangle($w, 112, 52, 32, 76)
$g.FillPolygon($w, [Drawing.Point[]]@((New-Object Drawing.Point 72, 118), (New-Object Drawing.Point 184, 118), (New-Object Drawing.Point 128, 174)))
$g.FillRectangle($w, 68, 188, 120, 18)
$g.Dispose()
$ms = New-Object IO.MemoryStream
$bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()
$ico = Join-Path $src 'app.ico'
$bw = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
$bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
$bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$png.Length); $bw.Write([uint32]22)
$bw.Write($png); $bw.Close()

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', "/win32icon:$ico", "/win32manifest:$src\app.manifest",
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', '/r:Microsoft.CSharp.dll',
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'

function New-Zip($path, $files, $level) {
    if (Test-Path $path) { Remove-Item $path }
    $zip = [IO.Compression.ZipFile]::Open($path, 'Create')
    try { foreach ($n in $files.Keys) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $files[$n], $n, $level) } }
    finally { $zip.Dispose() }
}

# 1. the app itself
& $csc @common "/out:$Work\app.exe" "$src\VideoDownloader.cs"
if ($LASTEXITCODE) { throw 'App build failed' }

# 2. the helper tools, with yt-dlp's "ready" mark last so an interrupted unpack is never used
$yt = Get-ChildItem $Tools -Directory -Filter 'yt-dlp-*' | Where-Object { Test-Path "$($_.FullName)\ready" } | Sort-Object Name | Select-Object -Last 1
$list = [ordered]@{}
foreach ($n in 'ffmpeg.exe', 'ffprobe.exe', 'deno.exe') { $list[$n] = "$Tools\$n" }
Get-ChildItem $yt.FullName -Recurse -File | Where-Object { $_.Name -ne 'ready' } | ForEach-Object {
    $list[$_.FullName.Substring($Tools.Length + 1).Replace('\', '/')] = $_.FullName
}
$list["$($yt.Name)/ready"] = "$($yt.FullName)\ready"
$pack = "$Work\tools-$($yt.Name).zip"      # kept, because packing these is the slow part
if (-not (Test-Path $pack)) { New-Zip "$pack.part" $list 'Optimal'; Move-Item "$pack.part" $pack }

# 3. Setup.exe carries both, 4. and the zip carries Setup.exe
$setup = "$root\All Sheba Video Downloader Setup.exe"
& $csc @common "/out:$setup" "/resource:$Work\app.exe,app.exe" "/resource:$pack,tools.zip" "$src\Setup.cs"
if ($LASTEXITCODE) { throw 'Setup build failed' }
New-Zip "$root\All Sheba Video Downloader Setup.zip" ([ordered]@{
    'All Sheba Video Downloader Setup.exe' = $setup
    'Install korar niyom.txt'         = "$src\Install korar niyom.txt"
}) 'NoCompression'
Get-Item "$Work\app.exe", $pack, $setup, "$root\All Sheba Video Downloader Setup.zip" | Select-Object Name, Length
