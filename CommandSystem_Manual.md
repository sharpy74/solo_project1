# CommandSystem 매뉴얼

튜토리얼, 연출, 이벤트처럼 **"무엇을 어떤 순서로 할지"** 를 노드 그래프로 그려서 실행하는 Unity 모듈이다.
이 문서는 모듈을 쓰는 어느 프로젝트에서나 통하는 내용만 담는다. 이 저장소에만 해당하는 내용은 부록 B 에 있다.

- 확인한 환경: Unity 6000.3.29f1, UniTask, Addressables 2.10.3 (2026-12-23)
- 왜 이렇게 만들었는지: `CommandGraph_Design.md`(그래프), `CommandSystem_Module_Design.md`(모듈 분리)

## 목차
| 하려는 일 | 장 |
|---|---|
| **처음 시작한다** | 1. 한눈에 보기 · 2. 새 프로젝트에 설치하기 · 3. 핵심 용어 · 4. 빠른 시작 |
| **그래프를 만든다** (데이터 작업자) | 5. 그래프 창 사용법 · 6. 노드 레퍼런스 · 7. 조건과 그래프 변수 · 8. 흐름 패턴 레시피 · 9. 진행 저장과 재개 · 10. Export 와 빌드 · 11. 검증 메시지 사전 · 12. Play Mode 디버그 |
| **게임 코드와 잇는다** (프로그래머) | 13. 게임 코드에서 사용하기 · 14. 새 명령·조건 만들기 |
| **막혔다** | 11. 검증 메시지 사전 · 15. 주의 사항과 알려진 제약 · 16. 자주 묻는 질문 |
| **부록** | A. 파일 구조 · B. 이 저장소의 상태 · C. 이미지화(만화) 구성안 |

장 끝의 **장면 메모** 는 나중에 이 문서를 만화·그림 자료로 옮길 때 쓰는 메모다(부록 C).

---

## 1. 한눈에 보기

작업은 세 단계로 흘러간다.

```
 ① 그리기 (에디터)            ② 내보내기 (Export)             ③ 실행 (런타임)
┌──────────────────┐        ┌──────────────────────┐        ┌───────────────────────────┐
│ CommandGraph     │ ─────▶ │ CommandGraphData     │ ─────▶ │ CommandSystem             │
│ (편집용 .asset)   │ Export │ (실행용 _Data.asset)  │ 로드   │  └ CommandGraphRunner     │
│ 노드 위치·연결    │        │ 실행에 필요한 배열만   │        │     └ CommandExecution(흐름)│
└──────────────────┘        └──────────────────────┘        └───────────────────────────┘
   데이터 작업자가 편집        저장하면 자동 생성/갱신          게임 코드가 identifier 로 시작
```

- **데이터 작업자**는 ①만 하면 된다. 저장하면 ②가 자동으로 된다.
- **프로그래머**는 ③에서 `CommandSystem.CreateNewCommandBehaviour(identifier)` 를 부르고, 게임에 필요한 명령을 만든다.

### 1.1 모듈과 프로젝트의 몫
| | 모듈이 준다 | 프로젝트가 만든다 |
|---|---|---|
| 명령 | 기본 명령 7개: 시작·분기·병렬·합류·종료, 변수 변경, 진행 저장 | 시간 대기, 말풍선처럼 게임마다 다른 명령 |
| 조건 | 고정값, 그래프 변수 비교 | 남은 적 수처럼 게임 상태를 보는 조건 |
| 일시정지 | 겹친 요청을 세는 일 | 실제로 게임을 멈추고 재개하는 방법 |
| 뒤로가기 막기 | 지금 막아야 하는지 알려 주기 | 뒤로가기 입력 처리 |
| 진행 저장 | JSON 파일에 저장 | (원하면) 자체 세이브 시스템에 저장 |

### 1.2 알아 둘 원칙
| 원칙 | 사용자에게 주는 영향 |
|---|---|
| 편집용(그래프)과 실행용(데이터)이 따로 있다 | 그래프를 고치면 export 되어야 게임에 반영된다(저장 시 자동). 노드 위치 같은 편집 정보는 빌드에 들어가지 않는다 |
| 에셋은 실행 중에 바뀌지 않는다 | Play Mode 에서 실행해도 그래프와 데이터 에셋이 변하지 않는다 |
| 같은 그래프는 한 번에 하나만 실행한다 | 실행 중인 그래프를 다시 시작하면 경고가 남고 시작되지 않는다. 서로 다른 그래프는 동시에 실행할 수 있다 |
| 실수는 편집 단계에서 잡는다 | 오류가 있는 그래프는 export 되지 않고, 빌드 전에 다시 검사한다 |

> **장면 메모** — 작가(데이터 작업자)가 설계도(그래프)를 그린다 → 인쇄소(Export)가 실행용 대본(데이터)을 찍어낸다 → 무대 감독(CommandSystem)이 대본을 받아 배우(흐름)를 무대에 올린다.

---

## 2. 새 프로젝트에 설치하기 (프로그래머)

CommandSystem 을 다른 Unity 프로젝트에서 쓰는 순서다. CommandSystem 폴더의 코드는 고치지 않는다.

### 2.1 준비
1. 패키지를 설치한다: **UniTask**(`com.cysharp.unitask`), **Addressables**(`com.unity.addressables`).
2. 폴더 4개를 `.meta` 파일까지 함께 가져온다.

| 폴더 | 필요한 이유 |
|---|---|
| `CommandSystem` | 본체 |
| `Addressable` | 그래프 데이터 로드 |
| `Singleton` | `AddressableBundleLoader` 가 상속한다 |
| `Utilites` | 모듈의 로그(`Debug` 클래스), `Addressable`, 그래프 인스펙터가 쓴다 |

3. `Window > Asset Management > Addressables > Groups` 에서 Addressables 설정을 만든다. `CommandData` 그룹과 라벨은 첫 export 때 자동으로 생긴다.

### 2.2 프로젝트 폴더 만들기
가져온 폴더만으로는 컴파일되지 않는다. 프로젝트마다 다른 enum 2개를 직접 만들어야 하기 때문이다. `Assets/Script/CommandSystemProject/` 처럼 **CommandSystem 폴더 밖에** 폴더를 만들고 파일 3개를 넣는다.

`CommandSystem.asmref` — 이 폴더의 코드를 CommandSystem 어셈블리에 포함시킨다. 내용을 그대로 쓴다.
```json
{
    "reference": "GUID:3b16165a026037e47ba259f876dc0861"
}
```

`CommandContextType.cs`
```csharp
public enum CommandContextType
{
    // 모듈 필수 값: 지우지 않는다.
    SavePoint,
    SetVariable,
    Branch,
    Parallel,
    Join,
    End,
    Start,

    // 프로젝트 값: 새 명령을 만들 때마다 아래에 추가한다.
}
```

`CommandResetFlag.cs`
```csharp
public enum CommandResetFlag
{
    // 모듈 필수 값: 새 그래프의 기본값이다.
    None = 0,

    // 프로젝트 값: 숫자를 지정해 추가한다. 에셋에 숫자로 저장되므로 이미 쓴 숫자는 바꾸지 않는다.
}
```

### 2.3 게임 코드 연결
| 순서 | 호출 | 때 | 하는 일 |
|---|---|---|---|
| 1 | `AddressableBundleLoader.Instance.InitInstance()` | 게임 시작 때 한 번 | 데이터 로더 준비 |
| 2 | `CommandSystem.SetHost(...)` | 게임 시작 때 한 번. 일시정지나 `Reset Flag` 를 쓸 때만 필요하다(13.5) | 게임마다 다른 처리 등록 |
| 3 | `CommandSystem.SetProgressStore(...)` | 게임 시작 때 한 번. 진행을 JSON 파일이 아닌 곳에 저장할 때만 필요하다(13.6) | 진행 저장소 변경 |
| 4 | `CommandSystem.OnEnterScene(this)` | 씬에 들어갈 때마다. 씬이 끝날 때까지 살아 있는 `MonoBehaviour` 를 넘긴다 | 시간 대기에 쓸 코루틴 객체 지정. 처음 부를 때 데이터 로드 시작 |
| 5 | `CommandSystem.NotifySceneStarted()` | 씬 준비가 끝났을 때 한 번. 6을 부른 뒤에는 부르지 않는다(Assert) | 씬 준비를 기다리던 흐름 진행 |
| 6 | `CommandSystem.OnExitScene()` | 씬을 나가기 **직전**. 4에서 넘긴 객체가 파괴되기 전에 불러야 한다 | 실행 중인 그래프 전부 정지·정리 |

이 저장소의 연결 위치는 부록 B.1 에 있다.

### 2.4 확인
1. 콘솔 에러가 0 인지 본다.
2. 4장을 따라 그래프를 만들고 저장한다. 상태가 "최신" 이 되고 `_Data.asset` 이 생기면 된다.
3. Play Mode 에서 `CreateNewCommandBehaviour` 로 시작해 `true` 가 나오는지 본다.
4. 기다리는 명령이 필요하면 14.5 의 코드를 넣는다.

### 2.5 자주 나는 문제
| 증상 | 원인 |
|---|---|
| `CommandContextType` 이나 `CommandResetFlag` 를 찾을 수 없다는 컴파일 오류 | `.asmref` 가 없거나, enum 과 다른 폴더에 있다 |
| `CommandContextType` 에 `Branch` 등이 없다는 컴파일 오류 | enum 에서 모듈 필수 값이 빠졌다 |
| `OnEnterScene` 에서 `NullReferenceException` | `InitInstance()` 를 먼저 부르지 않았다 |
| "Addressables 설정이 없어 데이터 에셋을 등록하지 못했습니다" | 2.1 의 3번을 하지 않았다 |

> **장면 메모** — 새 도시에 철도를 놓는 에피소드. 기관차와 선로(폴더 4개)는 가져오고, 역무원 명부(enum)는 그 도시가 직접 만든다.

---

## 3. 핵심 용어

