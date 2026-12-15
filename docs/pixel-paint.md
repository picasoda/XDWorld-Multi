# 지도 위 픽셀 그림판

페이지: [index.html](../index.html)

## 방식: 이미지 1장을 지면에 붙이기
- 격자와 칠한 색을 1024x1024 캔버스에 그려 사각 폴리곤 1개의 텍스처로 사용
- 처음 만들기: `polygon.setTexturePlaneWithPixelData(좌표, parts, uv, RGBA, JSSize2D, true)` (`true` = 지면)
- 갱신: `Module._malloc` 한 메모리에 `Module.HEAPU8.set` → `polygon.setTextureByte(ptr, 크기, w, h, 0)` → `Module.XDRenderData()`
- 주의: `setTextureByte` 는 대각선으로 뒤집혀 보임 → `ctx.setTransform(0, -1, -1, 0, w, h)` 로 미리 뒤집어 넘김 (2.33.1 에서 확인)
- 갱신은 `requestAnimationFrame` 으로 한 프레임에 한 번만
- 클릭 위치: `Module.getMap().ScreenToMapPointEX(new Module.JSVector2D(x, y))`
- 색 채우기: 상하좌우로 이어진 같은 색 칸을 모두 변경

## 시험 결과 (2.33.1, 드래그 중 반영 시간)
| 방식 | 결과 |
|---|---|
| 칸마다 폴리곤 (`setUnionMode`) | 약 0.1초, 1,000칸 넘으면 0.4~0.6초 이상 |
| `JSColorGrid` | 실패 (지형 붙이면 깨짐, 띄우면 전체 흰색) |
| 이미지 1장 (현재) | 약 0.05초 (1,000칸 이상에서도) |

- 얇은 폴리곤 격자선은 일부가 합쳐지거나 사라져 보였음
- 숨겨진 브라우저 창에서는 모든 방식이 약 1초로 측정됨 → 시간은 창이 보일 때 잴 것

## 좌클릭
- 엔진 기본값은 좌클릭 드래그 = 지도 이동 (`XDGetMouseState()` = `MML_MOVE_GRAB`)
- 그리기 모드에서는 `window` 캡처 단계에서 `mousedown/mousemove/mouseup` 을 가로채 엔진에 전달하지 않음
- 우클릭, 휠은 가로채지 않음

## 설정값
1. GRID: 64
2. CELL_METERS: 5
3. TEX: 1024
4. LINE: 3
5. CENTER: 여의도공원 (126.9226, 37.5255)

## 멀티플레이 (기본: 방 코드, 서버 없음)
- 방장이 `방 만들기` → 방 코드 5글자 → 참가자가 코드 입력 후 `입장`
- 방식: WebRTC P2P + PeerJS (CDN `unpkg.com/peerjs@1.5.4`, 실패 시 jsdelivr). 중개 서버는 PeerJS 무료 공용 서버(연결할 때만 사용)
- 방장 PC 가 그림 상태를 가지고 참가자 변경을 받아 모두에게 다시 보냄 (서버 방식과 같은 메시지: `snapshot`, `cells`, `clear`, `count`)
- 방 ID: `xdmulti-코드`. 헷갈리는 0 O 1 I 제외. 코드가 겹치면 새 코드로 3번까지 다시 시도
- 참가자 접속 제한 10초 (`JOIN_TIMEOUT`). 방을 못 찾으면 "방을 찾을 수 없음"
- 방장이 나가면 방이 끝남 (그림은 방장 PC 에만 있음)
- 회사망 NAT 점검 결과 구멍 뚫기 가능 구조 (아래 점검 결과). 직접 연결이 막힌 망이면 중계 서버(TURN)가 필요할 수 있음 → 그때는 아래 서버 방식 사용
- 검증 상태: 문법·실행기 요청만 확인. 두 PC 실제 접속은 사용자가 확인 (2026-12-15 시점 미확인)

### 버전 확인과 업데이트
- 버전 = 깃 커밋 번호 7자리. 실행기가 `/launcher/info` 로 알려 줌 → 화면 오른쪽에 `v 번호`
  - 배포 받은 폴더: `.version` 파일의 번호 (마지막으로 받은 커밋)
  - 개발 폴더(`.git` 있음): 현재 커밋 번호 (`git rev-parse`). push 해야 상대와 번호가 같아짐
