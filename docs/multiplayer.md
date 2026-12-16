# 멀티플레이

## 방 코드 (기본, 서버 없음)
- 방장이 `방 만들기` → 방 코드 5글자 → 참가자가 코드 입력 후 `입장`
- 방식: WebRTC P2P + PeerJS (CDN `unpkg.com/peerjs@1.5.4`, 실패 시 jsdelivr). 중개 서버는 PeerJS 무료 공용 서버(연결할 때만 사용). 내 PC 에 서버를 켜 둘 필요 없음
- 방장 PC 가 그림 상태를 가지고, 참가자 변경을 받아 모두에게 다시 보냄 → 같은 칸을 동시에 칠해도 모두 같은 결과
- 메시지 (색은 `COLORS` 번호 0~7, 지우개는 `-`)
  - 변경: `{"c":{"2":[2000,2001],"-":[5]}}` 색별로 칸 번호를 묶음
  - 접속 시 전체 그림: `{"s":"..2.."}` 칸마다 1글자, 빈 칸은 `.` (4KB)
  - 그 밖: `{"type":"clear"}`, `{"type":"count"}`(접속자 수)
- 칠하면 내 화면에 바로 반영 → 변경이 있을 때만, 첫 변경 후 0.15초 동안 모아서 전송
- 방 ID: `xdmulti-코드`. 헷갈리는 0 O 1 I 제외. 코드가 겹치면 새 코드로 3번까지 다시 시도
- 참가자 접속 제한 15초 (`JOIN_TIMEOUT`). 방을 못 찾으면 "방을 찾을 수 없음"
- 접속 진단: 정상이면 1초 안에 붙으므로 오래 걸리면 느린 게 아니라 막힌 것
  - 상태 줄에 단계 표시: 1/3 중개 서버 연결 → 2/3 방장과 직접 연결 → 3/3 방장 응답
  - 실패·시간 초과 때 아래 상자에 단계별 걸린 시간, 연결 상태(ICE), 모은 후보 종류(`host` 내 주소 / `srflx` 바깥 주소 / `relay` 중계)와 원인 판단을 보여 줌
  - ICE 가 `failed` 면 시간 초과를 기다리지 않고 바로 알림
  - 판단: 1단계 멈춤 = 중개 서버 막힘, 2단계에서 바깥 주소(`srflx`, `relay`) 없음 = UDP 차단(중계 서버 필요), `failed` = 방화벽·NAT 차단
- 방 나가기: `나가기` 버튼, 창 닫기·새로고침 → 바로 나감 (참가자는 `bye` 를 보내 접속자 수가 즉시 줄어듦)
  - 방장이 나가면 방이 닫히고 참가자에게 "방장이 방을 닫았어요" (그림은 방장 PC 에만 있음)
  - 창이 갑자기 꺼져도 3초마다 `ping` 을 주고받아, 10초 동안 소식이 없으면 나간 것으로 처리 (`HEARTBEAT`, `DEAD_AFTER`)
- 직접 연결이 막힌 망이면 중계 서버(TURN)가 필요할 수 있음 → 그때는 서버 방식 사용

## 방 코드 (Firebase)
- `index.html` 의 `FIREBASE_URL` 에 Realtime Database 주소를 넣으면 방 만들기·입장이 Firebase 로 동작. 비어 있으면 위의 P2P
- 조건: `www.gstatic.com` (SDK), `*.firebasedatabase.app` 로 443 웹소켓이 나갈 수 있어야 함. 무료 동시 접속 100명
- 구조: `rooms/코드/meta {v}`, `rooms/코드/cells {칸번호: "색 번호"}`, `rooms/코드/users {id: true}`
- 그림이 서버에 있어서 방을 만든 사람이 나가도 방은 유지됨. 접속자는 연결이 끊기면 `onDisconnect` 로 지워짐
- 보안 규칙 (콘솔 → Realtime Database → 규칙):
```json
{
  "rules": {
    "rooms": {
      "$code": {
        ".read": "$code.length === 5",
        ".write": "$code.length === 5",
        "meta": { ".validate": "newData.hasChildren(['v'])" },
        "cells": {
          "$i": { ".validate": "$i.matches(/^[0-9]{1,4}$/) && newData.isString() && newData.val().matches(/^[0-7]$/)" }
        },
        "users": { "$u": { ".validate": "newData.val() === true" } },
        "$other": { ".validate": false }
      }
    }
  }
}
```

## 버전 확인과 업데이트
- 버전 = 깃 커밋 번호 7자리. 실행기가 `/launcher/info` 로 알려 줌 → 화면 오른쪽에 `v 번호`
- 접속할 때 서로 번호를 보내 다르면 접속 거부, 참가자 화면에 `업데이트` 버튼
- 버튼 → `POST /launcher/update` → 실행기가 최신 받기 → 자동 새로고침
- 둘 중 하나가 `dev`(실행기 없이 연 화면)이면 비교하지 않음

## 서버 방식 (P2P 가 막힌 망용)
- 서버: [server.py](../server.py) (파이썬 기본 모듈만)
- 페이지 주소에 `?server=주소` 가 있을 때만 사용. 값이 `.` 이면 이 페이지를 연 서버. 없으면 혼자 그리기 (방 만들기·입장은 가능)
- 통신: 받기 `GET /paint/events` (Server-Sent Events), 보내기 `POST /paint/send`. 메시지는 방 코드 방식과 같음
- 서버가 받은 순서대로 모두에게 다시 보냄. 서버를 끄면 그림 사라짐 (새로고침은 유지)
- `--share`: Windows 기본 `ssh` 로 localhost.run 무료 터널을 만들어 공유 링크 출력. 무료라 느리므로 상대도 같은 파일이 있으면 그림 정보만 주고받음
  - 상대: `http://localhost:8765/index.html?server=https://공유링크` (서버가 이 주소를 출력함)
- 서버는 `/paint/` 요청에 CORS 허용, 제공 파일은 `xdworld/`, `resource/`, `index.html` 만
