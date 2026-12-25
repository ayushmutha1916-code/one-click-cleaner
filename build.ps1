# Builds OneClickCleaner.exe with the C# compiler that ships with Windows. Nothing to install.
#   build.ps1            build the app
#   build.ps1 -Test      build, then run the tests in a throwaway folder
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$build = Join-Path $here 'build'
New-Item -ItemType Directory -Force $build | Out-Null

# Icon: a white broom on a teal tile, drawn here so there is no binary source to lose.
$ico = Join-Path $build 'app.ico'
if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $pngs = foreach ($s in 16, 32, 48, 256) {
        $bmp = New-Object Drawing.Bitmap $s, $s
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform($s / 256, $s / 256)
        $tile = New-Object Drawing.Drawing2D.GraphicsPath
        $tile.AddArc(8, 8, 90, 90, 180, 90); $tile.AddArc(158, 8, 90, 90, 270, 90)
        $tile.AddArc(158, 158, 90, 90, 0, 90); $tile.AddArc(8, 158, 90, 90, 90, 90); $tile.CloseFigure()
        $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0, 122, 108))), $tile)
        $g.TranslateTransform(128, 128); $g.RotateTransform(35); $g.TranslateTransform(-128, -128)
        $pen = New-Object Drawing.Pen ([Drawing.Color]::White), 18
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLine($pen, 128, 36, 128, 130)
        $g.FillPolygon([Drawing.Brushes]::White, [Drawing.PointF[]]@(
            (New-Object Drawing.PointF 96, 132), (New-Object Drawing.PointF 160, 132),
            (New-Object Drawing.PointF 186, 216), (New-Object Drawing.PointF 70, 216)))
        $g.Dispose()
        $ms = New-Object IO.MemoryStream
        $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
        , @($s, $ms.ToArray())
    }
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
    $offset = 6 + 16 * $pngs.Count
    foreach ($p in $pngs) {
        $dim = [byte]($p[0] % 256)
        $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p[1].Length); $w.Write([uint32]$offset)
        $offset += $p[1].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p[1]) }
    $w.Close()
}

$common = '/nologo', '/optimize+', '/warn:4', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', '/r:System.Management.dll'
& $csc $common /target:winexe "/out:$here\OneClickCleaner.exe" "/win32icon:$ico" "/win32manifest:$here\src\app.manifest" `
    "$here\src\App.cs" "$here\src\Cleaner.cs" "$here\src\Browser.cs"
if ($LASTEXITCODE) { throw 'App build failed' }

if ($Test) {
    & $csc $common /target:exe /main:Tests "/out:$build\Tests.exe" "/win32manifest:$here\src\app.manifest" `
        "$here\src\Tests.cs" "$here\src\App.cs" "$here\src\Cleaner.cs" "$here\src\Browser.cs"
    if ($LASTEXITCODE) { throw 'Test build failed' }
    $work = Join-Path $build ('work-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    & "$build\Tests.exe" $work "$build\dialog.png"
    $code = $LASTEXITCODE
    cmd /c rmdir /s /q "$work"   # removes the test links without following them
    exit $code
}
