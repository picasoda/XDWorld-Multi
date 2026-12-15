"""실행기: 최신 버전 받기(깃) → 내 PC 서버 켜기 → 브라우저 열기

- 시작할 때마다 git pull 로 최신 파일을 받음 (인터넷이 없거나 실패하면 지금 파일로 그냥 실행)
- 방장·참가자 버전이 다르면 페이지의 [업데이트] 버튼이 /launcher/update 로 다시 받음
- 서버는 내 PC(127.0.0.1)에서만 열림. 그림은 서버가 아니라 방 코드(P2P)로 주고받음
"""
import os
import shutil
import subprocess
import sys
import webbrowser

import server

ROOT = os.path.abspath(os.path.dirname(__file__))
PORTS = range(8765, 8770)


def git(*args, timeout=60):
    """git 명령 실행. (성공 여부, 출력) 반환. 로그인 창 대기로 멈추지 않게 터미널 입력은 막음"""
    if not shutil.which("git"):
        return False, "git 이 설치되어 있지 않음"
    env = dict(os.environ, GIT_TERMINAL_PROMPT="0")
    try:
        r = subprocess.run(["git", "-C", ROOT, *args], capture_output=True, text=True, encoding="utf-8",
                           errors="replace", timeout=timeout, env=env)
    except subprocess.TimeoutExpired:
        return False, "시간 초과"
    out = (r.stdout + r.stderr).strip()
    return r.returncode == 0, out


def version():
    ok, out = git("rev-parse", "--short", "HEAD", timeout=10)
    return out if ok and out else "dev"


def update():
    if not os.path.isdir(os.path.join(ROOT, ".git")):
        return {"ok": False, "message": "깃 저장소가 아님 (깃에서 받은 폴더가 아님)", "version": version()}
    ok, out = git("pull", "--ff-only")
    last = out.splitlines()[-1] if out else ""
    return {"ok": ok, "message": last if not ok else ("이미 최신" if "up to date" in out.lower() or "최신" in out else "업데이트 완료"),
            "version": version()}


def main():
    print("그림판 실행기")
    print("  최신 버전 확인 중…", flush=True)
    result = update()
    print(f"  {result['message']} (버전 {result['version']})")
    if not result["ok"]:
        print("  ! 업데이트 없이 지금 파일로 실행합니다")

    server.LAUNCHER_API = {"info": lambda: {"version": version()}, "update": update}
    httpd = None
    for port in PORTS:
        try:
            httpd = server.make_server("127.0.0.1", port)
            break
        except OSError:
            continue
    if httpd is None:
        print(f"  ! 포트 {PORTS[0]}~{PORTS[-1]} 이 모두 사용 중입니다. 이미 실행 중인지 확인하세요")
        return 1

    url = f"http://localhost:{port}{server.PAGE}"
    print(f"  주소: {url}")
    print("  브라우저가 열립니다. 끄려면 이 창을 닫거나 Ctrl+C", flush=True)
    webbrowser.open(url)
    try:
        httpd.serve_forever()
    except KeyboardInterrupt:
        pass
    return 0


if __name__ == "__main__":
    sys.exit(main())
