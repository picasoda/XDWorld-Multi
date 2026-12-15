# XDWorld-Multi 실행기 (Windows 기본 PowerShell 만 사용, 설치 필요 없음)
# 1. GitHub 에서 최신 버전 확인 → 바뀌었으면 zip 으로 받아 덮어쓰기
# 2. 내 PC(localhost) 에 파일 서버 켜기
# 3. 브라우저 열기
# 개발 폴더(.git 이 있는 곳)에서는 자동 덮어쓰기를 하지 않음 (작업 중인 파일 보호)
param([switch]$NoBrowser)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"          # 진행 표시줄이 있으면 다운로드가 매우 느려짐
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Repo = "picasoda/XDWorld-Multi"
$Branch = "main"
$AppDir = $PSScriptRoot
$VersionFile = Join-Path $AppDir ".version"
$Ports = 8765..8769
$Public = @("/index.html", "/xdworld/", "/resource/")
$Mime = @{
    ".html" = "text/html; charset=utf-8"; ".js" = "application/javascript; charset=utf-8"
    ".wasm" = "application/wasm"; ".png" = "image/png"; ".jpg" = "image/jpeg"
    ".json" = "application/json"; ".bin" = "application/octet-stream"
}

function Test-DevFolder { Test-Path (Join-Path $AppDir ".git") }

function Get-AppVersion {
    if (Test-DevFolder) {
        try { $v = (& git -C $AppDir rev-parse --short=7 HEAD 2>$null); if ($v) { return $v.Trim() } } catch {}
        return "dev"
    }
    if (Test-Path $VersionFile) { return (Get-Content $VersionFile -Raw).Trim().Substring(0, 7) }
    return "dev"
}

# 최신 버전 받기. 결과: @{ ok; message; version }
function Update-App {
    if (Test-DevFolder) {
        return @{ ok = $false; message = "개발 폴더라 자동 업데이트 안 함 (git pull 사용)"; version = (Get-AppVersion) }
    }
    try {
        $latest = (Invoke-RestMethod -UseBasicParsing -TimeoutSec 15 `
            -Uri "https://api.github.com/repos/$Repo/commits/$Branch").sha
    } catch {
        return @{ ok = $false; message = "최신 버전 확인 실패 (인터넷 연결 확인)"; version = (Get-AppVersion) }
    }
    $current = if (Test-Path $VersionFile) { (Get-Content $VersionFile -Raw).Trim() } else { "" }
    if ($current -eq $latest) {
        return @{ ok = $true; message = "이미 최신"; version = (Get-AppVersion) }
    }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ("xdworld-multi-" + [Guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Path $temp | Out-Null
        $zip = Join-Path $temp "app.zip"
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 300 -OutFile $zip `
            -Uri "https://codeload.github.com/$Repo/zip/$latest"
        Expand-Archive -Path $zip -DestinationPath (Join-Path $temp "x") -Force
        $root = Get-ChildItem (Join-Path $temp "x") -Directory | Select-Object -First 1
        Copy-Item -Path (Join-Path $root.FullName "*") -Destination $AppDir -Recurse -Force
        Set-Content -Path $VersionFile -Value $latest -Encoding ASCII
        return @{ ok = $true; message = "업데이트 완료"; version = (Get-AppVersion) }
    } catch {
        return @{ ok = $false; message = "업데이트 실패: " + $_.Exception.Message; version = (Get-AppVersion) }
    } finally {
        Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Send-Bytes($ctx, [int]$status, [string]$type, [byte[]]$bytes) {
    $res = $ctx.Response
    $res.StatusCode = $status
    $res.ContentType = $type
    $res.Headers["Cache-Control"] = "no-cache"
    $res.ContentLength64 = $bytes.Length
    $res.OutputStream.Write($bytes, 0, $bytes.Length)
    $res.Close()
}

function Send-Json($ctx, $obj) {
    Send-Bytes $ctx 200 "application/json; charset=utf-8" ([Text.Encoding]::UTF8.GetBytes(($obj | ConvertTo-Json -Compress)))
}

function Send-NotFound($ctx) { Send-Bytes $ctx 404 "text/plain" ([Text.Encoding]::ASCII.GetBytes("Not Found")) }

function Invoke-Request($ctx) {
    $path = [Uri]::UnescapeDataString($ctx.Request.Url.AbsolutePath)
    if ($path -eq "/") { $ctx.Response.Redirect("/index.html"); $ctx.Response.Close(); return }
    if ($path -eq "/launcher/info") { Send-Json $ctx @{ version = (Get-AppVersion) }; return }
    if ($path -eq "/launcher/update" -and $ctx.Request.HttpMethod -eq "POST") { Send-Json $ctx (Update-App); return }

    # 그림판에 필요한 파일만, 폴더 밖으로 나가는 경로는 거부
    $allowed = $false
    foreach ($p in $Public) { if ($path.StartsWith($p)) { $allowed = $true } }
    $file = [IO.Path]::GetFullPath((Join-Path $AppDir ($path.TrimStart("/") -replace "/", "\")))
    if (-not $allowed -or -not $file.StartsWith($AppDir + "\") -or -not (Test-Path $file -PathType Leaf)) {
        Send-NotFound $ctx; return
    }
    $type = $Mime[[IO.Path]::GetExtension($file).ToLower()]
    if (-not $type) { $type = "application/octet-stream" }
    Send-Bytes $ctx 200 $type ([IO.File]::ReadAllBytes($file))
}

# ---------- 시작 ----------
Write-Host "XDWorld-Multi 실행기"
Write-Host "  최신 버전 확인 중..."
$result = Update-App
Write-Host ("  {0} (버전 {1})" -f $result.message, $result.version)
if (-not (Test-Path (Join-Path $AppDir "index.html"))) {
    Write-Host "  ! 프로그램 파일을 받지 못했습니다. 인터넷 연결을 확인하고 다시 실행하세요."
    exit 1
}

$listener = $null
foreach ($port in $Ports) {
    $l = New-Object Net.HttpListener
    $l.Prefixes.Add("http://localhost:$port/")
    try { $l.Start(); $listener = $l; break } catch { $l.Close() }
}
if (-not $listener) {
    Write-Host "  ! 포트 8765~8769 가 모두 사용 중입니다. 이미 실행 중인 창이 있는지 확인하세요."
    exit 1
}

$url = "http://localhost:$port/index.html"
Write-Host "  주소: $url"
Write-Host "  끄려면 이 창을 닫으세요."
if (-not $NoBrowser) { Start-Process $url }

while ($listener.IsListening) {
    $task = $listener.GetContextAsync()
    while (-not $task.AsyncWaitHandle.WaitOne(500)) { }   # 0.5초마다 깨어나서 Ctrl+C 로도 끌 수 있게
    $ctx = $task.Result
    try { Invoke-Request $ctx } catch { try { $ctx.Response.Abort() } catch {} }
}
