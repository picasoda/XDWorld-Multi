# 실행기 아이콘(app.ico) 만들기: 남색 둥근 사각형 위에 그림판 색 3x3 칸
# 크기마다 따로 그려 PNG 로 넣음 (Windows Vista 이후 ICO 형식)
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot "app.ico"
$sizes = 16, 24, 32, 48, 64, 128, 256
$colors = "#e53935", "#fb8c00", "#fdd835", "#43a047", "#ffffff", "#1e88e5", "#8e24aa", "#1e88e5", "#e53935"

function New-IconPng([int]$s) {
    $bmp = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = "AntiAlias"
    $g.Clear([Drawing.Color]::Transparent)

    $r = [math]::Max(2, $s * 0.2)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r, $r, 180, 90); $path.AddArc($s - $r - 1, 0, $r, $r, 270, 90)
    $path.AddArc($s - $r - 1, $s - $r - 1, $r, $r, 0, 90); $path.AddArc(0, $s - $r - 1, $r, $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml("#1b2a41"))), $path)

    $g.SmoothingMode = "None"
    $pad = [math]::Round($s * 0.17); $gap = [math]::Max(1, [math]::Round($s * 0.04))
    $cell = ($s - 2 * $pad - 2 * $gap) / 3
    for ($i = 0; $i -lt 9; $i++) {
        $x = $pad + ($i % 3) * ($cell + $gap); $y = $pad + [math]::Floor($i / 3) * ($cell + $gap)
        $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($colors[$i]))), [float]$x, [float]$y, [float]$cell, [float]$cell)
    }
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$images = foreach ($s in $sizes) { , (New-IconPng $s) }
$fs = [IO.File]::Create($out)
$w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $images[$i].Length
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256))   # 256 은 0 으로 기록
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()
"app.ico 만듦: {0:n0} bytes" -f (Get-Item $out).Length
