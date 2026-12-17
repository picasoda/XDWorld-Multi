# 땅 파기

페이지: [index.html](../index.html)

## 동작
- 도구줄 `파기` 켬: 좌클릭한 지점에 구덩이를 팜. 영역 제한 없음. 끄면 `지도 이동`
- 구덩이 1개: 바닥 가로·세로 `DIG_RADIUS` × 2 (6m), 벽 경사 `DIG_ANGLE` 60도
- 같은 곳을 또 찍으면 그 지점의 지금 높이에서 `DIG_STEP` 2m 더 깊은 구덩이를 겹침
- 한계: 원래 땅에서 `DIG_MAX` 10m, 해발 `DIG_FLOOR` 0m → 둘 중 얕은 쪽에서 멈춤
- `전체 되돌리기`: 파인 것 전부 원래대로 (방 전체)

## 상태 (공유)
- 구덩이 1개 = 이름 `d` + id, 값 `경도:위도:바닥:원래땅` (바닥·원래땅은 해발 m, 소수 2자리)
- 원래 땅: 찍은 지점을 덮는 기존 구덩이(바닥 + 벽 범위)가 있으면 그 기록값 중 큰 값, 없으면 지금 높이
- 클릭 1번 ≈ 50바이트. 방 입장 때 구덩이 수 × 약 50바이트

## 엔진
- 구덩이 = `Module.getEditTerrain().createBoundary(JSVector2D 남서, JSVector2D 북동, 바닥 해발 높이, DIG_ANGLE)`. 높이는 깊이가 아니라 해발값
- 편집 뒤 높이 읽기: `getTerrHeight`·`getTerrHeightFast`·`getLonLatHeight` 모두 파인 높이를 돌려줌 → 원래 땅 높이는 상태에 기록해 둠 (2.33)
- 겹친 편집은 나중 편집의 높이가 덮어씀(바닥·벽 모두). 얕은 것을 나중에 적용하면 깊은 곳이 다시 메워짐 (2.33)
- 그래서 적용 순서 = 바닥 높은(얕은) 것 → 낮은(깊은) 것. 겹친 곳은 항상 더 깊은 쪽이 남음. 깊은 구덩이의 벽은 이미 파인 얕은 바닥을 다시 올리지 않음 (2.33)
- 새 구덩이가 오면 지금 순서에서 이미 맞는 앞부분은 두고, 어긋난 곳부터 끝까지 `removeAtIndex` 후 다시 만듦. `getEditCount()` 가 목록과 다르면 `clear()` 후 전부 다시
- 높은 곳(바닥이 높은 구덩이)을 새로 파면 그보다 깊은 구덩이를 전부 다시 만들어서 구덩이가 많으면 느려질 수 있음
- 색: `setEditFaceColor({ slope, bottom })` 흙색
- 참고 샘플: 샌드박스 `analysis_terrain_edit`

## 좌클릭
- 엔진 기본값은 좌클릭 드래그 = 지도 이동 (`MML_MOVE_GRAB`)
- `파기` 켬이면 `window` 캡처 단계에서 `mousedown/mousemove/mouseup` 을 가로채 엔진에 전달하지 않음
- 우클릭(회전), 휠(확대/축소)은 가로채지 않음
- 클릭 위치: `Module.getMap().ScreenToMapPointEX(new Module.JSVector2D(x, y))`