| 용어 | 코드 이름 | 설명 |
|---|---|---|
| 그래프 | `CommandGraph` | 편집용 에셋. 노드, 연결, 변수, 설정을 담는다. `Create > Command Context > Command Graph` 로 만든다. |
| 데이터 | `CommandGraphData` | 실행용 에셋. 그래프 옆에 `{그래프이름}_Data.asset` 으로 생긴다. 직접 고치지 않는다. |
| 식별자 | `identifier` (int) | 게임 코드가 그래프를 찾는 번호. 프로젝트 안에서 겹치면 안 된다. 새 그래프는 기존 그래프 최대값 + 1 로 자동 지정된다(생성 시 1회). |
| Start 노드 | `Start` | 그래프를 만들면 처음부터 있는 시작 노드(ID 1). 추가·삭제·복사할 수 없고 입력 포트가 없다. 기본 진입 노드다. |
| 노드 / 명령 | `CommandContext` | 그래프의 칸 하나. "변수 바꾸기", "진행 저장" 같은 동작 하나를 한다. |
| 기본 명령 | — | CommandSystem 에 들어 있는 명령 7개(6장). |
| 프로젝트 명령 | — | 프로젝트가 필요해서 직접 만든 명령. 시간 대기, 말풍선 표시처럼 게임마다 다른 동작이다(14장). |
| 포트 | — | 노드의 연결 지점. 입력 포트는 노드당 1개, 출력 포트는 노드 종류에 따라 0~N개. |
| 연결 | `CommandGraphEdge` | 출력 포트 → 다른 노드의 입력. **출력 포트 하나에는 연결 하나만** 둘 수 있다. |
| 진입 노드 | `entryNodeId` | 그래프가 시작되는 노드. 초록 테두리로 표시된다. 기본은 Start. 디버깅용으로 다른 노드로 바꿀 수 있지만 빌드에는 Start 만 허용된다. |
| 흐름 | `CommandExecution` | 그래프 위를 이동하는 "실행 지점" 하나. Parallel 을 지나면 여러 개로 늘어난다. |
| runner | `CommandGraphRunner` | 그래프 한 번의 실행. 흐름들과 그래프 변수 값을 가진다. |
| 그래프 변수 | `CommandGraphVariable` | 그래프 안에서만 쓰는 Bool / Int / Float 값(블랙보드). |
| 병렬 구간 | — | `Parallel` 부터 그 짝 `Join` 까지. |
| 진행 정책 | `CommandProgressPolicy` | 다시 시작할 때 처음부터인지(`AlwaysFromStart`), 저장 지점부터인지(`ResumeFromSavePoint`). |
| SavePoint | `SavePoint` | 진행 위치와 변수 값을 저장하는 노드. |
| 진행 저장소 | `ICommandProgressStore` | 저장 위치·완료 기록을 보관하는 곳. 기본은 JSON 파일(`persistentDataPath/CommandProgress/{identifier}.json`)이고 바꿀 수 있다(13.6). |

> **장면 메모** — 흐름(Execution)을 노선도 위를 달리는 작은 기차로 그리면 이후 모든 장이 쉬워진다. Parallel = 기차가 여러 대로 나뉨, Join = 역에서 서로를 기다림, End = 종착역.

---

## 4. 빠른 시작: 첫 그래프 만들고 실행하기

"변수 `count` 를 1 로 바꾸고 끝나는" 그래프를 만든다. 기본 명령만 쓰므로 바로 따라 할 수 있다.
기다리는 명령(시간 대기, 씬 준비 대기)은 프로젝트가 만든다. 만드는 방법은 14.5 에 있다.

### 4.1 그래프 에셋 만들기
1. Project 창에서 원하는 폴더(예: `Assets/ScriptableObects/CommandSystem/`)를 우클릭한다.
2. `Create > Command Context > Command Graph` 를 고른다. 이름을 정한다(예: `Tutorial_Battle01`).
3. 에셋을 **더블클릭**하면 그래프 창이 열린다. 인스펙터의 **"그래프 열기"** 버튼으로도 열 수 있다.
   - 새 그래프에는 **Start** 노드(진입 노드, 초록 테두리)가 이미 있다. 아직 아무것도 잇지 않았으므로 "Start 가 연결되지 않아…" **경고** 1개가 보인다. 오류가 아니므로 저장·export 는 된다.

### 4.2 노드 놓고 잇기
1. 오른쪽 설정 패널 → **그래프 변수 → 변수 목록** 에서 `+` 를 눌러 변수를 추가한다. 이름은 `count`, 타입은 `Int` 로 둔다.
2. `Start` 의 출력 포트(Next)를 빈 곳으로 드래그해 놓는다. 노드 생성 메뉴에서 `Set Variable` 을 고르면 자동으로 연결된다.
   - 캔버스 빈 곳을 우클릭 → **노드 추가** (또는 `Space`) 로 만든 뒤 포트를 드래그해 이어도 된다.
3. 오른쪽 인스펙터에서 `Variable` 을 `count` 로 고르고 값을 `1` 로 바꾼다.
4. 마지막 노드의 출력은 비워 둬도 된다(연결 없는 출력 = 흐름 종료). 명시하고 싶으면 `End` 를 잇는다.

### 4.3 그래프 설정
1. 진입 노드는 기본으로 Start 다. 따로 지정할 필요가 없다.
   - 디버깅할 때 특정 노드부터 바로 실행해 보고 싶으면 그 노드를 우클릭 → **진입 노드로 지정**. 빌드 전 검사는 진입 노드가 Start 가 아니면 빌드를 막으므로 끝나면 Start 로 되돌린다. 진입 노드를 지우면 자동으로 Start 로 돌아간다.
2. 오른쪽 설정 패널의 **식별자**는 새 그래프를 만들 때 기존 최대값 + 1 로 자동으로 들어가 있다. 게임 코드에서 쓸 번호로 바꿔도 된다(겹치면 오류).
   - 팀에서 번호 대역을 정해 두면 좋다.

### 4.4 저장과 Export
1. 툴바 **저장** 을 누른다. "저장 시 자동 export" 가 켜져 있으면 같은 폴더에 `Tutorial_Battle01_Data.asset` 이 생긴다.
2. 툴바 오른쪽 상태가 **"최신 (exportVersion N)"** 이면 끝이다.
   - "검증 오류 n건 — export 불가" 면 오른쪽 아래 **검증 결과** 목록을 클릭해 해당 노드로 이동해 고친다(11장).

### 4.5 게임에서 실행 (프로그래머)
```csharp
// 씬 안(OnEnterScene 후 ~ OnExitScene 전)이라면 어디서든 호출할 수 있다.
CommandSystem.CreateNewCommandBehaviour(1001);
```
자세한 호출 규칙은 13장.

> **장면 메모** — 4컷: ① 빈 캔버스에 우클릭 ② 노드 두 개를 선으로 잇기 ③ 초록 테두리(진입) + 식별자 입력 ④ 저장 → 상태 표시가 "최신" 으로 바뀌며 반짝.

---

## 5. 그래프 창 사용법

### 5.1 화면 구성
```
┌───────────────────────────────────────────────────────────────────────────┐
│ [저장][검증][Export][전체 보기]          디버그: …     상태: 최신 (exportVersion 3) │ ← 툴바
├──────────────────────────────────────────────┬────────────────────────────┤
│                                              │ 노드 인스펙터 (#3 Set Var…)  │
│            캔버스 (격자, 노드, 연결선)          │ ─────────────────────────── │
│                                              │ 그래프 설정                   │
│                                              │  그래프 / 진행 / 시작 조건      │
│                                              │  그래프 변수 / Export          │
│                                              │ ─────────────────────────── │
│                                              │ 검증 결과 (클릭 → 노드로 이동)  │
└──────────────────────────────────────────────┴────────────────────────────┘
```
- **툴바**
  - 저장: 그래프 저장(+자동 export).
  - 검증: 검증 결과를 다시 계산하고 콘솔에도 출력한다.
  - Export: 검증 후 데이터 에셋을 갱신한다(자동 export 를 꺼 둔 경우 사용).
  - 전체 보기: 모든 노드가 보이게 화면을 맞춘다.
  - 상태 표시: `최신` / `export 필요 (데이터 없음)` / `export 필요 (그래프가 데이터보다 최신)` / `검증 오류 n건 — export 불가`. 빌드 검사에서 제외된 그래프면 "· 빌드 검사 제외" 가 붙는다.
- **노드 인스펙터**: 선택한 노드의 설정. 여러 개를 고르면 "노드 n개 선택" 만 표시한다.
  - `Description` 은 노드에 적는 메모다. 그래프에서 노드에 마우스를 올리면 보인다. 게임 데이터에는 들어가지 않는다.
- **그래프 설정**: 식별자, 진입 노드 ID, 진행 정책, Reset Flag, 시작 조건, 그래프 변수, 자동 export, 빌드 검사 제외, 데이터 에셋(읽기 전용).
- **검증 결과**: 오류·경고 목록. 항목을 클릭하면 그 노드로 화면이 이동한다.

### 5.2 조작표
| 하고 싶은 것 | 조작 |
|---|---|
| 화면 이동(팬) | 마우스 가운데 버튼 드래그, 또는 `Alt` + 왼쪽 드래그 |
| 확대/축소 | 마우스 휠 (포인터 위치 기준) |
| 노드 추가 | 빈 곳 우클릭 → 노드 추가, 또는 `Space` (포인터 위치에 생성) |
| 노드 추가 + 자동 연결 | 포트를 드래그해 **빈 곳**에 놓기 |
| 노드 선택 | 클릭. `Shift`+클릭 추가, `Ctrl`+클릭 토글 |
| 사각 선택 | 빈 곳에서 드래그. `Shift` 추가, `Ctrl` 토글 |
| 선택 해제 | 빈 곳 클릭, 또는 `Esc` |
| 끌기 취소 | 끄는 도중 `Esc`(선택은 유지). 끄는 도중 삭제·Undo 등으로 그래프가 바뀌어도 취소된다 |
| 노드 이동 | 선택한 노드 드래그(여러 개 한꺼번에). 드래그 1회 = Undo 1단계 |
| 연결 | 출력 포트 → 노드(입력)로 드래그. 입력 포트에서 출력 포트로 끌어도 된다 |
| 연결 교체 | 이미 연결된 출력 포트에서 다시 드래그하면 기존 연결이 바뀐다 |
| 연결 해제 | 출력 포트 우클릭 → **연결 해제** / 입력 포트·노드 우클릭 → **들어오는 연결 모두 해제** |
| 진입 노드 지정 | 노드 우클릭 → **진입 노드로 지정** (기본은 Start. 디버깅용, 빌드 전에는 Start 로 되돌린다) |
| 삭제 | `Delete` / `Backspace`, 또는 우클릭 → 삭제 |
| 복사 / 잘라내기 / 붙여넣기 | `Ctrl+C` / `Ctrl+X` / `Ctrl+V` (붙여넣기는 포인터 위치) |
| 복제 | `Ctrl+D` (살짝 옆에 복제, 클립보드는 그대로) |
| 모두 선택 | `Ctrl+A` |
| 선택한 노드 보기 | `F` |
| 되돌리기 / 다시 하기 | `Ctrl+Z` / `Ctrl+Y` (모든 편집이 Undo 된다) |

- 복사는 **시스템 클립보드**를 쓴다. 다른 그래프 창으로 붙여넣을 수 있고, 에디터를 재컴파일한 뒤에도 남아 있다.
  - 붙여넣으면 노드 ID 는 새로 발급된다. 선택 범위 **안쪽** 연결만 복제된다. 진입 노드 지정과 Start 노드는 복사되지 않는다.
  - 다른 그래프로 옮긴 노드가 변수를 참조하면, 그 그래프에 같은 이름·타입의 변수가 있어야 한다(없으면 검증 오류).

### 5.3 노드 모양 읽기
| 표시 | 의미 |
|---|---|
| 헤더 **파랑** | 명령 노드 (프로젝트가 만든 명령) |
| 헤더 **보라** | 흐름 노드 (`Start`, `Branch`, `Parallel`, `Join`, `End`) |
| 헤더 **초록** | 데이터 노드 (`SavePoint`, `SetVariable`) |
| 헤더 **빨강** + "Missing" | 클래스를 찾을 수 없는 노드(이름 변경·삭제). 15장 참고 |
| 테두리 초록 | 진입 노드 |
| 테두리 노랑 / 빨강 | 경고 / 오류가 있는 노드. 헤더 배지에 "오류 n / 경고 n" 표시, 마우스를 올리면 내용 |
| 테두리 하늘색 | 선택됨. 선택 노드에 붙은 연결선도 굵게 강조 |
| 테두리 연두 + "실행 중" 배지 | Play Mode 에서 흐름이 지금 이 노드에 있음(12장) |

