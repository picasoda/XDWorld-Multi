# 프로젝트 (XDWorld-Multi)

XDWorld 지도 위 멀티플레이 프로젝트. 멀티 서버(방·공유 상태·저장)는 기능과 무관하게 재사용하고, 지금 기능은 땅 파기.
친구에게 배포·자동 업데이트할 목적이라 필요한 파일만 둔다.
저장소: `https://github.com/picasoda/XDWorld-Multi` (공개)

## 배포·저장소 규칙
- 페이지에 필요 없는 파일은 넣지 않는다.
- 저장소는 공개(Public). 상대는 로그인·초대 없이 받아서 업데이트함. 새 비밀 값(개인 키·토큰)은 코드에 넣지 않는다.
  - `index.html` 의 VWorld 키는 샌드박스(sandbox.egiscloud.com)에 공개된 것과 같은 키라 공개해도 됨
- 올리기(push)는 사용자가 직접 한다. 커밋까지만 하고 올릴지 묻지 않는다. 저장소 만들기는 사용자 확인 후에 한다.
- 버전은 깃 커밋 번호. 커밋·push 해야 상대에게 업데이트됨. 메시지 형식을 바꾸면 `index.html` 의 `PROTOCOL` 을 올린다.
- 받는 사람에게 설치 조건(Python, Git, 계정, 명령어 입력 등)을 늘리지 않는다. 실행기 더블클릭만으로 설치·업데이트·실행이 되어야 한다.
- 실행기 소스(`launcher/Launcher.cs`)를 고치면 `launcher/build.ps1` 로 다시 빌드해 exe 도 함께 커밋한다.

## 구조
- `XDWorld-Multi-Setup.exe` : 설치기, `XDWorld-Multi.exe` : 실행기 (빌드 결과물이라 커밋함)
- `launcher/` : exe 소스 `Launcher.cs`, 빌드 `build.ps1`, 아이콘 `make_icon.ps1`·`app.ico`
- `start.bat`, `launcher.ps1` : 예비 실행기 (exe 가 막힐 때)
- `index.html` : 페이지 → [dig.md](dig.md), [multiplayer.md](multiplayer.md)
- `supabase.sql` : Supabase 방 저장소 (범용, 기능 추가로 다시 돌릴 필요 없음)
- `server.py` : 서버 방식 멀티플레이 (P2P 가 막힌 망용) → [multiplayer.md](multiplayer.md)
- `xdworld/` : XDWorld 엔진 2.33.1 (`engine/`, `worker/`)
- `resource/` : 엔진 리소스 (지구 이미지, 지도 조작 아이콘)
- `.gitattributes` : 줄바꿈 변환 끔 (`* -text`), `*.bat` 만 CRLF

## 실행기
- 소스 하나 [launcher/Launcher.cs](../launcher/Launcher.cs) 로 두 번 빌드 [launcher/build.ps1](../launcher/build.ps1) (Windows 기본 `csc.exe`, .NET Framework 4.x, C# 5 문법만). 설치기는 `/define:SETUP`
- 배포: 설치기 `https://github.com/picasoda/XDWorld-Multi/raw/main/XDWorld-Multi-Setup.exe`
- UI (실행기·설치기·페이지 도구줄 공통): 흰 바탕, 둥근 모서리, 주요 버튼은 파란 그라데이션, 보조는 연한 파랑, 테두리·점선(상황별) 버튼, 선 아이콘. 안내 문구 없이 단어만. exe 아이콘은 `Segoe MDL2 Assets` 글꼴, 페이지 아이콘은 인라인 SVG
- 설치기
  1. 설치 위치 (기본 `%LOCALAPPDATA%\XDWorld-Multi`, `찾아보기` 로 변경) → `설치`
  2. GitHub 최신 커밋 zip 을 받아 `index.html`, `xdworld/`, `resource/`, `XDWorld-Multi.exe` 를 설치 폴더에 넣고 `.version` 기록
  3. 바탕화면에 `XDWorld-Multi.lnk` 바로가기, 레지스트리 `HKCU\Software\XDWorld-Multi\InstallDir` 에 위치 저장 → `실행`
- 실행기 (설치 폴더 = 실행기가 있는 폴더)
  1. 창을 띄우기 전에 GitHub API 로 `main` 최신 커밋 확인 (3초 제한, 실패하면 확인 안 한 것으로 봄)
  2. `.version` 과 같으면 바로 메인 화면. 다르면 업데이트 화면에서 zip 을 받아 덮어씀 → 메인 화면. 실패하면 `재시도` / `건너뛰기`
  3. zip 안의 `XDWorld-Multi.exe` 가 다르면 실행 중인 exe 를 `.old` 로 비키고 그 자리에 새 exe → 다시 시작 (다음 실행 때 `.old` 삭제)
  4. `http://localhost:8765~8769` 중 빈 포트에 파일 서버 (`index.html`, `xdworld/`, `resource/` 만 제공)
- 첫 화면: 큰 버튼 3개 + 작은 `혼자`(주소만)
  - `새로 만들기`: 방 이름 창(30자, 비우면 안 됨) → `만들기` → `?host=1&name=이름` 으로 바로 방 만듦
  - `이어하기`: 내 세이브 목록(이름, 코드, 마지막으로 연 시간). `열기`(더블클릭) = `?host=코드` → 방장으로 열려 참여하기 목록에 나옴. `빼기` = 목록에서만 뺌 (서버의 상태는 남음)
  - `참여하기`: 방 코드 입력 창(5글자) → `입장` = `?join=코드`. 방장이 열어 둔 방만 들어가짐
- 이어하기 목록: 설치 폴더의 `rooms.txt` (한 줄 = 코드, 시간, 이름). 페이지가 방장으로 방을 열 때 등록됨
- 페이지가 쓰는 주소: `/launcher/info` (버전), `POST /launcher/room?code=코드&name=이름` (이어하기 목록 등록)
- 개발 폴더(exe 옆에 `.git` 있음)에서는 그 폴더를 그대로 쓰고 덮어쓰지 않음. 버전은 현재 커밋 번호
- 창을 닫으면 서버가 꺼져 페이지도 멈춤 (최소화는 괜찮음)
- 시험 옵션 `--test`: 설치기는 바로 설치하고 바로가기를 설치 폴더에 만듦, 실행기는 다시 시작 안 함. `--dir 경로`: 설치 폴더 지정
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
