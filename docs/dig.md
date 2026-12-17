# 땅 파기

페이지: [index.html](../index.html)

## 동작
- 영역: `CENTER`(여의도공원) 가운데 `GRID` × `GRID` 칸, 한 칸 `CELL_METERS`. 영역 밖 클릭은 무시
- 도구줄 `파기` 켬: 좌클릭한 칸을 한 단계(`DIG_STEP` 2m) 더 팜. 드래그는 안 함. 끄면 `지도 이동`
- 한계: 원래 땅에서 최대 `DIG_LEVELS` 5단계(10m), 해발 `DIG_FLOOR` 0m 아래 금지 → 둘 중 얕은 쪽에서 멈춤
- `전체 되돌리기`: 파인 것 전부 원래대로 (방 전체)
- 상태: 칸마다 자리 1개, 글자 `.`(0단계)~`5`. 공유 상태의 `digPart` 구간 → [multiplayer.md](multiplayer.md)

## 엔진
- 칸 하나 = `Module.getEditTerrain().createBoundary(JSVector2D 남서, JSVector2D 북동, 바닥 해발 높이, DIG_ANGLE 60)`. 높이는 깊이가 아니라 해발값
- 원래 땅 높이: 첫 파기 전에 모든 칸 가운데를 `getMap().getTerrHeight(경도, 위도)` 로 한 번에 잼 (편집 전 값). 0 이 섞이면(지형 아직 안 받음) 1초 뒤 다시
- 한 칸에 편집 1개: 다시 팔 때 `removeAtIndex(순서)` 후 새로 만듦. `getEditCount()` 가 내 목록과 다르면 `clear()` 후 전부 다시
- 편집 뒤 높이 읽기: `getTerrHeight`·`getTerrHeightFast`·`getLonLatHeight` 모두 파인 바닥 높이를 돌려줌 → 원래 땅 높이는 편집 뒤에는 못 읽음. 처음 잰 값을 따로 기억해야 함 (2.33)
- 겹친 편집: 나중에 만든 편집이 이김. 얕은 편집을 나중에 겹치면 깊은 곳이 다시 메워짐. 바닥이 땅보다 높은 곳은 흙을 쌓음(성토) (2.33)
- 색: `setEditFaceColor({ slope, bottom })` 흙색
- 참고 샘플: 샌드박스 `analysis_terrain_edit`

## 좌클릭
- 엔진 기본값은 좌클릭 드래그 = 지도 이동 (`MML_MOVE_GRAB`)
- `파기` 켬이면 `window` 캡처 단계에서 `mousedown/mousemove/mouseup` 을 가로채 엔진에 전달하지 않음
- 우클릭(회전), 휠(확대/축소)은 가로채지 않음
- 클릭 위치: `Module.getMap().ScreenToMapPointEX(new Module.JSVector2D(x, y))`