테두리가 여러 개 해당하면 **실행 중 > 선택 > 오류 > 경고 > 진입** 순으로 보인다.

> **장면 메모** — 노드를 색깔 옷을 입은 캐릭터로: 파랑(일꾼, 명령), 보라(교통정리 요원, 흐름), 초록(기록원, 데이터), 빨강(유령, Missing).

---

## 6. 노드 레퍼런스

CommandSystem 에 들어 있는 기본 명령 7개다. 모든 노드에는 공통 설정 **Block Back Input** 이 있다(6.8).
시간 대기나 씬 준비 대기처럼 게임마다 다른 명령은 들어 있지 않다. 필요한 프로젝트가 만든다(14장).

### 6.1 SavePoint — 진행 저장 (데이터)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Wait Scene On Resume` (기본 켬) |
| 동작 | 지나갈 때 "여기까지 왔다" 와 그래프 변수 값을 저장하고 바로 진행한다. 진행 정책이 `ResumeFromSavePoint` 일 때만 저장한다. |
| 재개 | 다음 실행이 이 노드부터 시작한다. `Wait Scene On Resume` 이 켜져 있으면 씬 준비가 끝날 때까지 기다린 뒤 진행한다. |
| 제약 | **병렬 구간(Parallel ~ Join) 안에는 둘 수 없다**(검증 오류). |
자세한 내용은 9장.

### 6.2 SetVariable — 변수 바꾸기 (데이터)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Variable`(그래프 변수 드롭다운), `Operation`(`Assign` 대입 / `Add` 더하기), 값 |
| 동작 | 변수 값을 바꾸고 바로 진행한다. 값 입력칸은 고른 변수의 타입(Bool/Int/Float)에 맞는 것만 보인다. |
| 제약 | Bool 변수에는 `Add` 를 쓸 수 없다. 빼기는 `Add` 에 음수를 넣는다. |

### 6.3 Branch — 분기 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 2 (True / False) |
| 설정 | `Condition` (타입 선택 버튼으로 조건 종류를 고른다. 7장) |
| 동작 | 흐름이 도착한 순간 조건을 **한 번** 평가해 한쪽으로만 진행한다. |
| 제약 | 조건이 비어 있으면 검증 오류. |

### 6.4 Parallel — 병렬 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | `Flow Count` 개 (Flow 0, Flow 1, …), 최소 2 |
| 동작 | 출력 포트마다 새 흐름을 만든다. 이렇게 생긴 흐름들은 서로 "형제" 가 된다. |
| 짝 Join | 각 분기에서 처음 만나는 Join 이 자동으로 짝이 된다. 짝까지가 병렬 구간이다. |
| 제약 | 구간 안에 SavePoint 금지. 구간 안에서 Branch 갈래를 다시 모으는 Join 을 따로 쓰면 짝이 모호해진다 → 각 갈래를 짝 Join 에 **직접** 연결한다(8.5). |
| 팁 | Flow Count 를 줄이면 범위 밖 포트의 연결은 자동으로 정리된다(별도 Undo 단계 "끊어진 연결 정리"). |

### 6.5 Join — 합류 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Mode` — `All` / `Any` |
| `All` | 짝 Parallel 의 모든 분기가 도착하면 흐름 1개로 합쳐 진행한다. |
| `Any` | 처음 도착한 흐름으로 바로 진행하고, **같은 Parallel 에서 나온 나머지 형제 흐름은 정지**한다. 무관한 다른 병렬 흐름은 건드리지 않는다. |
| 짝 없는 Join | Parallel 짝이 없으면 "단순 합류" 다. Branch 의 두 갈래를 모을 때 쓴다. 이때는 **`Any` 를 쓴다**(`All` 은 한쪽만 도착하므로 오류). |
| `All` 의 제약 | 짝 Parallel 의 갈래에서 온 흐름만 받을 수 있다. 다른 길로 들어오는 연결이나, Join 에 절대 도착할 수 없는 갈래가 있으면 오류다(11.1). |
| 루프 | 발동 후 도착 수가 0 으로 초기화되므로 같은 Join 을 루프에서 다시 지나가도 된다. |

### 6.6 End — 흐름 종료 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 0 |
| 동작 | 이 흐름을 끝낸다. 연결 없는 출력도 흐름 종료로 취급되므로, "여기서 끝" 을 눈에 보이게 표시하는 용도다. |
| 그래프 완료 | 모든 흐름이 끝나면 그래프가 완료된다. |

### 6.7 Start — 그래프 시작 (흐름)
| 항목 | 내용 |
|---|---|
| 입력 / 출력 | 입력 없음 / 1 (Next) |
| 설정 | 없음(Block Back Input 도 표시하지 않는다) |
| 동작 | 진입하면 바로 출력으로 진행한다. |
| 제약 | 그래프를 만들 때 ID 1 로 1개만 생긴다. 생성 메뉴에 없고, 삭제·복사·잘라내기·복제 대상에서 빠진다(전체 선택 후 삭제해도 남는다). |
| 미연결 | 진입 노드가 Start 인데 출력이 비어 있으면 실행 즉시 그래프가 완료된다(경고 표시). 시작 조건이 `Once` 면 이때도 완료 기록이 남으니 주의한다. |

### 6.8 공통 설정: Block Back Input
| 항목 | 내용 |
|---|---|
| 의미 | 켜 두면 이 노드가 실행되는 동안 뒤로가기(안드로이드 뒤로가기 버튼, Windows·에디터의 `Esc`)로 하는 동작을 막는다. |
| 병렬 | 동시에 실행 중인 노드 중 **하나라도** 켜져 있으면 막는다. |
| 주의 | CommandSystem 은 막아야 하는지만 알려 준다. 게임의 뒤로가기 처리가 그 값을 확인해야 실제로 막힌다(13.4). |

> **장면 메모** — 노드 도감 페이지 형식이 잘 어울린다. 노드마다 "출력 포트 수 / 하는 일 / 금지 사항" 3칸 카드.

---

## 7. 조건과 그래프 변수

### 7.1 그래프 변수 선언
1. 설정 패널 → **그래프 변수 → 변수 목록** 에서 `+` 로 추가한다.
2. 이름, 타입(`Bool` / `Int` / `Float`), 초기값을 정한다. 이름은 비어 있거나 겹치면 안 된다.
3. 노드에서는 이름 드롭다운으로 고른다. 변수를 지우거나 이름·타입을 바꾸면 그 변수를 쓰던 노드가 빨갛게 표시된다(검증 오류). 드롭다운으로 다시 골라 준다.

알아 둘 점
- 값은 그래프 안에서만 쓴다. 동시에 실행 중인 다른 그래프와 섞이지 않는다.
- 한 실행 안의 병렬 흐름들은 같은 변수를 공유한다. 쓰는 순서는 도착 순서다.
- 처음 시작하면 초기값, SavePoint 재개면 저장된 값으로 시작한다.
- 런타임에서는 이름이 아니라 "타입별 선언 순서" 가 인덱스가 된다. export 가 이름 → 인덱스 변환을 해 준다.

### 7.2 조건 종류
Branch 의 `Condition` 칸에서 타입 버튼을 눌러 고른다.

| 조건 | 설정 | 결과 |
|---|---|---|
| `None` | — | 비어 있음(Branch 에서는 오류) |
| `ConstantCondition` | `Value` | 항상 그 값. 임시 분기·테스트용 |
| `VariableCondition` | `Variable`, `Compare Operator`, 값 | 변수와 상수를 비교. `Equal`, `NotEqual`, `Less`, `LessOrEqual`, `Greater`, `GreaterOrEqual`. Bool 변수는 `Equal`/`NotEqual` 만 |

- 게임 상태(플레이어 HP 비율, 남은 적 수, 특정 튜토리얼 완료 여부 등)를 직접 보는 조건은 아직 없다. 필요하면 프로그래머가 추가한다(14.7). 추가하면 타입 선택 목록에 자동으로 나타난다.
- 조건은 현재 1개만 둔다. AND/OR 가 필요해지면 `AllCondition` / `AnyCondition` 을 추가하는 방향으로 확장한다(`CommandGraph_Design.md` 5.5).

### 7.3 그래프 시작 조건
설정 패널 **시작 조건 → 조건**

| 값 | 의미 |
|---|---|
| `None` | 언제나 시작할 수 있다. |
| `OnceBeginCondition` | 한 번 끝까지 완료한 그래프는 다시 시작하지 않는다. 완료 기록은 진행 저장소에 남는다. 진행 정책과 상관없이 완료 기록은 저장된다. |

> **장면 메모** — 그래프 변수 = 그래프 옆에 걸린 칠판(블랙보드). SetVariable 은 칠판에 쓰는 사람, VariableCondition 은 칠판을 읽고 갈림길 표지판을 돌리는 사람.

---

## 8. 흐름 패턴 레시피

그림의 [명령 A], [시간 대기], [입력 대기] 같은 칸은 프로젝트가 만든 명령이다(14장).

### 8.1 순차 실행
```
[Start] → [명령 A] → [명령 B] → [End]
```
- 씬 준비가 끝난 뒤에 시작해야 하면 첫 노드로 씬 준비 대기 명령을 둔다(14.5).

### 8.2 조건 분기 후 다시 합치기
```
                ┌─True──▶ [명령 A] ─┐
[Branch] ───────┤                   ├──▶ [Join (Any)] → [다음]
                └─False─▶ [명령 B] ─┘
```
- 짝 없는 Join 이므로 **`Any`** 로 둔다. `All` 이면 한쪽 길만 오기 때문에 다음으로 진행하지 못한다(오류).
- Join 없이 두 갈래를 같은 다음 노드에 바로 이어도 된다(입력 포트는 여러 연결을 받는다).

### 8.3 동시에 진행하고 모두 끝나면 계속
```
             ┌─Flow 0─▶ [연출 A (3초)] ─┐
[Parallel] ──┤                          ├──▶ [Join (All)] → [다음]
             └─Flow 1─▶ [연출 B (5초)] ─┘
```
→ 5초 뒤 [다음] 이 실행된다.

### 8.4 둘 중 먼저 끝나는 쪽으로 계속 (타임아웃 패턴)
```
             ┌─Flow 0─▶ [입력 대기] ──────┐
[Parallel] ──┤                            ├──▶ [Join (Any)] → [다음]
             └─Flow 1─▶ [시간 대기 10초] ─┘
```
→ 입력이 오거나 10초가 지나면 진행하고, 남은 쪽은 정지된다(정지된 노드는 `OnStop` 으로 정리됨).
- 어느 쪽이 먼저였는지 알아야 하면 각 갈래 끝에 `SetVariable` 을 두고 Join 뒤에 `Branch` 로 판정한다.

### 8.5 병렬 구간 안에서 분기하기
```
             ┌─Flow 0─▶ [Branch] ─True──▶ [A] ─┐
[Parallel] ──┤                 └─False─▶ [B] ──┤──▶ [Join (All)]
             └─Flow 1─▶ [C] ───────────────────┘
```
- A, B 를 **각각 짝 Join 에 직접** 잇는다. 중간에 합류용 Join 을 하나 더 두면 "짝 Join 이 모호" 오류가 난다.
- 짝 Join 의 도착 수는 "연결 수" 가 아니라 "분기 수(여기서는 2)" 로 계산되므로 A/B 두 연결이 있어도 멈추지 않는다.

