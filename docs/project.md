# 프로젝트 (XDWorld-Multi)

XDWorld 지도 위 멀티플레이 프로젝트. 첫 번째는 픽셀 그림판.
친구에게 배포·자동 업데이트할 목적이라 필요한 파일만 둔다.
저장소: `https://github.com/picasoda/XDWorld-Multi` (공개)

## 배포·저장소 규칙
- 그림판에 필요 없는 파일은 넣지 않는다.
- 저장소는 공개(Public). 상대는 로그인·초대 없이 받아서 업데이트함. 새 비밀 값(개인 키·토큰)은 코드에 넣지 않는다.
  - `index.html` 의 VWorld 키는 샌드박스(sandbox.egiscloud.com)에 공개된 것과 같은 키라 공개해도 됨
- 올리기(push)·저장소 만들기는 사용자 확인 후에 한다.
- 버전은 깃 커밋 번호. 커밋·push 해야 상대에게 업데이트됨.
- 받는 사람에게 설치 조건(Python, Git, 계정, 명령어 입력 등)을 늘리지 않는다. 실행기 더블클릭만으로 설치·업데이트·실행이 되어야 한다.
- 실행기 소스(`launcher/Launcher.cs`)를 고치면 `launcher/build.ps1` 로 다시 빌드해 exe 도 함께 커밋한다.

## 구조
- `XDWorld-Multi.exe` : 실행기 (기본 배포, 빌드 결과물이라 커밋함)
- `launcher/` : exe 소스 `Launcher.cs`, 빌드 `build.ps1`, 아이콘 `make_icon.ps1`·`app.ico`
- `start.bat`, `launcher.ps1` : 예비 실행기 (exe 가 막힐 때)
- `index.html` : 그림판 페이지 → [pixel-paint.md](pixel-paint.md), [multiplayer.md](multiplayer.md)
- `server.py` : 서버 방식 멀티플레이 (P2P 가 막힌 망용) → [multiplayer.md](multiplayer.md)
- `xdworld/` : XDWorld 엔진 2.33.1 (`engine/`, `worker/`)
- `resource/` : 엔진 리소스 (지구 이미지, 지도 조작 아이콘)
- `.gitattributes` : 줄바꿈 변환 끔 (`* -text`), `*.bat` 만 CRLF

## 실행기
- exe: 소스 [launcher/Launcher.cs](../launcher/Launcher.cs), 빌드 [launcher/build.ps1](../launcher/build.ps1) (Windows 기본 `csc.exe`, .NET Framework 4.x, C# 5 문법만)
  - 받는 주소: `https://github.com/picasoda/XDWorld-Multi/raw/main/XDWorld-Multi.exe`
- 실행기는 사용자가 둔 그 자리에서만 실행·업데이트됨. 복사본·바로가기를 만들지 않음
- 동작
  1. GitHub API 로 `main` 최신 커밋 확인 (`api.github.com/repos/picasoda/XDWorld-Multi/commits/main`)
  2. `.version` 과 다르면 그 커밋의 zip(`codeload.github.com`)을 받아 그림판 파일(`index.html`, `xdworld/`, `resource/`)만 데이터 폴더에 덮어쓰고 `.version` 갱신. 실패해도 받은 파일이 있으면 그대로 실행
  3. zip 안의 `XDWorld-Multi.exe` 가 다르면 실행 중인 exe 를 `.old` 로 비키고 그 자리에 새 exe → 다시 시작 (다음 실행 때 `.old` 삭제)
  4. `http://localhost:8765~8769` 중 빈 포트에 파일 서버 (`index.html`, `xdworld/`, `resource/` 만 제공)
  5. 준비되면 메인 화면으로 전환
- 데이터 폴더: 기본 `%LOCALAPPDATA%\XDWorld-Multi`. 창의 `변경` 으로 바꾸면 레지스트리 `HKCU\Software\XDWorld-Multi\InstallDir` 에 저장
- 개발 폴더(exe 옆에 `.git` 있음)에서는 그 폴더를 그대로 쓰고 덮어쓰지 않음. 버전은 현재 커밋 번호
- 화면 2개
  - 업데이트 화면: 시작할 때 나옴. 버전, 진행률, 업데이트 확인, 파일 위치. 메인의 `업데이트` 버튼으로 다시 열 수 있음
  - 메인 화면: `새 방 만들기` = `?host=1`, 내 방 목록의 `열기` = `?host=코드`, `입장` = `?join=코드`, `혼자 열기` = 주소만
- 내 방 목록: `%LOCALAPPDATA%\XDWorld-Multi\rooms.txt`. 페이지가 방장으로 방을 열 때 등록됨
- 페이지가 쓰는 주소: `/launcher/info` (버전), `POST /launcher/update` (업데이트), `POST /launcher/room?code=코드` (방 목록 등록)
- 창을 닫으면 서버가 꺼져 그림판도 멈춤 (최소화는 괜찮음)
- 시험 옵션: `--test` (창 숨김, 다시 시작 안 함), `--dir 경로` (데이터 폴더 지정, 저장 안 함)
- 서명 안 된 exe 라 처음 실행 때 Windows 보호 창이 뜰 수 있음 → `추가 정보` → `실행`
- 예비 bat: `start.bat` 이 `launcher.ps1` 을 받아 같은 동작을 함 (PowerShell 만 사용). `launcher.ps1` 은 UTF-8 BOM, `start.bat` 은 CRLF

## 실행 (개발)
- 실행기: `XDWorld-Multi.exe` 더블클릭
- 서버 방식: `python server.py` (또는 `--share`) → `http://localhost:8770/index.html?server=.`
- 혼자: `python -m http.server 8765` → `http://localhost:8765/index.html`

## 다음 할 일
1. 창 UI 정리 (어색한 부분 확인 필요)
2. 두 PC 방 코드 접속 시험
3. 접속이 안 되는 망이면 중계 서버(TURN) 또는 서버 방식 사용 결정
