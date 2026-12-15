# 실행기 exe 빌드: Windows 에 기본으로 있는 C# 컴파일러(.NET Framework 4.x) 사용, 설치 필요 없음
# 결과: 저장소 맨 위의 XDWorld-Multi.exe (배포용이라 커밋함)
$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$here = $PSScriptRoot
$icon = Join-Path $here "app.ico"
if (-not (Test-Path $icon)) { & (Join-Path $here "make_icon.ps1") }
$out = Join-Path (Split-Path $here -Parent) "XDWorld-Multi.exe"

& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$out" "/win32icon:$icon" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    (Join-Path $here "Launcher.cs")
if ($LASTEXITCODE -ne 0) { throw "빌드 실패" }
"빌드 완료: {0} ({1:n0} bytes)" -f $out, (Get-Item $out).Length