### 8.6 반복(루프)
```
[SetVariable count = 0]
        ▼
   ┌──▶[명령] → [SetVariable count Add 1] → [Branch: count < 3] ─True─┐
   └──────────────────────────────────────────────────────────────────┘
                                                   └─False─▶ [다음]
```
- 앞 노드로 되돌아가는 연결을 그리면 된다.
- 루프 안에 **기다리는 명령이 없으면** 한 프레임 안에서 계속 돈다. **에디터에서는** 한 프레임에 노드 진입이 4096 회를 넘으면 무한 루프로 보고 Assert 후 그 실행을 중단한다.
- **빌드에는 이 제한이 없다.** 끝나지 않는 루프면 게임이 그대로 멈춘다. 루프 안에 기다리는 명령을 넣거나, 반드시 빠져나가는 조건을 둔다.

### 8.7 중첩 병렬
- 병렬 구간 안에 Parallel 을 또 넣을 수 있다. 안쪽 Parallel 도 **자기 짝 Join** 을 가져야 한다. 안쪽 흐름이 바깥 Join 에 바로 도착하면 오류다.
- Join 을 거치지 않고 다른 Parallel 을 지나 처음 Parallel 로 되돌아가는 루프는 오류다(예: 안쪽 Parallel 의 갈래를 바깥 Parallel 로 연결).
- **갈래가 다른 Parallel 을 지나지 않고 자기 Parallel 로 되돌아가는 루프는 검증에서 알려 주지 않는다.** 돌 때마다 흐름이 늘어나 그래프가 끝나지 않으므로 그리지 않는다. 반복하려면 Join 뒤에서 Parallel 앞으로 되돌린다.

### 8.8 튜토리얼 체크포인트
```
[Start] → [1단계 안내…] → [SavePoint] → [2단계 안내…] → [SavePoint] → [3단계…] → [End]
```
- 진행 정책을 `ResumeFromSavePoint` 로 둔다. 중간에 게임을 껐다 켜도 마지막 SavePoint 부터 다시 시작한다.

### 8.9 둘 다 달성했을 때만 진행하기 (AND)
```
             ┌─Flow 0─▶ [Branch: A 달성?] ─True──▶ ─┐
[Parallel] ──┤                 └─False─▶ [End]       ├──▶ [Join (All)] → [보너스]
             └─Flow 1─▶ [Branch: B 달성?] ─True──▶ ─┘
                               └─False─▶ [End]
```
- 하나라도 달성하지 못하면 [보너스] 없이 끝나고, 그래프는 **완료**로 처리된다. 시작 조건이 `Once` 면 다시 시작되지 않는다.
- 의도한 구성인지 확인하라는 뜻으로 경고가 표시된다. export 는 된다.

> **장면 메모** — 레시피는 "요리책" 콘셉트. 8.4 타임아웃은 두 기차가 경주해서 먼저 도착한 쪽만 역을 통과하고, 진 기차는 차고로 돌아가는 장면.

---

## 9. 진행 저장과 재개

### 9.1 진행 정책 (설정 패널 → 진행)
| 정책 | 저장 | 다음 시작 위치 |
|---|---|---|
| `AlwaysFromStart` | 저장하지 않는다 | 항상 진입 노드 |
| `ResumeFromSavePoint` | SavePoint 를 지날 때 위치 + 변수 값 저장 | 마지막 SavePoint. 저장이 없으면 진입 노드 |

`Reset Flag` 는 실행 도중 씬을 나갈 때 저장된 진행을 어떻게 할지 정한다. 기본값은 `None`(그대로 둠) 하나이고, 프로젝트가 값을 추가해 처리할 수 있다(13.5).

### 9.2 상황별 동작
| 상황 | 결과 |
|---|---|
| SavePoint 를 지남 (`ResumeFromSavePoint`) | `{identifier}.json` 에 위치·변수 저장 |
| 씬이 바뀜 (실행 도중) | 실행 중인 그래프는 정지만 한다. 저장된 진행은 그대로 남는다(프로젝트가 `Reset Flag` 처리를 넣으면 달라질 수 있다) |
| 그래프를 끝까지 완료 (`ResumeFromSavePoint`) | 저장을 지운다 → 다음은 처음부터 |
| 그래프를 끝까지 완료 (시작 조건 `Once`) | 완료 기록만 남긴다 → 다시 시작 요청해도 시작하지 않음 |
| 게임 코드가 `ResetProgress(identifier)` 호출 | 저장·완료 기록을 지운다 → 다음은 처음부터 (예: 전투 튜토리얼 패배 후 처음부터) |
| 그래프를 고쳐 다시 export 됨 | 저장할 때와 데이터 내용이 달라 저장 위치를 믿을 수 없으므로 경고 후 처음부터. 버전 번호가 아니라 내용으로 비교하므로, `_Data` 를 지우고 다시 만들어도 내용이 같으면 이어진다 |
| 저장 파일이 깨졌거나 읽기 실패 | 경고/에러 로그 후 "저장 없음" 으로 보고 처음부터 |
| 저장된 변수 개수가 데이터와 다름 | 경고 후 처음부터 |

### 9.3 씬을 나갔다가 돌아왔을 때 이어서 하기
A 씬에서 그래프를 실행하다가 B 씬에 다녀온 경우다. 진행 정책을 `ResumeFromSavePoint` 로 두고, A 씬에 들어올 때마다 게임 코드가 그래프를 시작하면 된다. **자동으로 재개되지는 않는다.**
```
A 씬: 실행 중 → 씬을 나감(그래프 정지, 저장은 남음) → B 씬 → A 씬: 다시 시작 → 마지막 SavePoint 부터
```
| 항목 | 돌아와서 다시 시작했을 때 |
|---|---|
| 위치 | 마지막 SavePoint. 지난 적이 없으면 Start |
| 그래프 변수 | SavePoint 를 지날 때의 값 |
| SavePoint 뒤에 실행했던 노드 | 다시 실행된다. 보상처럼 두 번 실행되면 안 되는 명령은 바로 뒤에 SavePoint 를 둔다 |
| 명령이 게임에 준 변화(열어 둔 창 등) | 복구되지 않는다 |

- 끝까지 본 그래프가 다시 시작되지 않게 하려면 시작 조건을 `Once` 로 둔다.
- 플레이 도중에 시작한 그래프라면, 씬을 나갈 때 불리는 `ICommandSystemHost.OnGraphInterrupted`(13.5)에서 번호를 기억해 두었다가 돌아왔을 때 시작한다.

### 9.4 알아 둘 점
- **그래프를 수정해 export 하면 기존 저장은 무효가 된다.** 출시 후 튜토리얼 그래프를 고칠 때는 이 점을 감안한다. 노드 위치만 옮긴 경우는 데이터가 바뀌지 않아 저장도 그대로 쓴다.
- **출시한 식별자는 다른 그래프에 다시 쓰지 않는다.** `Once` 완료 기록은 식별자만 보므로, 옛 그래프를 완료한 플레이어에게 새 그래프가 시작되지 않는다.
- 저장 파일 위치: `Application.persistentDataPath/CommandProgress/{identifier}.json`. 에디터에서 테스트를 초기화하려면 이 파일을 지우거나 `ResetProgress` 를 부른다.
- 기본은 JSON 파일이고, 프로젝트의 세이브 시스템에 저장하도록 바꿀 수 있다(13.6).

> **장면 메모** — SavePoint 는 등산로의 깃발. 다음 날 다시 오면 마지막 깃발에서 출발. 그런데 등산로 지도가 바뀌면(재 export) 관리인이 "지도가 바뀌어서 처음부터 가세요" 라고 안내.

---

## 10. Export 와 빌드

### 10.1 export 되는 시점
| 방법 | 설명 |
|---|---|
| 저장 시 자동 | 설정 패널 "저장 시 자동 export" 가 켜져 있으면(기본) 그래프를 저장할 때 함께 export 된다. 검증 오류가 있어도 그래프 저장은 되지만 export 는 되지 않고 에러 로그가 남는다. |
| 툴바 Export | 검증 → 오류가 있으면 중단하고 목록 표시 → 데이터 갱신. |
| 메뉴 `Utilities/Command Graph/Export All` | 프로젝트의 모든 그래프를 한 번에 export (빌드 검사 제외 그래프는 건너뜀). |

**Play Mode 중에는 export 되지 않는다.** 실행 중인 그래프가 같은 데이터를 읽고 있어, 덮어쓰면 노드를 건너뛰거나 예외가 나기 때문이다. 그래프 편집과 저장은 되고 경고 로그만 남는다. Play Mode 를 끝낸 뒤 툴바 **Export** 를 누른다. 이미 저장한 그래프는 다시 저장해도 자동 export 되지 않으므로 버튼을 눌러야 한다.

### 10.2 export 결과
- 그래프와 같은 폴더에 `{그래프이름}_Data.asset` 이 생긴다. 이후에는 **같은 파일을 덮어써서 GUID 를 유지**한다(참조가 깨지지 않음).
- Addressables 그룹 `CommandData`(없으면 자동 생성)에 등록되고 라벨 `CommandData` 가 붙는다. 런타임은 이 라벨로 데이터를 모두 로드한다.
- 내용이 바뀌었을 때만 `exportVersion` 이 1 오른다. 노드 위치만 옮기는 등 실행에 영향 없는 변경은 "UpToDate" 로 처리된다.
- 데이터 에셋은 직접 고치지 않는다. 고치려면 그래프를 고치고 다시 export 한다.
- 그래프를 복제(`Ctrl+D`)하면 복제본은 **자기 데이터를 새로 만든다.** 원본의 데이터는 덮어쓰지 않는다. 식별자는 원본과 같으므로 바꿔야 한다(중복 오류).
- 같은 이름의 데이터가 이미 있고 다른 그래프의 것이면 export 를 중단하고 에러를 남긴다. 데이터나 그래프의 이름을 바꾼다.
- 에디터에서 그래프를 지우면 그 그래프의 데이터도 **휴지통으로 옮기고** Addressables 등록을 뺀다. 폴더째 지워도 같다. 짝은 이름이 아니라 데이터에 기록된 그래프 GUID 로 찾으므로, 이름을 바꾼 그래프도 자기 데이터만 지운다. 잘못 지웠다면 휴지통에서 그래프와 데이터를 `.meta` 와 함께 되돌리고 다시 export 한다(등록이 다시 된다).
- 다음 경우에는 데이터가 남으므로 직접 지운다. 남은 데이터는 게임에서 계속 시작할 수 있고, 빌드 전 검사가 알려 준다.
  - git 이나 탐색기 등 에디터 밖에서 그래프를 지움
  - Play Mode 중에 그래프를 지움(경고 로그가 남는다)

### 10.3 빌드 전 검사
빌드를 시작하면 모든 그래프를 검사하고, 문제가 있으면 **빌드를 중단**한다.

