"""픽셀 그림판 멀티플레이 서버 (파이썬 기본 모듈만 사용, 설치 필요 없음)

- 프로젝트 폴더 전체를 정적 파일로 제공 (엔진 경로 그대로 사용)
- GET  /paint/events : 실시간 수신 (Server-Sent Events). 접속하면 현재 그림 전체를 먼저 보냄
- POST /paint/send   : 칠한 칸 / 전체 지우기 전송 → 서버가 순서를 정해 모두에게 전달

실행: python server.py [포트] [--share]
  --share : localhost.run 으로 인터넷 링크를 만들어 출력 (Windows 기본 ssh 사용, 설치 없음)
"""
import json
import os
import posixpath
import queue
import re
import socket
import subprocess
import sys
import threading
import time
import urllib.parse
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

ARGS = [a for a in sys.argv[1:] if not a.startswith("--")]
SHARE = "--share" in sys.argv
PORT = int(ARGS[0]) if ARGS else 8770
ROOT = os.path.abspath(os.path.dirname(__file__))
PAGE = "/index.html"
MAX_CELLS = 64 * 64
PUBLIC = ("/xdworld/", "/resource/", "/index.html")
LAUNCHER_API = None   # 실행기가 {"info": 함수, "update": 함수} 를 넣어 줌

lock = threading.Lock()
cells = {}        # 칸 번호(str) → 색
clients = []      # 접속자별 메시지 큐


def broadcast(message):
    data = json.dumps(message)
    for q in clients:
        q.put(data)


def broadcast_count():
    broadcast({"type": "count", "count": len(clients)})


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=ROOT, **kwargs)

    def log_message(self, format, *args):
        pass  # 요청마다 찍히는 로그 끄기

    def list_directory(self, path):
        self.send_error(404)  # 폴더 목록 보여주지 않기
        return None

    def end_headers(self):
        # 상대가 자기 PC(localhost)에서 연 페이지도 그림 정보를 주고받을 수 있게 허용
        if self.path.startswith("/paint/"):
            self.send_header("Access-Control-Allow-Origin", "*")
            self.send_header("Access-Control-Allow-Methods", "GET, POST, OPTIONS")
            self.send_header("Access-Control-Allow-Headers", "Content-Type")
        super().end_headers()

    def do_OPTIONS(self):
        self.send_response(204 if self.path.startswith("/paint/") else 404)
        self.end_headers()

    def do_GET(self):
        if self.path == "/":
            self.send_response(302)
            self.send_header("Location", PAGE)
            self.end_headers()
            return
        if self.path.startswith("/paint/events"):
            self.stream_events()
            return
        if self.path == "/launcher/info":
            self.launcher_call("info")
            return
        # 링크로 공개되므로 그림판에 필요한 파일만 제공
        path = posixpath.normpath(urllib.parse.unquote(self.path.split("?")[0].split("#")[0]))
        if not path.startswith(PUBLIC):
            self.send_error(404)
            return
        super().do_GET()

    def launcher_call(self, name):
        """실행기(launcher.py)가 켠 서버에서만 동작. 내 PC 브라우저에서 온 요청만 받음"""
        host = (self.headers.get("Host") or "").rsplit(":", 1)[0]
        if LAUNCHER_API is None or host not in ("localhost", "127.0.0.1"):
            self.send_error(404)
            return
        body = json.dumps(LAUNCHER_API[name](), ensure_ascii=False).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_POST(self):
        if self.path == "/launcher/update":
            self.launcher_call("update")
            return
        if self.path != "/paint/send":
            self.send_error(404)
            return
        try:
            length = int(self.headers.get("Content-Length", 0))
            message = json.loads(self.rfile.read(length))
        except (ValueError, json.JSONDecodeError):
            self.send_error(400)
            return

        with lock:
            if message.get("type") == "clear":
                cells.clear()
                broadcast({"type": "clear"})
            elif message.get("type") == "cells":
                changed = []
                for item in message.get("cells", [])[:MAX_CELLS]:
                    index, color = int(item[0]), item[1]
                    if not 0 <= index < MAX_CELLS:
                        continue
                    if color:
                        cells[str(index)] = str(color)[:9]
                    else:
                        cells.pop(str(index), None)
                    changed.append([index, cells.get(str(index))])
                if changed:
                    broadcast({"type": "cells", "cells": changed})

        self.send_response(204)
        self.end_headers()

    def stream_events(self):
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.send_header("Cache-Control", "no-cache")
        self.send_header("X-Accel-Buffering", "no")  # 중간 프록시가 모아 보내지 않게
        self.end_headers()

        q = queue.Queue()
        with lock:  # 현재 그림을 보내는 동안 새 변경이 끼어들지 않게
            q.put(json.dumps({"type": "snapshot", "cells": cells}))
            clients.append(q)
            broadcast_count()
        try:
            while True:
                try:
                    data = q.get(timeout=15)
                    self.wfile.write(("data: " + data + "\n\n").encode("utf-8"))
                except queue.Empty:
                    self.wfile.write(b": ping\n\n")  # 연결 유지
                self.wfile.flush()
        except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError, OSError):
            pass
        finally:
            with lock:
                clients.remove(q)
                broadcast_count()


