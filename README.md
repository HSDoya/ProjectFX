# ProjectFX

섬을 하나씩 해금해 나가는 2D 농사·생존 게임.

| | |
|---|---|
| Unity | **6000.1.17f1** (Unity 6.1) |
| 렌더 | URP 17.1.0 / 2D Renderer |
| 입력 | Input System 1.14.0 (구식 `Input.GetKey`는 신규 코드에서 쓰지 않는다) |
| 카메라 | Cinemachine 3.1.2 (`using Unity.Cinemachine`) |
| 씬 | `Assets/Scenes/Main.unity`, `Assets/Scenes/player house 1.unity` (둘 다 빌드 목록에 있음) |

---

## 처음 받았을 때

1. `Assets/Scenes/Main.unity`를 연다. **게임 시작점은 여기 하나뿐이다.**
2. UI가 비어 보이면 `Tools > 게임 UI 전체 생성(Main)`을 누른다. UI는 씬에 손으로 만든 게 아니라 **에디터 스크립트가 생성한다**. 아래 [UI는 코드가 만든다](#ui는-코드가-만든다) 참고.
3. `Tools > 데이터 점검`으로 에셋이 비어 있지 않은지 확인한다.
4. 저장한다 (`Ctrl+S`). 생성된 UI는 씬을 저장해야 남는다.

> ⚠️ **브랜치가 `main` 하나뿐이고 세 명이 전부 main에 직접 커밋한다.** 작업 시작 전에 `git pull`부터 하고, 폴더를 옮기거나 이름을 바꿀 일이 생기면 먼저 팀에 알린다.

---

## 폴더 지도 — 코드

전부 `Assets/script/` 아래에 있다. **루트에는 파일을 두지 않는다.** 폴더 하나 = 기능 하나.

| 폴더 | 무엇이 들었나 |
|---|---|
| [`Core/`](Assets/script/Core/) | 어디서나 쓰는 공용 조각. `GameLog`(로그 창구), `IDamageable`(피격 인터페이스), `SpriteFlash`, `PlaceholderSprite` |
| [`Player/`](Assets/script/Player/) | 플레이어 전부. `PlayerMove`(이동·공격·설치·클릭 처리의 중심, 가장 큰 파일), `PlayerStats`(스탯 합산), `PlayerHUD`, `StatPanelUI`, `PlayerQuickSlot`, `ItemPickup` |
| [`ItemSystem/`](Assets/script/ItemSystem/) | 아이템·인벤토리·장비. `Inventory`(싱글톤), `ItemData`(SO), `ItemDatabaseSO`, `PlaceableFurniture`(설치 가능 가구 정의), 드래그·슬롯 UI |
| [`Building/`](Assets/script/Building/) | 야외 설치와 건설. `PlacementValidator`(**"여기 놓을 수 있나"의 단일 주인**), `BuildingSite`(재료 투입·완공), `BuildingSiteUI` |
| [`Interior/`](Assets/script/Interior/) | 집 내부 씬 전용. `InternalCode`(실내 상호작용·실내 건축). *담당: tangent0426* |
| [`Farming/`](Assets/script/Farming/) | 농사와 자원. `landtiles`(밭 갈기·심기·성장·수확), `CropData`(SO), `ObjectSpawner`(나무·돌 배치), `TreeHealth`/`StoneHealth`, `WeatherManager`, `TreeOcclusion` |
| [`Map/`](Assets/script/Map/) | 세계 생성과 섬 해금. `MapGenerator`(지형 생성·`IsGroundAt`), `MapUnlockManager`(구역 상태·구매·상륙 지점), `MapPanelUI`(지도 탭), `SeaBackdrop`(끊김 없는 바다 배경판) |
| [`Navigation/`](Assets/script/Navigation/) | 길 안내. `NavigationTarget`(목표를 **하나만** 들고 있는 주인), `NavigationArrow`(화면 테두리 화살표, 스스로 생성됨) |
| [`Boat/`](Assets/script/Boat/) | `BoatController`. 탑승·조종·카메라 인계(줌/댐핑) |
| [`Skill/`](Assets/script/Skill/) | 스킬 트리. `SkillData`(SO), `SkillTreeManager`(해금·보너스 합산), `SkillEffects`(**스탯이 아닌 효과를 모아두는 창구**), `SkillNode` |
| [`Crafting/`](Assets/script/Crafting/) | 제작. `CraftingManager`, `RecipeData`(SO), 레시피·재료 UI |
| [`Enemy/`](Assets/script/Enemy/) | 적과 동물. `EnemyBaseAI`, `AnimalSpawner`, `EnemyDataSO`, `DropTable` |
| [`Fishing/`](Assets/script/Fishing/) | 낚시. `Tile_Fishing`(낚시터 타일), `FishGame`(미니게임) |
| [`Save/`](Assets/script/Save/) | 저장·불러오기. `SaveManager`(**정적 클래스 — 씬에 오브젝트가 없는 게 정상이다**), `SaveData`, `PlacedObjects`, `SaveDiff` |
| [`UI/`](Assets/script/UI/) | `MenuWindow`. 탭 전환 창의 주인. "창이 열려 있는가"의 답은 여기만 안다 |
| [`Dev/`](Assets/script/Dev/) | `DevCheatPanel`. 화면 좌하단 치트 버튼. `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`라 릴리즈 빌드엔 없다 |
| [`Editor/`](Assets/script/Editor/) | **여러 기능이 같이 쓰는** 에디터 도구만. `CsvBakeUtils`(CSV→SO 공통), `EditorUIBuilder`(UI 생성 공통), `DataCheck`(데이터 점검) |

**기능 전용 에디터 도구는 그 기능 폴더 안의 `Editor/`에 있다.** 예: 보트 프리팹 생성기는 [`Boat/Editor/`](Assets/script/Boat/Editor/), 스킬 CSV 베이커는 [`Skill/Editor/`](Assets/script/Skill/Editor/). 찾을 때 `Editor/` 한 곳만 뒤지지 말 것.

### 코드가 아닌데 `script/` 안에 있는 것

| 경로 | 설명 |
|---|---|
| [`Building/Prefabs/`](Assets/script/Building/Prefabs/) | 생성기가 만든 UI 프리팹. `Crafting/Prefabs`, `Player/Prefabs`도 같은 규칙 |
| [`SpriteOutline/`](Assets/script/SpriteOutline/) | 셰이더와 머티리얼. **코드가 아니다** — 옮기지 않고 남겨둔 과거 흔적 |

---

## 폴더 지도 — 코드 밖

| 경로 | 설명 |
|---|---|
| `Assets/Resources/` | **코드가 `Resources.Load`로 이름으로 찾는 것만** 여기 둔다. 아래 표 참고 |
| `Assets/Scenes/` | 씬 2개 |
| `Assets/Player/` | `Player.inputactions` ← **실제로 쓰는 입력 설정** |
| `Assets/All_Asset/` | 스킬 SO 등 아트·데이터 모음 |
| `Assets/Assets pack/`, `Assets/Collection of Tiles/` | 외부 에셋팩 (타일·스프라이트) |
| `Assets/animation/`, `Assets/itemprefab/`, `Assets/EnemyDataManager/` | 애니메이션, 아이템 프리팹, 적 데이터 |
| `Assets/Settings/` | URP 렌더 파이프라인 설정 |

### `Assets/Resources/` 안쪽

| 경로 | 코드에서 찾는 법 |
|---|---|
| `ItemDatabase.csv`, `RecipeDatabase.csv`, `EnemyDatabase.csv`, `SkillDatabase.csv` | 베이커가 `Resources.Load<TextAsset>("...")` |
| `ItemDataAssets/`, `RecipeDataAssets/`, `Enemies/` | 베이커가 구워 넣는 SO들 |
| `icon/{itemID}.png` | `ItemDataBaker`가 아이템 아이콘으로 자동 연결 |
| `icon/skill/{skillID}.png` | `SkillDataBaker`가 스킬 아이콘으로 자동 연결 |
| `FurniturePrefabs/{itemID}.prefab` | 설치 가구를 **ID와 같은 이름으로** 찾는다. 이름이 틀리면 조용히 설치가 안 된다 |

---

## 이걸 고치려면 어디를 보라

| 증상 / 하고 싶은 것 | 볼 곳 |
|---|---|
| 아이템이 설치가 안 된다 / 빨간 박스 | [`Building/PlacementValidator.cs`](Assets/script/Building/PlacementValidator.cs) — `CheckCell`이 거절 사유를 순서대로 판정한다 |
| 바다 위에만 놓이게 하고 싶다 | `ItemSystem/PlaceableFurniture.cs`의 `requiresWater` → `PlayerMove.RequiresWater()` |
| 클릭했는데 반응이 없다 | [`Player/PlayerMove.cs`](Assets/script/Player/PlayerMove.cs) `OnMouseClick()` — **분기 순서가 중요하다**. 보트 탑승이 장비 사용보다 앞에 있다 |
| 땅인지 바다인지 판단 | `Map/MapGenerator.cs`의 `IsGroundAt()` — **지형 판정의 단일 주인**. 타일 유무로 직접 판단하지 말 것 |
| 섬이 안 열린다 / 구매가 안 된다 | `Map/MapUnlockManager.cs` (상태·구매), `Map/MapPanelUI.cs` (지도에서의 조작) |
| 스탯이 안 오른다 | `Player/PlayerStats.cs` — `Effective = Allocated + SkillBonus`. 스킬 쪽은 `Skill/SkillTreeManager.cs`의 `PushSkillBonuses` |
| 스킬을 찍어도 아무 일도 안 난다 | `Assets/Resources/SkillDatabase.csv`의 `effectValue`가 **전부 0**이다. 값을 채우고 다시 구울 것 |
| 스킬에 새 효과 종류를 넣고 싶다 | `Skill/SkillData.cs`의 `SkillEffectType` + `Skill/SkillEffects.cs` + **읽는 쪽 코드**. 읽는 코드 없이 종류만 늘리지 말 것 |
| 저장에 값이 안 남는다 | `Save/SaveData.cs`(필드 추가) → `Save/SaveManager.cs`의 `Collect`/`ApplyTo`. **불러오는 순서가 중요하다** — `ApplyTo` 주석 참고 |
| 세이브 형식을 바꿨다 | `SaveManager.CurrentVersion`을 올린다 (현재 **4**) |
| 창이 안 열린다 / 탭이 없다 | `UI/MenuWindow.cs` + `UI/Editor/MenuWindowGenerator.cs`. 탭은 생성기가 만든다 |
| 적이 안 나온다 / 드랍이 없다 | `Enemy/AnimalSpawner.cs`, `Enemy/DropTable.cs`, `Assets/Resources/EnemyDatabase.csv` |
| 작물이 안 자란다 | `Farming/landtiles.cs` — 성장은 코루틴이고 `SkillEffects.CropGrowthMultiplier`로 나눈다 |
| 화살표를 띄우고 싶다 | `NavigationTarget.Set(위치, 이름)` 한 줄. 화살표는 알아서 생긴다 |

---

## UI는 코드가 만든다

이 프로젝트의 게임 UI는 **씬에 손으로 배치한 게 아니라 `Tools` 메뉴의 생성기가 만든다.** 그래서:

- UI 프리팹 구조를 손으로 고치면 **다음에 생성기를 돌릴 때 사라진다.**
- 런타임에 붙는 것들(`SkillNode`의 아이콘, `NavigationArrow`, `SeaBackdrop`)은 **프리팹 필드가 비어 있을 때만** 스스로 만든다. 나중에 프리팹에 제대로 넣으면 그쪽이 이긴다.
- 생성기를 돌린 뒤에는 **반드시 `Ctrl+S`**. 안 그러면 날아간다.

---

## Tools 메뉴

| 메뉴 | 하는 일 |
|---|---|
| `Tools > 게임 UI 전체 생성(Main)` | Main 씬의 UI를 통째로 다시 만든다 |
| `Tools > UI 다시 만들기 > 제작창만 / 플레이어 HUD만 / 건설 현장 패널만 / 스탯 탭만 / 스킬 탭만 / 저장 탭만 / 지도 탭만` | 해당 부분만 |
| `Tools > 데이터 점검` | 아이템·레시피·스킬·가구 프리팹을 훑어 누락·중복을 보고. **경고를 클릭하면 해당 에셋이 열린다** |
| `Tools > 아이템 / 레시피 / 적 / 스킬 데이터 굽기(CSV -> SO)` | `Resources`의 CSV를 읽어 SO로 굽는다 |
| `Tools > 보트 프리팹 만들기` | `Resources/FurniturePrefabs/Boat.prefab` 생성 |
| `Tools > 섬 프로필 채우기` | `ObjectSpawner`의 섬별 자원 프로필 |
| `Tools > 세이브 > 저장 / 불러오기 / 슬롯 0 삭제 / 세이브 폴더 열기 / 현재 세이브 내용 출력` | 세이브 디버그 |

### CSV → SO 규칙

데이터는 **CSV가 원본이고 SO는 구운 결과물**이다. SO를 인스펙터에서 고치면 다음 굽기에서 덮어쓰인다.

```
Assets/Resources/XxxDatabase.csv   (원본, 직접 편집)
        ↓  Tools > ... 데이터 굽기
Assets/Resources/XxxDataAssets/*.asset  +  XxxDatabase.asset
```

> ⚠️ 베이커는 `Split(',')`로 단순 분해한다. **어떤 칸에도 쉼표를 넣지 말 것.**

---

## 조작 키

입력은 `Assets/Player/Player.inputactions`에 있다. (루트의 `Assets/InputSystem_Actions.inputactions`는 **Unity 템플릿이고 쓰지 않는다** — 헷갈리기 쉬우니 주의.)

| 키 | 동작 | 정의 위치 |
|---|---|---|
| `WASD` / 방향키 | 이동 | inputactions `Move` |
| 마우스 좌클릭 | 공격 / 설치 / **보트 클릭 탑승** | `PlayerMove.OnMouseClick` |
| `Space` | 회피(대시) | inputactions `Dash` |
| `Shift` | 달리기 | inputactions `Run` |
| `I` | 메뉴 창 열고 닫기 | inputactions `Inventory` → `PlayerMove.OnInventory` |
| `Tab` | 다음 탭 | `PlayerMove` → `MenuWindow.NextTab` |
| `M` | 지도 탭 바로 열기/닫기 | `PlayerMove` → `MenuWindow.ToggleTab("Map")` |
| `ESC` | 창 닫기 (열려 있을 때만) | `PlayerMove` |
| `E` | 보트 타기/내리기, 실내 상호작용 | `BoatController`, `InternalCode` |
| `F` | 설치한 가구 회수 | `PlayerMove.TryPickUpFurniture` |
| `R` | 건설 현장에 재료 넣기 | `PlayerMove.TryDepositToBuildingSite` |
| `1`~`9`, `0` | 퀵슬롯 | `PlayerQuickSlot` |
| 마우스 휠 | 퀵슬롯 전환 | `PlayerQuickSlot` |

---

## 작업 규칙

1. **코드를 고치거나 추가하면 아래 [작업 기록](#작업-기록)에 날짜와 내용을 남긴다.** 브랜치도 PR도 없어서 이 파일이 유일한 추적 지점이다.
2. 새 파일은 **기능 폴더 안에** 넣는다. `Assets/script/` 루트에 두지 않는다.
3. 폴더 이름은 `PascalCase`, 공백 없이.
4. `.cs`를 옮길 땐 **`.meta`도 같이** 옮긴다. `.meta`를 두고 가면 guid가 바뀌어 **씬과 프리팹의 연결이 전부 끊긴다.**
5. 데이터는 CSV를 고치고 구운다. SO를 직접 고치지 않는다.
6. 폴더 구조를 바꿀 일이 생기면 **먼저 팀에 알리고** 다들 커밋·푸시한 뒤에 한다.

---

## 작업 기록

### 2026-12-20
- **폴더 구조 전면 정리.** `Assets/script/` 루트에 흩어져 있던 10개 파일을 기능 폴더로 옮기고, 오타·공백이 있던 폴더명을 고쳤다.
  - `Skil` → `Skill`, `RandomeMap` → `Map`, `FarmScript` → `Farming`, `Internal code` → `Interior`
  - `FishGame` + `Fishing` → `Fishing` 하나로 합침
  - 새 폴더: `Core/`(공용), `Boat/`, `Building/`, `UI/`
  - 기능 전용 에디터 생성기를 `Editor/`에서 각 기능의 `Editor/` 하위로 이동. `Editor/`에는 공용 도구 3개만 남김
  - `script/Prefabs` → `Building/Prefabs` (`BuildingSiteUIGenerator.PrefabFolder` 상수도 함께 수정)
  - **영향 범위: 경로만 바뀌었고 코드 동작은 그대로.** 네임스페이스를 쓰는 파일이 없어 `using` 수정도 없다. `.meta`를 전부 함께 옮겨 씬·프리팹 참조는 유지된다.
- **README 작성.** 폴더 지도, "이걸 고치려면 어디를 보라" 표, Tools 메뉴, 조작 키, 작업 규칙 추가.
- 지도 탭 재생성 (`Main.unity`) — Guide 버튼 배선 포함.

### 2026-12-19
- 길 안내 추가: `NavigationTarget` / `NavigationArrow`, 지도에 Guide 버튼. (`5260cc5`)
- 스킬 효과 모델 확장: `bonusAmount` → `effectType` + `effectValue`, `SkillEffects` 신설, 아이콘 20장, CSV 베이커. 경험치·작물 성장·수확량에 실제 적용. (`f40d917`)
- `Tools > 데이터 점검` 메뉴 추가. (`e0baf6d`)
- 보트·섬 해금 재설계: 지도에서 구매, 바다 배경판(`SeaBackdrop`), 해안 충돌 띠. (`8b7253c`)

---

## 알려진 빚

적어두되 아직 손대지 않은 것들.

| 항목 | 상태 |
|---|---|
| `SkillDatabase.csv`의 `effectValue`가 전부 0 | 밸런스 수치 미정. 채우기 전까지 스킬은 효과 없음 |
| 스킬 8개에 소비처가 없음 (치명타, 방어 관통, 제작 슬롯, 장비 강화, 테크트리, 도구 내구도, 물뿌리개 범위) | 시스템을 만들거나 이름을 바꿔야 함 |
| 집 씬에 `InternalCode`가 2개 (`Grid`와 `MapGenerator`) | tangent0426 담당 |
| `PlayerHUD`가 어느 씬에도 없음 | 생성기로 만들어야 함 |
| 실내(`InternalCode`)와 야외(`PlacementValidator`) 설치 시스템이 따로 | 통합안은 나왔으나 보류 |
| `sea` 타일맵에 `CompositeCollider2D` 없음 | 타일당 콜라이더 1개. 해안 띠 적용 후라 약 4,000장이라 병합할 만함 |
| `companyName`이 `DefaultCompany` | 출시 플랫폼 미정이라 보류 |
| `InternalCode.cs`가 CP949 인코딩 | 나머지는 UTF-8 |
| 포탈 비용·제한 미정 | 무료·무제한이면 보트와 지도 구매가 무의미해짐 |