| 검사 | 메시지 예 |
|---|---|
| 검증 오류 | `…: 검증 오류` |
| 진입 노드가 Start 가 아님(디버깅용 진입 지정이 남음) | `…: 진입 노드가 Start 가 아닙니다(현재 N). 디버깅용 진입 지정을 Start 로 되돌리세요.` |
| Start 가 연결되지 않음 | `…: Start 가 연결되지 않았습니다.` |
| export 된 데이터가 없음 | `…: export 된 데이터가 없습니다.` |
| 그래프가 데이터보다 최신 | `…: export 필요(그래프가 데이터보다 최신입니다).` |
| 원본 그래프가 없는 데이터 | `…: 원본 그래프가 없는 데이터입니다. 그래프를 지웠다면 이 데이터도 지우세요.` |
| identifier 중복 | `…: 데이터 identifier N 가 … 와 중복됩니다.` |
| Addressables 라벨 없음 | `…: Addressables 라벨 'CommandData' 이 지정되지 않아 런타임에 로드되지 않습니다.` |

- 대처: `Utilities/Command Graph/Export All` 을 실행하거나 오류를 고친다. 원본 그래프가 없는 데이터는 직접 지운다.
- 빌드 없이 미리 확인: `Utilities/Command Graph/Check Export State`.
- 샘플·작업 중 그래프는 설정 패널 **빌드 검사 제외** 를 켜 둔다. 빌드 검사와 Export All 에서 빠진다(개별 Export 는 가능).

> **장면 메모** — 빌드 전 검사는 공항 보안 검색대. "이 대본은 최신판이 아닙니다" 하고 짐(빌드)을 멈춰 세운다.

---

## 11. 검증 메시지 사전

그래프 창은 편집할 때마다 자동으로 검증한다. **오류(빨강)** 가 있으면 export 할 수 없다. **경고(노랑)** 는 export 는 되지만 의도대로 동작하지 않을 수 있다.

### 11.1 오류
| 메시지 | 원인 | 해결 |
|---|---|---|
| 진입 노드가 지정되지 않았거나 존재하지 않습니다. | 설정 패널에서 진입 노드 ID 를 0 이나 없는 ID 로 입력함(노드를 지우면 자동으로 Start 로 돌아가므로 보통 생기지 않음) | 노드 우클릭 → 진입 노드로 지정, 또는 ID 1(Start) 입력 |
| Start 노드가 없습니다. / Start 노드의 ID 는 1 이어야 합니다. / ID 1 은 Start 노드 전용입니다. | 에셋을 손으로 고쳤거나 머지 충돌(편집기로는 생기지 않음) | 그래프를 새로 만들어 옮긴다 |
| 입력 포트가 없는 노드로 들어오는 연결이 있습니다(a → b). | Start 로 들어오는 연결(에셋 직접 수정) | 연결을 지운다 |
| 타입을 찾을 수 없는 명령/조건이 있습니다… | 코드에서 클래스 이름을 바꾸거나 지움 | 프로그래머가 `[MovedFrom]` 으로 복구하거나 노드를 다시 만든다 |
| 노드 ID 가 중복되었거나 올바르지 않습니다. | 에셋을 손으로 고쳤거나 머지 충돌 | 해당 노드를 지우고 다시 만든다 |
| 명령이 지정되지 않았습니다(null 또는 Missing 타입). | 빈 노드 / Missing 노드 | 노드를 다시 만든다 |
| 다른 노드와 같은 명령 인스턴스를 공유합니다. | 에셋 직접 수정 등으로 두 노드가 같은 데이터를 가리킴 | 한쪽 노드를 지우고 다시 만든다 |
| 존재하지 않는 노드를 잇는 연결이 있습니다(a → b). | 깨진 연결 | 연결을 다시 그린다 |
| 출력 포트 N 이 범위를 벗어났습니다. | 포트 수가 줄었는데 연결이 남음(보통 자동 정리됨) | 연결 해제 |
| 출력 포트 N 에 연결이 2개 이상입니다. | 한 출력에 여러 연결 | 병렬은 `Parallel` 노드로 표현한다 |
| identifier N 가 다른 그래프(…)와 중복됩니다. | 식별자 중복 | 식별자를 바꾼다 |
| 그래프 변수 i 의 이름이 비어 있습니다. / 이름 '…' 이 중복됩니다. | 변수 선언 문제 | 이름을 채우거나 바꾼다 |
| Branch 조건이 지정되지 않았습니다. | Branch 의 Condition 이 None | 조건 타입을 고른다 |
| Bool 변수에는 SetVariable Add 를 쓸 수 없습니다. | | `Assign` 으로 바꾼다 |
| Bool 변수 조건에는 Equal / NotEqual 만 쓸 수 있습니다. | | 비교 연산자를 바꾼다 |
| 그래프 변수가 선택되지 않았습니다(…). | 변수 칸이 비어 있음 | 드롭다운으로 고른다 |
| 존재하지 않는 그래프 변수 '…' 를 참조합니다. | 변수를 지우거나 이름을 바꿈 | 다시 고르거나 변수를 선언한다 |
| 그래프 변수 '…' 의 타입이 다릅니다. | 변수 타입을 바꿈 | 다시 고른다 |
| SavePoint 는 병렬 구간(Parallel ~ Join)에 둘 수 없습니다. | | SavePoint 를 구간 밖으로 옮긴다 |
| Parallel 의 짝 Join 이 모호합니다… | 병렬 구간 안에 합류용 Join 을 따로 씀 | 모든 갈래를 하나의 짝 Join 으로 직접 모은다(8.5) |
| Join 이 여러 Parallel 의 짝으로 추론됩니다. | 두 Parallel 이 같은 Join 으로 모임 | Parallel 마다 Join 을 따로 둔다 |
| Parallel 구간 안에서 같은 Parallel 로 되돌아오는 순환이 있습니다. | Join 을 거치지 않고 다른 Parallel 을 지나 되돌아옴. 다른 Parallel 을 지나지 않고 자기 Parallel 로 되돌아오는 루프에는 이 오류가 나오지 않는다(8.7) | 루프를 구간 밖으로 뺀다 |
| 짝 Join 이 없는 중첩 Parallel 의 흐름이 바깥 구간의 Join 에 도착합니다. | 안쪽 Parallel 에 Join 이 없음 | 안쪽 Parallel 에 짝 Join 을 만든다(8.7) |

| Join All 에 짝 Parallel 이 없어 들어오는 연결이 모두 도착할 수 없고… | Branch 로 갈라진 길을 Join `All` 로 모음 | `Any` 로 바꾼다(8.2) |
| 짝 Parallel(노드 N)을 거치지 않고 이 Join All 에 들어오는 길이 있습니다… | 병렬 구간 밖의 노드나 Join 뒤의 노드가 구간 안 또는 Join 으로 연결됨. 쓰지 않는 Parallel 이 Join 에 연결된 경우도 있다 | 연결을 Join 뒤의 노드나 Parallel 앞으로 옮긴다. 쓰지 않는 Parallel 은 지운다 |
| 짝 Parallel(노드 N)에 이 Join All 에 도착할 수 없는 분기가 있어… | 갈래의 연결을 빠뜨림. 따로 끝나는 갈래를 함께 둠 | 갈래를 Join 에 연결하거나 `Any` 로 바꾼다 |

### 11.2 경고
| 메시지 | 의미 | 권장 |
|---|---|---|
| 진입 노드에서 도달할 수 없는 노드입니다. | 어디에서도 연결되지 않은 노드. Start 자신은 지울 수 없으므로 진입을 옮겨도 이 경고를 내지 않는다 | 연결하거나 지운다 |
| Start 가 연결되지 않아 실행하면 바로 완료됩니다(…). | 진입이 Start 인데 출력이 비어 있음(새 그래프 직후, 또는 진입 노드를 지워 Start 로 돌아감) | Start 를 첫 노드에 잇는다 |
| 들어오는 연결이 1개뿐인 Join 입니다. | 의미 없는 Join | 지우거나 연결을 확인한다 |
| Join All 에 도착하지 않고 끝날 수 있는 Parallel 분기가 있습니다. 덜 모이면… | 조건에 따라 End 등으로 빠지는 갈래가 있음 | 의도한 구성(8.9)이면 그대로 둔다. 아니면 `Any` 로 바꾸거나 연결을 고친다 |

> **장면 메모** — 검증기는 깐깐한 검표원. 빨간 딱지(오류)를 붙이면 열차 출발 불가, 노란 딱지(경고)는 "출발은 되는데 조심하세요".

---

## 12. Play Mode 디버그

- Play Mode 에서 그래프 창을 열어 두면 **지금 흐름이 있는 노드**가 연두 테두리와 "실행 중" 배지로 표시된다(100ms 마다 갱신). 한 노드에 흐름이 여러 개면 "실행 중 ×n" 으로 표시된다.
- 툴바에 `디버그: 실행 중 n개 · 흐름 m개` 가 보인다.
- `디버그: … 데이터가 그래프와 달라 위치 표시 불가(export 필요)` 가 보이면 실행 중인 데이터가 지금 그래프와 다르다는 뜻이다. Play Mode 를 끝내고 export 한 뒤 다시 실행한다(10.1).
- 진행 저장을 초기화해서 처음부터 보고 싶으면 `persistentDataPath/CommandProgress/{identifier}.json` 을 지운다.

> **장면 메모** — 노선도 위에서 기차 아이콘이 실시간으로 움직이는 관제실 화면.

---

## 13. 게임 코드에서 사용하기 (프로그래머)

### 13.1 먼저 할 일
2.3 의 연결이 되어 있어야 한다. 특히 두 가지를 지킨다.
- 그래프는 씬 안(`OnEnterScene` 후 ~ `OnExitScene` 전)에서만 시작할 수 있다. 씬 밖에서 시작하면 에러 로그를 남기고 `false` 를 반환한다. 씬을 옮기는 코드 바로 뒤에서 시작하지 말고, 새 씬의 준비가 끝난 곳에서 시작한다.
- 시작 요청은 그 씬 안에서만 유효하다. 데이터 로드 중에 요청하고 로드가 끝나기 전에 씬을 나가면, `true` 를 받았더라도 실행되지 않는다.
- 씬을 나갈 때는 이전 씬이 파괴되기 **전에** `OnExitScene` 을 부른다. 부르지 않으면 이전 씬의 그래프가 남는다.

### 13.2 주요 API
| API | 설명 |
|---|---|
| `bool CreateNewCommandBehaviour(int identifier)` | 그래프를 시작한다. 시작 위치는 진행 정책과 저장 기록으로 정해진다. 데이터 로드 중이면 대기열에 넣고 `true`(그 전에 씬을 나가면 버린다). 데이터가 없거나(에러 로그), 이미 실행 중이거나(경고 로그), 시작 조건을 만족하지 않으면 `false`. 씬 밖(`OnEnterScene` 전, `OnExitScene` 후)이면 에러 로그 후 `false`. |
| `void ResetProgress(int identifier)` | 저장 위치·완료 기록을 지운다. |
| `bool IsCompleted(int identifier)` | 완료 기록이 있는지(`Once` 그래프용). |
| `bool IsBackInputBlocked` | 지금 뒤로가기를 막아야 하는지(13.4). |
| `void SetHost(ICommandSystemHost host)` | 일시정지 등 게임마다 다른 처리를 등록한다(13.5). |
| `void SetProgressStore(ICommandProgressStore store)` | 진행을 저장할 곳을 바꾼다(13.6). |
| `bool IsSceneStarted` | 현재 씬의 준비가 끝났는지. |
| `bool IsDataLoaded` | 데이터 로드가 끝났는지. |
| `int ActiveRunnerCount` / `IReadOnlyList<CommandGraphRunner> ActiveRunners` | 실행 중인 그래프(읽기 전용). |
| `ICommandProgressStore ProgressStore` | 지금 쓰는 진행 저장소. |
| `DelayedPauseHandle RegisterDelayedPause(int identifier, float delay)` | delay(실시간) 뒤 게임을 일시정지한다. 반환된 핸들의 `StopOperation()` 으로 푼다(13.5). |