def lan_addresses():
    try:
        return sorted({info[4][0] for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET)
                       if not info[4][0].startswith(("127.", "169.254."))})
    except socket.gaierror:
        return []


def print_share_links(url):
    print("\n  ★ 공유 링크 준비됨", flush=True)
    print(f"    상대 (파일 없음) : {url}{PAGE}?server=.")
    print(f"    상대 (파일 있음) : http://localhost:8765{PAGE}?server={url}")
    print("                       ↑ 상대 PC에서 실행기(start.bat) 또는 python -m http.server 8765 실행 후\n", flush=True)


def start_share():
    """ssh 로 localhost.run 에 연결해 https 링크를 받아 출력. 연결이 끊기면 새 링크로 다시 연결"""
    def run():
        while True:
            tunnel = subprocess.Popen(
                ["ssh", "-T", "-o", "StrictHostKeyChecking=accept-new", "-o", "ServerAliveInterval=30",
                 "-R", f"80:127.0.0.1:{PORT}", "nokey@localhost.run"],
                stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                text=True, encoding="utf-8", errors="replace")
            current = None
            last_warn = 0
            for line in tunnel.stdout:
                # 안내문·QR 등은 숨기고 링크와 지연 경고만 출력
                # 실제 터널 주소는 "xxx tunneled with tls termination, https://xxx" 줄에 나옴
                # 무료 주소는 중간에 바뀔 수 있으므로 바뀔 때마다 다시 출력
                match = re.search(r"tunneled.*?(https://[\w.-]+)", line)
                if match and match.group(1) != current:
                    current = match.group(1)
                    print_share_links(current)
                elif re.search(r"slowed|burst", line, re.I) and time.time() - last_warn > 60:
                    last_warn = time.time()
                    print("  ! 무료 공유 링크가 속도 제한 중 (반응이 늦을 수 있음)", flush=True)
                elif re.search(r"denied|error|refused", line, re.I):
                    print("  ! 터널 오류: " + line.strip(), flush=True)
            tunnel.wait()
            print("  ! 공유 링크 연결이 끊겨 다시 연결합니다 (링크가 바뀜)", flush=True)
            time.sleep(3)

    threading.Thread(target=run, daemon=True).start()
    print("  공유 링크 만드는 중…", flush=True)


def make_server(host, port):
    server = ThreadingHTTPServer((host, port), Handler)
    server.daemon_threads = True
    return server


if __name__ == "__main__":
    server = make_server("0.0.0.0", PORT)
    print("픽셀 그림판 멀티 서버 실행 중")
    print(f"  나 : http://localhost:{PORT}{PAGE}?server=.")
    if not SHARE:
        for ip in lan_addresses():
            print(f"  같은 망 : http://{ip}:{PORT}{PAGE}?server=.")
    if SHARE:
        start_share()
    print("종료: Ctrl+C", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