- 접속할 때 서로 번호를 보내 다르면 접속 거부, 참가자 화면에 `업데이트` 버튼
- 버튼 → `POST /launcher/update` → 실행기가 최신 받기 → 자동 새로고침
- 둘 중 하나가 `dev`(실행기 없이 연 화면)이면 비교하지 않음

### 실행기 exe (기본 배포)
- 배포: 상대에게 `XDWorld-Multi.exe` 하나만 보내면 됨. 설치 필요 없음 (.NET Framework 4.x 는 Windows 10/11 기본)
  - 받는 주소: `https://github.com/picasoda/XDWorld-Multi/raw/main/XDWorld-Multi.exe`
- 소스: [launcher/Launcher.cs](../launcher/Launcher.cs), 빌드: [launcher/build.ps1](../launcher/build.ps1) (Windows 기본 `csc.exe`, C# 5 문법만), 아이콘: [launcher/make_icon.ps1](../launcher/make_icon.ps1) → `app.ico`
- 창 구성: 설치 위치(변경·폴더 열기), 현재/최신 버전, 업데이트 확인, 진행 표시, 그림판(방 만들기 / 코드 입력·입장 / 혼자 열기), 바탕화면 바로가기
- 동작
  1. 설치 위치: 기본 `%LOCALAPPDATA%\XDWorld-Multi`. 바꾸면 레지스트리 `HKCU\Software\XDWorld-Multi\InstallDir` 에 저장
     - exe 옆에 `.git` 이 있으면 그 폴더(개발 폴더, 덮어쓰지 않음), `.version` 이 있으면 그 폴더(설치된 exe)
  2. GitHub API 로 최신 커밋 확인 → 다르면 zip 을 받아(진행률 표시) 덮어쓰고 `.version` 갱신
  3. 다운로드 폴더 등에서 처음 실행했으면: 설치 폴더의 exe 로 넘겨주고 바탕화면 바로가기를 자동으로 만듦
  4. 실행 중인 exe 가 새 버전으로 바뀌면 `.old` 로 비켜 두고 새 exe 로 다시 시작 (다음 실행 때 `.old` 삭제)
  5. `http://localhost:8765~8769` 파일 서버 시작 → 그림판 버튼 사용 가능
- 그림판 버튼 → 브라우저 주소: `방 만들기` = `?host=1`, `입장` = `?join=코드`, `혼자 열기` = 주소만. 페이지는 버전을 받은 뒤 자동으로 방 만들기/입장
- 창을 닫으면 서버가 꺼져 그림판도 멈춤 (최소화는 괜찮음)
- 시험 옵션: `--test` (창 숨김, 넘겨주기·바로가기 안 함), `--dir 경로` (설치 위치 지정, 저장 안 함)
- 시험 (2026-12-15): 빈 폴더에 `--test` 로 1회 → 3초 만에 GitHub 에서 설치, 페이지·엔진·버전 응답 정상, exe·`.version`·폴더 밖 경로 404, 업데이트 재요청 "이미 최신 버전"
  - 아직 확인 못 함: 넘겨주기·바로가기·exe 자기 교체 (GitHub 에 exe 가 올라간 뒤 실제 실행으로 확인)
- 서명 안 된 exe 라 처음 실행 때 Windows 보호 창이 뜰 수 있음 → `추가 정보` → `실행`
- 서버(내 PC)를 따로 켜 둘 필요 없음: 방 코드 연결은 PeerJS 공용 중개 서버 + P2P. 방장의 그림판 창(과 실행기)만 열려 있으면 됨

### 실행기 bat (예비: exe 가 회사 정책 등으로 막힐 때)
- Windows 기본 PowerShell 만 사용, 설치 필요 없음
- 배포: 상대에게 `start.bat` 파일 하나만 보내면 됨
- `start.bat` 더블클릭
  1. 옆에 프로그램 파일이 없으면(바탕화면 등) `XDWorld-Multi` 폴더를 만들어 그 안에 설치
  2. `launcher.ps1` 이 없으면 GitHub raw 에서 받음
  3. [launcher.ps1](../launcher.ps1) 실행
- `launcher.ps1`
  1. GitHub API 로 `main` 최신 커밋 번호 확인 (`api.github.com/repos/picasoda/XDWorld-Multi/commits/main`)
  2. `.version` 과 다르면 그 커밋의 zip(약 17MB, `codeload.github.com`)을 받아 폴더에 덮어쓰고 `.version` 갱신
  3. 실패해도 이미 받은 파일이 있으면 그대로 실행. 처음인데 실패하면 안내 후 종료
  4. `HttpListener` 로 `http://localhost:8765~8769` 중 빈 포트에 파일 서버 → 브라우저 열기
  - 개발 폴더(`.git` 있음)에서는 덮어쓰지 않음 (작업 중 파일 보호)
  - 제공 파일: `index.html`, `xdworld/`, `resource/` 만. 그 밖은 404
  - 실행기 자신도 업데이트로 덮어써짐 → 다음 실행부터 새 실행기
  - PowerShell 5.1 이 한글을 읽도록 `launcher.ps1` 은 UTF-8 BOM 으로 저장
  - `start.bat` 은 CRLF. 업데이트로 자신이 덮어써져도 안전하도록 마지막 실행 부분을 괄호 블록으로 묶음
- 시험 (2026-12-15): 빈 폴더에서 1회 → 3초 만에 GitHub 에서 받고 서버 켜짐, 페이지·엔진(wasm)·버전 응답 정상, 폴더 밖 경로 404, 업데이트 재요청 "이미 최신"
- 인터넷 브라우저로 받은 `start.bat` 은 처음 실행 때 Windows 보호 창이 뜰 수 있음 → `추가 정보` → `실행`
- 서버는 파일 제공용. 그림은 서버가 아니라 방 코드(P2P)로 주고받음

## 멀티플레이 (서버 방식, P2P 가 막힌 망용)
- 페이지 주소에 `?server=주소` 가 있을 때만 서버 사용. 값이 `.` 이면 이 페이지를 연 서버 (예: `http://localhost:8770/index.html?server=.`)
서버: [server.py](../server.py) (파이썬 기본 모듈만, 설치 없음)
- 추천 실행: `python server.py --share` → "★ 공유 링크" 가 출력되면 그 주소를 상대에게 전달
  - Windows 기본 `ssh` 로 localhost.run 무료 터널 사용 (가입·설치 없음, https 링크)
  - 링크는 실행할 때마다 바뀌고, 무료 주소는 실행 중에도 바뀔 수 있음 → 바뀔 때마다 새 "★ 공유 링크" 출력. 항상 마지막 링크 사용
  - 터널 원문은 `[터널]` 줄로 출력 (문제 확인용)
  - 터널 대상은 `127.0.0.1` 로 지정 (`localhost` 는 IPv6 로 갈 수 있는데 서버는 IPv4 만 받음)
  - 첫 시도 (2026-12-15): 링크는 나왔지만 접속 시 "No tunnel here" → 위 두 가지 수정
  - 이 PC의 이더넷이 "공용" 네트워크라 같은 망 IP 접속은 상대 화면에서 로딩만 계속됨 (2026-12-15 확인) → 공유 링크 사용
- 같은 망 실행: `python server.py` (기본 포트 8770, `0.0.0.0`) → `http://내PC의IP:8770/index.html?server=.`
- 공개 범위: `xdworld/`(엔진), `resource/`, `index.html` 만 제공. 그 밖의 파일·폴더 목록은 404
- 통신: 받기 `GET /paint/events` (Server-Sent Events), 보내기 `POST /paint/send`
- 메시지: `snapshot`(접속 시 전체 그림), `cells`([[칸번호, 색|null]...]), `clear`, `count`(접속자 수)
- 칠하면 내 화면에 바로 반영 → 0.05초마다 모아서 전송
- 서버가 받은 순서대로 내 것 포함 모두에게 다시 보냄 → 같은 칸을 동시에 칠해도 모두 같은 결과
- 서버를 끄면 그림 사라짐 (메모리에만 보관). 새로고침은 그림 유지
- 주소에 `?server=` 가 없으면 혼자 그리기 (방 만들기·입장은 가능)

### 그림 정보만 주고받기 (상대도 같은 파일이 있을 때, 추천)
- 무료 터널은 엔진 파일 12MB 때문에 금방 느려짐 (localhost.run: 짧은 버스트 후 요청마다 수십 초~1분 지연, 2026-12-15 확인)
- 상대는 자기 PC 파일로 페이지를 열고, 그림 정보만 내 서버와 주고받음 → 한 번에 수십 바이트
- 페이지 주소 뒤에 `?server=서버주소` 를 붙이면 그 서버로 접속 (`NET_SERVER`)
- 서버는 `/paint/` 요청에 CORS 허용 (`Access-Control-Allow-Origin: *`, OPTIONS 응답)
- 상대: 프로젝트 폴더 받기 → `python -m http.server 8765` → `http://localhost:8765/index.html?server=https://xxxx.lhr.life`

### 혼자 미리 시험하기 (상대 역할까지 내 PC에서)
1. 서버: `python server.py --share`
2. 정적 서버: `python -m http.server 8765`
3. 탭 A (나): `http://localhost:8770/index.html?server=.`
4. 탭 B (상대 역할): 터미널의 `상대 (파일 있음)` 주소를 그대로 복사 (실제 터널 주소가 들어 있음)
5. 확인: 탭 B 툴바에 "접속 N명 (원격 서버)", A에서 칠한 칸이 B에 뜨고 반대도 됨, B 반응 속도
- 탭 B 에 "서버 연결 실패" 가 뜨면 `?server=` 주소가 틀린 것 (첫 시도 때 예시 `xxxx` 를 그대로 넣어 실패, 2026-12-15)
- "접속 N명" 은 이 서버에 붙은 모든 탭 수 (예전에 열어 둔 탭도 포함)

### 터미널 출력
- 터널 안내문·QR 은 숨김. 출력: 공유 링크 2종(파일 없음/있음), 속도 제한 경고(1분에 한 번), 오류, 재연결
- 원격 서버로 보낼 때는 0.2초마다 묶어 전송 (무료 터널은 요청 수가 많으면 느려짐), 같은 서버면 0.05초
- 탭 B 는 실제로 인터넷 터널을 거치므로 상대 환경과 같음

### 회사망 점검 결과 (이 PC, 2026-12-15)
- 망: 192.168.50.0/24, 게이트웨이 .1, 이더넷 "공용" 프로필
- PC 간 격리 없음: 이 PC → 다른 PC 445 포트 연결됨 (4대 확인)
- 이 PC 보안: Windows Defender 만, 회사 방화벽 정책 없음, python 수신 허용(공용, 모든 주소), 차단 규칙 0
- 바깥 연결: 스팀 웹 443, peerjs.com 443 연결됨
- NAT: STUN 서버 3곳 모두 같은 바깥 포트 → 구멍 뚫기 가능, WebRTC P2P 가능성 높음
- 원인: 상대는 와이파이 (유선과 다른 망) → IP 직접 접속 불가. 방 코드 방식(WebRTC P2P) 으로 해결 예정

### 같은 망 IP 로 접속 안 될 때 (안 되면 `--share` 사용)
- 첫 실행 때 Windows 방화벽 창이 뜨면 "개인 네트워크" 허용
- 같은 와이파이인지, 주소의 IP 가 맞는지 확인 (`ipconfig`)
- 지도는 안 뜨고 격자만 보이면: VWorld 키가 그 IP 주소를 허용하지 않는 것일 수 있음

## 주의
- 정적 서버로 열면 새로고침 시 그림이 사라짐 (저장 기능 없음)

## 실행
- 배포용: `start.bat` (설치 없이 최신 받기 + 서버 + 브라우저)
- 서버 방식: `python server.py` (또는 `--share`) → `http://localhost:8770/index.html?server=.`
- 혼자: `python -m http.server 8765` → `http://localhost:8765/index.html`