명령을 만들 때 쓰는 API 는 14.5 에 있다.

### 13.3 예시
```csharp
using UnityEngine;

public sealed class BattleTutorial : MonoBehaviour
{
    private const int TUTORIAL_BATTLE_01 = 1001;

    public void Begin()
    {
        // 씬 준비가 끝난 뒤 진행해야 하면 그래프 첫 노드로 씬 준비 대기 명령을 둔다(14.5).
        CommandSystem.CreateNewCommandBehaviour(TUTORIAL_BATTLE_01);
    }

    public void OnLost()
    {
        // 패배하면 다음 도전은 처음부터.
        CommandSystem.ResetProgress(TUTORIAL_BATTLE_01);
    }
}
```
- identifier 는 상수로 모아 두고, 그래프 설정 패널의 값과 맞춘다.

### 13.4 뒤로가기 막기
노드의 **Block Back Input**(6.8)이 켜져 있으면 `IsBackInputBlocked` 가 `true` 다. CommandSystem 은 입력을 읽지 않으므로, 뒤로가기를 처리하는 쪽이 처리하기 전에 확인한다.
```csharp
private void OnBackPressed()
{
    if (CommandSystem.IsBackInputBlocked)
    {
        return; // 현재 노드가 막고 있다.
    }

    // 창 닫기 등
}
```
- 부를 때마다 실행 중인 노드를 훑는다. 매 프레임이 아니라 뒤로가기를 눌렀을 때 확인한다.

### 13.5 일시정지와 씬 종료 처리 등록
게임을 멈추는 방법은 게임마다 다르므로 프로젝트가 `ICommandSystemHost` 를 구현해 등록한다. **등록하지 않아도 그래프는 실행된다.** 일시정지를 쓸 때와 `Reset Flag` 를 처리할 때만 필요하다.
```csharp
using UnityEngine;

public sealed class GameCommandSystemHost : ICommandSystemHost
{
    private float speedBeforePause;

    public void Pause()
    {
        // 게임이 쓰는 방법으로 멈춘다. 여기서는 Time.timeScale 을 예로 들었다.
        speedBeforePause = Time.timeScale;
        Time.timeScale = 0.0f;
    }

    public void Resume()
    {
        Time.timeScale = speedBeforePause;
    }

    public void OnGraphInterrupted(CommandGraphData data)
    {
        // CommandResetFlag 에 값을 추가했다면 여기서 data.ResetFlag 에 따라 처리한다.
        // 예: 처음부터 다시 하게 하려면 CommandSystem.ResetProgress(data.Identifier);
    }
}
```
```csharp
// 첫 씬에 들어가기 전에 한 번
CommandSystem.SetHost(new GameCommandSystemHost());
```

| 메서드 | 불리는 때 |
|---|---|
| `Pause` / `Resume` | 첫 일시정지 / 마지막 해제 때 한 번씩. 겹친 일시정지는 CommandSystem 이 센다 |
| `OnGraphInterrupted` | 씬을 나가며 실행 중이던 그래프가 정지된 뒤, 그래프마다 한 번. 이 안에서 그래프를 시작하면 안 된다 |

일시정지를 걸고 푸는 법
```csharp
DelayedPauseHandle handle = CommandSystem.RegisterDelayedPause(1, 0.5f); // 0.5초(실시간) 뒤 일시정지
// ...
handle.StopOperation(); // 해제. 아직 발동하지 않았으면 예약을 취소한다. 한 번만 부른다.
```
- **씬을 나가기 전에 반드시 푼다.** 풀지 않고 씬을 옮기면 문제가 생긴다(15장).

### 13.6 진행 저장소 바꾸기
진행(SavePoint 위치, 변수 값, 완료 기록)은 기본으로 JSON 파일에 저장된다. 프로젝트의 세이브 시스템에 저장하려면 `ICommandProgressStore` 를 구현해 등록한다. **등록하지 않으면 JSON 파일을 그대로 쓴다.**

아래는 `PlayerPrefs` 에 저장하는 예시다.
```csharp
using UnityEngine;

public sealed class PlayerPrefsProgressStore : ICommandProgressStore
{
    private const string KEY_PREFIX = "CommandProgress_";

    public bool TryLoad(int identifier, out CommandProgressRecord record)
    {
        string json = PlayerPrefs.GetString(KEY_PREFIX + identifier, string.Empty);
        record = json.Length > 0 ? JsonUtility.FromJson<CommandProgressRecord>(json) : null;
        return record != null;
    }

    public void Save(CommandProgressRecord record)
    {
        PlayerPrefs.SetString(KEY_PREFIX + record.identifier, JsonUtility.ToJson(record));
        PlayerPrefs.Save();
    }

    public void Delete(int identifier)
    {
        PlayerPrefs.DeleteKey(KEY_PREFIX + identifier);
    }
}
```
```csharp
// 첫 씬에 들어가기 전에 한 번
CommandSystem.SetProgressStore(new PlayerPrefsProgressStore());
```
- `CommandProgressRecord` 의 필드를 **모두** 저장하고 그대로 돌려준다. 빠뜨리면 처음부터 시작하거나, 완료한 `Once` 그래프가 다시 시작된다.
- `TryLoad` 는 결과를 바로 돌려줘야 한다. 서버에 저장하는 게임은 기록을 미리 받아 두고 거기서 읽는다.
- 기록이 없거나 읽지 못하면 `false` 를 돌려준다. 그러면 처음부터 시작한다.

> **장면 메모** — 게임 코드가 무대 감독에게 번호표(identifier)를 건네면, 감독이 서고에서 대본(데이터)을 찾아 공연을 시작한다. 서고 정리 중(로딩 중)이면 번호표를 받아 두었다가 정리가 끝나면 시작.

---

## 14. 새 명령·조건 만들기 (프로그래머)

CommandSystem 에는 어느 게임에나 필요한 기본 명령 7개만 있다. 시간 대기, 말풍선, 적 소환처럼 게임마다 다른 명령은 프로젝트가 만든다. **CommandSystem 폴더의 코드는 고치지 않는다.**

### 14.1 순서
1. `Assets/Script/CommandSystemProject/CommandContextType.cs` 의 "프로젝트 값" 자리에 값을 추가한다.
2. `CommandContext` 를 상속한 `[Serializable]` 클래스를 만든다(전역 네임스페이스).
   - 위치는 **게임 코드 폴더**를 권장한다. 게임의 다른 코드를 자유롭게 쓸 수 있다.
   - `CommandSystemProject/` 에 두어도 되지만, 이 폴더는 CommandSystem 어셈블리에 포함되어 게임 코드를 참조할 수 없다.
3. 컴파일하면 그래프 창 노드 추가 메뉴에 **자동으로** 나타난다. 따로 등록할 곳은 없다. 메뉴 분류와 헤더 색은 "명령(파랑)" 이다.
4. 콘솔 에러가 0 인지 확인한다.

만든 명령을 지울 때는 그 명령을 쓰는 그래프에서 노드를 먼저 뺀다. 남아 있으면 Missing 노드가 된다.

### 14.2 반드시 지킬 규칙
| 규칙 | 이유 |
|---|---|
| **필드에 실행 중 값을 쓰지 않는다.** 직렬화 필드는 설정값만. | 같은 명령 인스턴스를 여러 흐름·여러 runner 가 동시에 공유한다. |
| 실행 중 값이 필요하면 `CommandContextState` 를 상속한 상태 클래스를 만들고 `CreateState()` 에서 반환한다. `Reset()` 에서 참조를 비운다. | runner 가 타입별로 풀링해 `execution.GetState<T>()` 로 준다. |
| 끝나면 `execution.Complete(port)` 를 **한 번** 호출한다. | 같은 노드에서 중복 호출은 무시된다. |
| 비동기 콜백에서는 진입 때의 `execution.Generation` 을 보관했다가 `execution.IsValid(generation)` 일 때만 `Complete` 한다. | 그 사이 노드를 떠났거나 정지·재사용된 흐름에 잘못 통지하지 않기 위해. |
| `OnStop` 에서 시작한 작업(코루틴, 구독 등)을 정리한다. | runner 정지, Join Any 로 중단될 때 불린다. |
| 콜백은 정적 캐시 델리게이트로 둔다(`static readonly Action<CommandExecution>`). | 부를 때마다 메모리를 할당하지 않기 위해. |
| 출력 포트가 여러 개면 `OutputPortCount` 와 `GetOutputPortName` 을 오버라이드한다. | 에디터 포트 생성·export 에 쓰인다. |
| `[SerializeReference]` 필드를 두면 `[ManagedReferenceType]` 을 붙인다. | 에디터에 타입 선택 버튼이 생긴다. |
| 그래프 변수를 쓰면 `CommandVariableReference` 필드를 두고, 타입별 값 필드에는 `[VariableTypeField(nameof(필드), 타입)]` 을 붙인다. | 변수 드롭다운과 타입별 값칸 표시. export 가 인덱스를 채운다. |
| 클래스 이름을 바꾸거나 다른 어셈블리로 옮길 때는 `[MovedFrom]` 을 붙인다. | `SerializeReference` 데이터는 타입 이름과 어셈블리 이름으로 저장되어, 그냥 바꾸면 Missing 노드가 된다. |

생명주기
```
흐름 도착 ─▶ OnEnter(e) ──(작업)──▶ e.Complete(port) ─▶ OnExit(e) ─▶ 다음 노드
                │
                └─ 중단(정지 / Join Any) ─▶ OnStop(e)
상태 객체는 OnExit / OnStop 이 끝난 뒤 풀로 돌아간다(두 메서드 안에서는 GetState 사용 가능).
```

### 14.3 예시 ① 즉시 끝나는 명령
```csharp
using System;
using UnityEngine;

/// <summary>로그를 남기고 바로 진행한다.</summary>
[Serializable]
public sealed class LogMessage : CommandContext
{
    [SerializeField] private string message;

    public override CommandContextType CommandContextType => CommandContextType.LogMessage; // enum 에 추가
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        Debug.Log(message);
        execution.Complete(0);
    }
}
```

