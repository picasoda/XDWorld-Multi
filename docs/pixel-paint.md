# 지도 위 픽셀 그림판

페이지: [index.html](../index.html)

## 방식: 이미지 1장을 지면에 붙이기
- 격자와 칠한 색을 1024x1024 캔버스에 그려 사각 폴리곤 1개의 텍스처로 사용 (칸마다 폴리곤보다 빠름)
- 처음 만들기: `polygon.setTexturePlaneWithPixelData(좌표, parts, uv, RGBA, JSSize2D, true)` (`true` = 지면)
- 갱신: `Module._malloc` 한 메모리에 `Module.HEAPU8.set` → `polygon.setTextureByte(ptr, 크기, w, h, 0)` → `Module.XDRenderData()`
- 주의: `setTextureByte` 는 대각선으로 뒤집혀 보임 → `ctx.setTransform(0, -1, -1, 0, w, h)` 로 미리 뒤집어 넘김 (2.33.1)
- 갱신은 `requestAnimationFrame` 으로 한 프레임에 한 번만
- 클릭 위치: `Module.getMap().ScreenToMapPointEX(new Module.JSVector2D(x, y))`
- 색 채우기: 상하좌우로 이어진 같은 색 칸을 모두 변경

## 땅 파기 (`파기` 도구)
- 클릭한 칸을 한 단계(`DIG_STEP` 2m) 더 팜. 드래그는 안 함
- 한계: 원래 땅에서 최대 `DIG_LEVELS` 5단계(10m), 해발 `DIG_FLOOR` 0m 아래 금지 → 둘 중 얕은 쪽에서 멈춤
- 칸 하나 = `Module.getEditTerrain().createBoundary(JSVector2D 남서, JSVector2D 북동, 바닥 해발 높이, DIG_ANGLE 60)`. 높이는 깊이가 아니라 해발값
- 원래 땅 높이: 첫 파기 전에 모든 칸 가운데를 `getMap().getTerrHeight(경도, 위도)` 로 한 번에 잼 (편집 전 값). 0 이 섞이면(지형 아직 안 받음) 1초 뒤 다시
- 한 칸에 편집 1개: 다시 팔 때 `removeAtIndex(순서)` 후 새로 만듦. `getEditCount()` 가 내 목록과 다르면 `clear()` 후 전부 다시
- 색: `setEditFaceColor({ slope, bottom })` 흙색. `전체 지우기` 는 파인 것도 되돌림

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