### 14.4 예시 ② 외부 통지를 기다리는 명령
`SignalHub` 은 설명을 위한 **가상의** 게임 쪽 통지 지점이다. 실제로는 UI 버튼, 전투 이벤트 등 프로젝트 쪽 구현에 맞춘다.
```csharp
using System;
using UnityEngine;

/// <summary>지정 신호가 올 때까지 기다린다.</summary>
[Serializable]
public sealed class WaitSignal : CommandContext
{
    public sealed class State : CommandContextState
    {
        public CommandExecution execution;
        public int generation;

        public override void Reset()
        {
            execution = null;
            generation = 0;
        }
    }

    [SerializeField] private int signalId;

    public override CommandContextType CommandContextType => CommandContextType.WaitSignal;
    public override int OutputPortCount => 1;

    public override CommandContextState CreateState()
    {
        return new State();
    }

    public override void OnEnter(CommandExecution execution)
    {
        State state = execution.GetState<State>();
        state.execution = execution;
        state.generation = execution.Generation;
        SignalHub.Register(signalId, state);              // 가상의 API
    }

    public override void OnExit(CommandExecution execution)
    {
        SignalHub.Unregister(signalId, execution.GetState<State>());
    }

    public override void OnStop(CommandExecution execution)
    {
        SignalHub.Unregister(signalId, execution.GetState<State>());
    }

    /// <summary>SignalHub 이 신호를 받으면 호출한다.</summary>
    public static void OnSignal(State state)
    {
        if (state.execution.IsValid(state.generation))
        {
            state.execution.Complete(0);
        }
    }
}
```

### 14.5 예시 ③ 기다리는 명령
씬 준비 대기와 시간 대기는 대부분의 게임에 필요하다. 아래 코드를 그대로 쓰고 enum 에 `WaitEnterScene`, `WaitSeconds` 를 추가하면 된다.

| 기다리는 것 | 쓰는 API |
|---|---|
| 씬 준비 | `CommandSystem.IsSceneStarted`, `CommandSystem.RegisterSceneStartWaiter(execution)` |
| 시간(실시간) | `CommandSystem.WaitForSeconds(seconds, callback, execution)` → 핸들의 `StopOperation()` 으로 취소 |

```csharp
using System;

/// <summary>씬 준비가 끝날 때까지 기다린다. 이미 끝났으면 바로 진행한다.</summary>
[Serializable]
public sealed class WaitEnterScene : CommandContext
{
    public override CommandContextType CommandContextType => CommandContextType.WaitEnterScene;
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        if (CommandSystem.IsSceneStarted)
        {
            execution.Complete(0);
        }
        else
        {
            // 흐름이 정지되면 자동으로 무효가 되므로 OnStop 에서 뺄 필요가 없다.
            CommandSystem.RegisterSceneStartWaiter(execution);
        }
    }
}
```
```csharp
using System;
using UnityEngine;

/// <summary>지정한 시간(실시간)이 지나면 진행한다.</summary>
[Serializable]
public sealed class WaitSeconds : CommandContext
{
    private sealed class State : CommandContextState
    {
        public WaitForSecondsHandle handle;

        public override void Reset()
        {
            handle = null;
        }
    }

    private static readonly Action<CommandExecution> ON_WAIT_END = OnWaitEnd;

    [SerializeField, Min(0.0f)] private float second;

    public override CommandContextType CommandContextType => CommandContextType.WaitSeconds;
    public override int OutputPortCount => 1;

    public override CommandContextState CreateState()
    {
        return new State();
    }

    public override void OnEnter(CommandExecution execution)
    {
        execution.GetState<State>().handle = CommandSystem.WaitForSeconds(second, ON_WAIT_END, execution);
    }

    public override void OnStop(CommandExecution execution)
    {
        execution.GetState<State>().handle.StopOperation();
    }

    private static void OnWaitEnd(CommandExecution execution)
    {
        execution.Complete(0);
    }
}
```
- 시간 대기에 직접 코루틴을 만들지 않는다. `CommandSystem.WaitForSeconds` 가 씬의 코루틴과 대기 객체 풀을 쓴다.
- 클래스 이름을 `WaitForSeconds` 로 하면 `UnityEngine.WaitForSeconds` 를 가린다. 예시처럼 다른 이름을 권장한다.

### 14.6 되돌리기(Undo)
- 런타임 되돌리기 기능은 **없다**(2026-12-07 제거). 실행 결과를 되돌리지 못하고 위치만 옮기는 구조였기 때문이다.
- 이전 단계로 다시 가야 하는 진행(예: 잘못 고른 선택지 뒤 분기점으로 복귀)은 그래프에 되돌아가는 연결을 그려 만든다(루프 참고).

### 14.7 새 조건 만들기 (게임 상태 조회형)
1. 게임 코드 폴더에 `CommandCondition` 을 상속한 `[Serializable]` 클래스를 만든다. enum 에 추가할 것은 없다.
2. `Evaluate(CommandConditionContext context)` 에서 게임 상태를 읽어 bool 을 반환한다. 그래프 변수는 `context.GetBool/GetInt/GetFloat(index)` 로 읽는다.
3. 컴파일하면 Branch 의 조건 타입 목록에 자동으로 나타난다.
```csharp
using System;
using UnityEngine;

/// <summary>예시: 남은 적 수 비교. 실제 조회 코드는 프로젝트 구조에 맞춘다.</summary>
[Serializable]
public sealed class EnemyCountCondition : CommandCondition
{
    [SerializeField] private CommandCompareOperator compareOperator;
    [SerializeField] private int count;

    public override bool Evaluate(CommandConditionContext context)
    {
        int current = 0; // TODO: 게임 쪽에서 남은 적 수를 읽는다.
        int result = current.CompareTo(count);
        switch (compareOperator)
        {
            case CommandCompareOperator.Equal: return result == 0;
            case CommandCompareOperator.NotEqual: return result != 0;
            case CommandCompareOperator.Less: return result < 0;
            case CommandCompareOperator.LessOrEqual: return result <= 0;
            case CommandCompareOperator.Greater: return result > 0;
            case CommandCompareOperator.GreaterOrEqual: return result >= 0;
        }
        Debug.Assert(false, $"처리되지 않은 비교 연산자: {compareOperator}");
        return false;
    }
}
```
- 시작 조건도 같은 방식이다. `BeginCommandCondition` 을 상속하고 `IsBeginAble(CommandGraphData)` 를 구현한다. 완료 기록이 필요하면 `RequiresCompletionRecord` 를 `true` 로 둔다.

> **장면 메모** — 새 명령 만들기는 "새 직원 채용" 에피소드. 규칙 1번(필드에 실행 값 쓰지 않기)은 "공용 책상에 개인 물건 두지 말기, 개인 사물함(State)을 쓰기" 로 비유하면 전달이 쉽다.


---

## 15. 주의 사항과 알려진 제약

| 항목 | 영향 | 대처 |
|---|---|---|
| `CommandSystem.WaitForSeconds` 는 실시간 기준 | 일시정지 중에도 시간이 흐른다 | 게임 시간 기준이 필요하면 별도 명령을 만든다 |
| `NotifySceneStarted` 를 부르지 않는 씬 | 씬 준비를 기다리는 명령과 SavePoint 재개가 영원히 기다린다 | 부르거나, 그 씬의 그래프에서 씬 준비 대기 명령을 빼고 `SavePoint` 의 `Wait Scene On Resume` 을 끈다 |
| host 를 등록하지 않고 일시정지 사용 | Assert 후 예외 | 먼저 `SetHost` 를 부른다(13.5) |
| 일시정지를 풀지 않고 씬 전환 | 새 씬에서 건 일시정지가 동작하지 않고, 이전 핸들을 풀면 예외가 난다 | 씬을 나가기 전에 `StopOperation()` 을 부른다 |
| 일시정지 중 다른 코드가 게임 속도를 바꿈 | 일시정지가 풀리거나, 해제할 때 옛 속도로 돌아간다 | 게임 속도를 바꾸는 코드와 host 가 겹치지 않게 한다 |
| `RegisterDelayedPause` 를 같은 identifier 로 두 번 호출 | Assert | 먼저 앞의 핸들을 푼다 |
| 데이터 로드 실패 | 원인은 Addressables 가 콘솔에 오류로 남긴다. `IsDataLoaded` 가 계속 `false` 이고, 시작 요청은 `true` 를 반환하지만 실행되지 않는다 | CommandSystem 은 다시 시도하지 않는다. 콘솔 오류의 원인을 고친다 |
| 명령이 예외를 던짐 | 그 그래프는 씬을 나갈 때까지 멈춰 있고, 그동안 다시 시작할 수 없다. `OnStop` 이 불리지 않아 구독한 이벤트가 남을 수 있다. 이미 실행 중이던 다른 그래프는 계속 실행되지만, 데이터 로드나 씬 시작을 함께 기다리던 다른 그래프는 시작하거나 진행하지 못할 수 있다. 예외는 이 처리를 부른 게임 코드까지 나갈 수 있다 | 모듈은 명령의 예외를 잡아 복구하지 않는다. 예외가 난 뒤의 정상 동작은 기대하지 말고, 콘솔 오류를 보고 명령을 고친다 |
| 명령의 `OnStop` 이 예외를 던짐 | 씬을 나가는 처리(`OnExitScene`)가 중단되어 다른 그래프도 정리되지 않는다. 같은 예외가 계속 나면 다시 시도해도 실패해 씬을 옮기지 못할 수 있다 | `OnStop` 에서는 만들어지지 않았을 수 있는 값을 확인하고 쓴다 |
| 명령 클래스 이름 변경·삭제 | Missing 노드가 된다 | `[MovedFrom]` 을 붙이거나 노드를 먼저 뺀다 |
| `Utilites` 의 `EditorUtility` | 이 클래스를 참조하는 에디터 코드에서 `UnityEditor.EditorUtility` 를 가린다 | `UnityEditor.EditorUtility.SetDirty` 처럼 전체 이름을 쓴다 |
| 저장하지 않은 그래프의 파일이 밖에서 바뀜(git 되돌리기 등) | Unity 가 파일 내용으로 덮어써 저장하지 않은 편집이 사라진다. 열려 있는 창에는 바뀐 내용이 보인다 | 저장한 뒤 git 작업을 한다 |
| Play Mode 중 `_Data` 파일이 밖에서 바뀜(git 되돌리기 등) | 실행 중인 그래프가 읽는 데이터가 바뀌어 노드를 건너뛰거나 예외가 날 수 있다 | Play Mode 를 끝낸 뒤 git 작업을 한다 |
| 코드로 그래프 에셋을 고침 | 창이 변경을 감지하지 못한다 | `UnityEditor.EditorUtility.SetDirty(graph)` 호출 |
| Enter Play Mode 에서 Domain Reload 를 끔 | 이전 실행의 상태(실행 중인 그래프, 로드 여부)가 다음 Play 에 남는다 | Domain Reload 를 켜 둔다. 꺼야 하면 모듈에 정적 상태 초기화가 필요하다 |
| 진행 저장소를 바꿈 | 이전 저장소의 기록은 옮겨지지 않는다. 그래프 실행 중에 바꾸면 Assert | 첫 씬에 들어가기 전에 바꾼다(13.6) |

아직 고치지 않은 버그 중 일시정지와 관련된 BUG-04, 17 은 위 표의 "일시정지를 풀지 않고 씬 전환" 과 "일시정지 중 다른 코드가 게임 속도를 바꿈" 이다.

---

## 16. 자주 묻는 질문

**Q. 그래프를 고쳤는데 게임에서 바뀌지 않는다.**
툴바 상태가 "최신" 인지 확인한다. "export 필요" 면 Export 를 누른다. Play Mode 중에 저장했거나 자동 export 를 꺼 두면 저장만 되고 export 는 되지 않는다. "검증 오류" 면 오류를 먼저 고친다.

**Q. `CreateNewCommandBehaviour` 가 false 를 반환한다.**
콘솔을 본다. ① "등록된 데이터가 없습니다" → identifier 오타, export 누락, Addressables 라벨 누락. ② 로그 없이 false → 시작 조건(`Once`)으로 이미 완료된 그래프. ③ "OnEnterScene 을 부르기 전" → `OnEnterScene` 보다 먼저 호출함(2.3). "씬을 나온 뒤" → 씬을 옮기는 코드 뒤에서 호출함(13.1). ④ "이미 실행 중인 그래프" 경고 → 같은 그래프가 아직 끝나지 않음.

**Q. 튜토리얼이 처음부터 다시 시작된다.**
진행 정책이 `ResumeFromSavePoint` 인지, 지나간 SavePoint 가 있는지, 그래프를 고쳐 다시 export 해서 내용이 바뀌지 않았는지(콘솔 경고) 확인한다.

**Q. 튜토리얼을 테스트할 때마다 중간부터 시작된다.**
저장 파일(`persistentDataPath/CommandProgress/{identifier}.json`)을 지우거나 `ResetProgress` 를 호출한다. 테스트 중에는 정책을 `AlwaysFromStart` 로 두는 것도 방법이다.

**Q. Join 뒤의 노드가 실행되지 않는다.**
Join `All` 에 흐름이 덜 모인 것이다. 아직 진행 중인 갈래가 있으면 그 갈래를 기다리는 중이고, 갈래가 End 등으로 끝났다면 Join 뒤는 실행되지 않고 그래프가 완료된다. 한쪽만 와도 진행해야 하면 `Any` 로 바꾼다.

**Q. 같은 그래프를 동시에 두 번 실행해도 되나?**
안 된다. 실행 중인 그래프를 다시 시작하면 경고가 남고 `false` 를 반환하며, 실행 중이던 것은 계속된다. 끝난 뒤에는 다시 시작할 수 있다. 그래프의 마지막 명령이 자기 그래프를 다시 시작하는 것도 안 된다(아직 실행 중이다). 반복은 그래프 안에서 앞 노드로 되돌아가는 연결로 만든다(8.6).

**Q. 한 출력에서 두 노드로 동시에 보내고 싶다.**
출력 하나에는 연결 하나만 된다. `Parallel` 노드를 쓴다.

**Q. 노드 위치만 옮겼는데 저장이 무효가 되나?**
아니다. 위치는 데이터에 없으므로 `exportVersion` 이 오르지 않는다.

---

## 부록 A. 파일 구조

```
Assets/Script/CommandSystem/          모듈 (프로젝트에서 고치지 않는다)
├─ CommandSystem.cs              진입점: 씬 연결, 데이터 로드, runner 관리, 진행 저장, 대기/일시정지
├─ ICommandSystemHost.cs         프로젝트가 구현하는 인터페이스(일시정지, 씬 종료 처리)
├─ CommandFunctionHandles.cs     시간 대기·지연 일시정지 핸들
├─ CommandContext.cs             명령 기반 클래스
├─ BeginCommandCondition.cs      시작 조건 (+ OnceBeginCondition)
├─ ManagedReferenceTypeAttribute.cs / VariableTypeFieldAttribute.cs   에디터 표시용 표식
├─ Command/                      데이터: SavePoint, SetVariable
│  └─ Flow/                      흐름: Start, Branch, Parallel, Join, End
├─ Condition/                    CommandCondition, ConstantCondition, VariableCondition
├─ Graph/CommandGraphData.cs     런타임 데이터 (+ CommandProgressPolicy)
├─ Runtime/                      CommandGraphRunner, CommandExecution, CommandContextState, CommandGraphVariables
├─ Progress/                     ICommandProgressStore, CommandProgressRecord, JsonFileCommandProgressStore
└─ Editor/Graph/                 (에디터 전용)
   ├─ Data/                      CommandGraph, CommandGraphNode, CommandGraphEdge, CommandGraphVariable
   ├─ CommandGraphAnalysis / Validator / Exporter / SaveHook / BuildCheck / CommandGraphEditor(인스펙터)
   └─ View/                      그래프 창, 캔버스, 노드·포트·연결선, 조작기, 인스펙터·드로어, 클립보드, 디버그, USS

Assets/Script/CommandSystemProject/   프로젝트 몫 (프로젝트마다 만든다)
├─ CommandSystem.asmref          이 폴더를 CommandSystem 어셈블리에 포함
├─ CommandContextType.cs         명령 종류
└─ CommandResetFlag.cs           씬 종료 시 진행 처리 방식

함께 배포하는 폴더: Assets/Script/Addressable, Singleton, Utilites
```

---

## 부록 B. 이 저장소의 상태

모듈이 아니라 이 게임 프로젝트에만 해당하는 내용이다(2026-12-23 기준). 다른 프로젝트에서는 읽지 않아도 된다.

### B.1 연결 상태
| 할 일(2.3) | 이 저장소에서 부르는 곳 |
|---|---|
| `InitInstance()` | `GameManager.Awake` |
| `OnEnterScene` | `SceneInstance.PreLoad` |
| `NotifySceneStarted` | `SceneInstance.SetPreLoadState` 에서 `OnStart()` 가 끝난 뒤 |
| `OnExitScene` | `SceneInstance.Release` |
| `SetProgressStore` | 부르지 않는다. JSON 파일을 그대로 쓴다 |
| `SetHost` | **아직 없다.** 일시정지를 쓰려면 `GameTime.SetGameSpeed` 로 멈추고 재개하는 host 를 만들어 등록한다(13.5) |
| 뒤로가기 처리 | **아직 없다.** `Block Back Input` 을 켜도 달라지는 것이 없다 |
| 그래프 시작 | **아직 없다.** 게임 코드에서 `CreateNewCommandBehaviour` 를 부르는 곳이 없다 |

- 새 씬은 `SceneInstance` 를 상속하면 자동으로 연결된다.
- 씬은 반드시 `GameManager.LoadScene(sceneName)` 으로 옮긴다. 그래야 이전 씬의 `OnExitScene` 이 불린다. 다른 방법으로 옮기면 Assert 가 난다.

### B.2 주의
| 항목 | 영향 | 대처 |
|---|---|---|
| Title 씬은 `SetPreLoadState` 를 거치지 않는다 | `NotifySceneStarted` 가 불리지 않아, 씬 준비를 기다리는 명령과 SavePoint 재개가 영원히 기다린다 | Title 에서 쓰는 그래프는 씬 준비 대기 명령을 쓰지 않고, `SavePoint` 의 `Wait Scene On Resume` 을 끈다 |
| 로딩 중에는 게임 속도가 0 이다 | 이때 일시정지를 걸면 해제한 뒤에도 0 으로 돌아가 게임이 멈춘다 | 로딩이 끝난 뒤에 일시정지를 건다 |

### B.3 참고 자료
- 아직 고치지 않은 버그: 15장
- 버그별 재현 방법과 원인: `Claude_Log/2026-12-10/CommandGraph_QA_사용성_이상상황.md`. 이미 고친 버그도 표시 없이 섞여 있으니, 남은 버그는 15장의 번호로 찾는다. `Claude_Log/` 는 git 에 없어 작업한 PC 에만 있다
- 시험 코드: `AgentScripts/CommandGraph*Smoke.cs`
- 작업 기록: `Claude_Log/`

---

## 부록 C. 이미지화(만화) 구성안

나중에 이 문서를 만화·그림 자료로 옮길 때 쓰는 구성 초안이다. 각 에피소드는 위 장의 **장면 메모**를 펼친 것이다.

### C.1 비유 세트 (전 에피소드 공통)
| 시스템 요소 | 비유 | 그림 포인트 |
|---|---|---|
| 그래프 | 철도 노선도 | 격자 배경 위 역(노드)과 선로(연결선) |
| 흐름 (Execution) | 작은 기차 | 노선도 위를 달린다. Parallel 에서 여러 대로 나뉜다 |
| 명령 노드 (파랑) | 역무원 | 기차가 오면 일을 하고 "출발!" (Complete) |
| 흐름 노드 (보라) | 신호수·전철기 | Branch = 갈림길 레버, Parallel = 복선 분기, Join = 대기역, End = 종착역 |
| 데이터 노드 (초록) | 기록원 | SetVariable = 칠판에 쓰기, SavePoint = 체크포인트 깃발 |
| Missing 노드 (빨강) | 유령 역 | 이름이 바뀌어 사라진 역무원 |
| 그래프 변수 | 칠판 | 노선도 옆에 걸려 있다 |
| 검증기 | 검표원 | 빨간 딱지(오류) / 노란 딱지(경고) |
| Export | 인쇄소 | 노선도를 실행용 시간표(데이터)로 찍어낸다 |
| 빌드 전 검사 | 출발 전 점검반 | 낡은 시간표가 있으면 출발 금지 |
| CommandSystem | 관제실 | 번호표(identifier)를 받아 운행 시작 |
| 진행 저장소 | 운행 일지 | 마지막 깃발 위치를 적어 둔다 |

### C.2 에피소드 구성
| # | 제목(가제) | 다룰 내용 | 매뉴얼 장 |
|---|---|---|---|
| 1 | 노선도가 생겼다 | 3단계 흐름(그리기·인쇄·운행) | 1 |
| 2 | 첫 노선 개통 | 그래프 만들기 → 노드 잇기 → 저장 | 4 |
| 3 | 관제실 사용법 | 그래프 창 화면, 조작, 노드 색과 테두리 | 5 |
| 4 | 역무원 도감 | 기본 노드 7종 카드 | 6 |
| 5 | 칠판과 갈림길 | 그래프 변수, Branch, 조건 | 7 |
| 6 | 기차가 나뉘고 다시 만난다 | Parallel / Join All·Any, 타임아웃, 병렬 구간 규칙 | 8 |
| 7 | 깃발을 꽂아라 | SavePoint, 진행 정책, 재 export 시 무효, ResetProgress | 9 |
| 8 | 검표원과 점검반 | 검증 오류·경고, Export, 빌드 전 검사 | 10, 11 |
| 9 | 실시간 관제 화면 | Play Mode 디버그 | 12 |
| 10 | 관제실에 번호표 내기 | 게임 코드에서 시작, 뒤로가기 막기, 일시정지 | 13 |
| 11 | 새 역무원 채용 | 새 명령·조건 만들기, 공용 책상 vs 개인 사물함(State), 세대 번호 확인 | 14 |
| 12 | 새 도시에 철도 놓기 | 다른 프로젝트에 설치하기 | 2 |
| 13 | 알려진 함정 모음 | 주의 사항, FAQ | 15, 16 |

### C.3 그릴 때 정확해야 하는 사실 (오해 방지)
- 출력 포트 하나에는 선이 **하나만** 나간다. 한 출력에서 두 갈래로 그리면 틀린 그림이다(갈래는 Parallel 로만).
- 입력 포트는 노드당 하나지만 여러 선이 **들어올** 수 있다.
- Join Any 는 **같은 Parallel 에서 나온** 기차만 멈춘다. 다른 노선의 기차는 멈추지 않는다.
- SavePoint 깃발은 복선 구간(Parallel ~ Join) 안에 꽂을 수 없다.
- 기차가 끝 선로(연결 없는 출력)에 닿으면 그 기차는 운행 종료다. End 역은 "명시적인 종착역 표지판" 이다.
- 노선도(그래프)는 운행에 직접 쓰이지 않는다. 운행은 인쇄된 시간표(데이터)로만 한다.
