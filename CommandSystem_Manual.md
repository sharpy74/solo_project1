# CommandSystem 사용 매뉴얼

> 대상: Unity 6000.3.29f1 / 브랜치 `CommandSystemRefactor` (1~6단계 구현 완료, 2026-11-29 기준)
> 근거 자료: `Assets/Script/CommandSystem/` 코드, `CommandGraph_Design.md`(설계 기준), `Claude_Log/2026-11-29/`(단계별 작업 기록)
> 이 문서는 나중에 만화·그림 자료로 옮길 것을 고려해 장마다 **장면 메모**를 달았다. 부록 B 에 전체 에피소드 구성안이 있다.

---

## 목차
1. CommandSystem 한눈에 보기
2. 왜 이렇게 만들었나 (설계 기조)
3. 핵심 용어
4. 빠른 시작: 첫 그래프 만들고 실행하기
5. 그래프 창 사용법
6. 노드 레퍼런스
7. 조건과 그래프 변수
8. 흐름 패턴 레시피
9. 진행 저장과 재개
10. Export 와 빌드
11. 검증 메시지 사전
12. 게임 코드에서 사용하기 (프로그래머)
13. 새 명령·조건 만들기 (프로그래머)
14. Play Mode 디버그
15. 주의 사항과 알려진 제약
16. 자주 묻는 질문
- 부록 A. 파일 구조
- 부록 B. 이미지화(만화) 구성안

---

## 1. CommandSystem 한눈에 보기

CommandSystem 은 튜토리얼, 연출, 이벤트 시퀀스처럼 **"무엇을 어떤 순서로 할지"** 를 노드 그래프로 그려서 실행하는 시스템이다.
블루프린트처럼 노드를 잇고, 분기(Branch)와 병렬(Parallel)까지 표현할 수 있다.

작업은 세 단계로 흘러간다.

```
 ① 그리기 (에디터)            ② 내보내기 (Export)             ③ 실행 (런타임)
┌──────────────────┐        ┌──────────────────────┐        ┌───────────────────────────┐
│ CommandGraph     │ ─────▶ │ CommandGraphData     │ ─────▶ │ CommandSystem             │
│ (편집용 .asset)   │ Export │ (실행용 _Data.asset)  │ 로드   │  └ CommandGraphRunner     │
│ 노드 위치·연결    │        │ 실행에 필요한 배열만   │        │     └ CommandExecution(흐름)│
└──────────────────┘        └──────────────────────┘        └───────────────────────────┘
   데이터 작업자가 편집        저장하면 자동 생성/갱신          게임 코드가 identifier 로 시작
                              Addressables 라벨 CommandData
```

- 데이터 작업자는 ①만 하면 된다. 저장하면 ②가 자동으로 된다.
- 프로그래머는 ③에서 `CommandSystem.CreateNewCommandBehaviour(identifier)` 를 부르고, 필요한 명령 노드를 코드로 추가한다.

> **장면 메모** — 작가(데이터 작업자)가 설계도(그래프)를 그린다 → 인쇄소(Export)가 실행용 대본(데이터)을 찍어낸다 → 무대 감독(CommandSystem)이 대본을 받아 배우(흐름)를 무대에 올린다.

---

## 2. 왜 이렇게 만들었나 (설계 기조)

자세한 근거는 `CommandGraph_Design.md` 에 있다. 사용자 입장에서 알아 둘 원칙만 정리한다.

| 원칙 | 의미 | 사용자에게 주는 영향 |
|---|---|---|
| **편집용과 실행용 분리** | 그래프 에셋(`CommandGraph`)은 에디터 전용이다. 런타임은 export 된 데이터(`CommandGraphData`)만 읽는다. | 그래프를 고치면 반드시 export 되어야 게임에 반영된다(저장 시 자동). 노드 위치 같은 편집 정보는 빌드에 들어가지 않는다. |
| **에셋은 런타임에 절대 수정하지 않는다** | 실행 상태는 runner 와 흐름(execution)이 가진다. | 같은 그래프를 동시에 여러 번 실행할 수 있다. Play Mode 중에 에셋이 오염되지 않는다. |
| **노드 ID + 포트 기반 흐름** | 예전의 "리스트 인덱스로 다음 칸 이동" 대신 "이 노드의 이 출력이 저 노드로" 를 저장한다. | 분기·병렬·합류를 그릴 수 있다. YAML 머지 충돌에도 연결이 덜 깨진다. |
| **정식 API 로 직접 구현** | GraphView 나 Graph Toolkit 같은 실험·교체 중인 유니티 그래프 도구를 쓰지 않고 UI Toolkit 정식 API 로 만들었다. | 유니티 버전이 올라가도 에디터가 갑자기 깨질 위험이 낮다. |
| **실수는 편집 단계에서 잡는다** | 검증기가 그래프를 상시 검사하고, 오류가 있으면 export 를 막고, 빌드 전에 최신 여부를 다시 검사한다. | 오류가 있는 그래프는 게임에 들어가지 않는다. 빌드가 막히면 11장의 메시지를 보고 고친다. |
| **할당을 줄인다** | 흐름·상태 객체는 풀링하고, 변수는 이름이 아니라 타입별 인덱스 배열로 다룬다. | 명령을 새로 만들 때 이 규칙을 따라야 한다(13장). |

> **장면 메모** — 옛 방식: 한 줄짜리 할 일 목록(리스트)을 넘기는 사람. 새 방식: 철도 노선도처럼 갈림길·복선이 있는 지도를 펼친다.

---

## 3. 핵심 용어

| 용어 | 코드 이름 | 설명 |
|---|---|---|
| 그래프 | `CommandGraph` | 편집용 에셋. 노드, 연결, 변수, 설정을 담는다. `Create > Command Context > Command Graph` 로 만든다. |
| 데이터 | `CommandGraphData` | 실행용 에셋. 그래프 옆에 `{그래프이름}_Data.asset` 으로 생긴다. 직접 고치지 않는다. |
| 식별자 | `identifier` (int) | 게임 코드가 그래프를 찾는 번호. 프로젝트 안에서 겹치면 안 된다. 새 그래프는 기존 그래프 최대값 + 1 로 자동 지정된다(생성 시 1회). |
| Start 노드 | `Start` | 그래프를 만들면 처음부터 있는 시작 노드(ID 1). 추가·삭제·복사할 수 없고 입력 포트가 없다. 기본 진입 노드다. |
| 노드 / 명령 | `CommandContext` | 그래프의 칸 하나. "N초 기다리기", "변수 바꾸기" 같은 동작 하나를 한다. |
| 포트 | — | 노드의 연결 지점. 입력 포트는 노드당 1개, 출력 포트는 노드 종류에 따라 0~N개. |
| 연결 | `CommandGraphEdge` | 출력 포트 → 다른 노드의 입력. **출력 포트 하나에는 연결 하나만** 둘 수 있다. |
| 진입 노드 | `entryNodeId` | 그래프가 시작되는 노드. 초록 테두리로 표시된다. 기본은 Start. 디버깅용으로 다른 노드로 바꿀 수 있지만 빌드에는 Start 만 허용된다. |
| 흐름 | `CommandExecution` | 그래프 위를 이동하는 "실행 지점" 하나. Parallel 을 지나면 여러 개로 늘어난다. |
| runner | `CommandGraphRunner` | 그래프 한 번의 실행. 흐름들과 그래프 변수 값을 가진다. |
| 그래프 변수 | `CommandGraphVariable` | 그래프 안에서만 쓰는 Bool / Int / Float 값(블랙보드). |
| 병렬 구간 | — | `Parallel` 부터 그 짝 `Join` 까지. |
| 진행 정책 | `CommandProgressPolicy` | 다시 시작할 때 처음부터인지(`AlwaysFromStart`), 저장 지점부터인지(`ResumeFromSavePoint`). |
| SavePoint | `SavePoint` | 진행 위치와 변수 값을 저장하는 노드. |
| 진행 저장소 | `ICommandProgressStore` | 저장 위치·완료 기록을 보관하는 곳. 현재는 JSON 파일(`persistentDataPath/CommandProgress/{identifier}.json`). |

> **장면 메모** — 흐름(Execution)을 노선도 위를 달리는 작은 기차로 그리면 이후 모든 장이 쉬워진다. Parallel = 기차가 여러 대로 나뉨, Join = 역에서 서로를 기다림, End = 종착역.

---

## 4. 빠른 시작: 첫 그래프 만들고 실행하기

"씬 준비가 끝나면 2초 기다렸다가 끝나는" 그래프를 만든다.

### 4.1 그래프 에셋 만들기
1. Project 창에서 원하는 폴더(예: `Assets/ScriptableObects/CommandSystem/`)를 우클릭한다.
2. `Create > Command Context > Command Graph` 를 고른다. 이름을 정한다(예: `Tutorial_Battle01`).
3. 에셋을 **더블클릭**하면 그래프 창이 열린다. 인스펙터의 **"그래프 열기"** 버튼으로도 열 수 있다.
   - 새 그래프에는 **Start** 노드(진입 노드, 초록 테두리)가 이미 있다. 아직 아무것도 잇지 않았으므로 "Start 가 연결되지 않아…" **경고** 1개가 보인다. 오류가 아니므로 저장·export 는 된다.

### 4.2 노드 놓고 잇기
1. `Start` 의 출력 포트(Next)를 빈 곳으로 드래그해 놓는다. 노드 생성 메뉴에서 `WaitEnterScene` 을 고르면 자동으로 연결된다.
   - 캔버스 빈 곳을 우클릭 → **노드 추가** (또는 `Space`) 로 만든 뒤 포트를 드래그해 이어도 된다.
2. 같은 방법으로 `WaitEnterScene` 뒤에 `WaitForSeconds` 를 잇는다. 오른쪽 인스펙터에서 `Second` 를 `2` 로 바꾼다.
3. 마지막 노드의 출력은 비워 둬도 된다(연결 없는 출력 = 흐름 종료). 명시하고 싶으면 `End` 를 잇는다.

### 4.3 그래프 설정
1. 진입 노드는 기본으로 Start 다. 따로 지정할 필요가 없다.
   - 디버깅할 때 특정 노드부터 바로 실행해 보고 싶으면 그 노드를 우클릭 → **진입 노드로 지정**. 빌드 전 검사는 진입 노드가 Start 가 아니면 빌드를 막으므로 끝나면 Start 로 되돌린다. 진입 노드를 지우면 자동으로 Start 로 돌아간다.
2. 오른쪽 설정 패널의 **식별자**는 새 그래프를 만들 때 기존 최대값 + 1 로 자동으로 들어가 있다. 게임 코드에서 쓸 번호로 바꿔도 된다(겹치면 오류).
   - 샘플 그래프가 `90001` 을 쓰고 있어 자동 번호가 그 뒤로 붙는다. 팀에서 번호 대역을 정해 두면 좋다.

### 4.4 저장과 Export
1. 툴바 **저장** 을 누른다. "저장 시 자동 export" 가 켜져 있으면 같은 폴더에 `Tutorial_Battle01_Data.asset` 이 생긴다.
2. 툴바 오른쪽 상태가 **"최신 (exportVersion N)"** 이면 끝이다.
   - "검증 오류 n건 — export 불가" 면 오른쪽 아래 **검증 결과** 목록을 클릭해 해당 노드로 이동해 고친다(11장).

### 4.5 게임에서 실행 (프로그래머)
```csharp
// 씬의 SceneInstance.PreLoad 이후라면 어디서든 호출할 수 있다.
CommandSystem.CreateNewCommandBehaviour(1001);
```
자세한 호출 규칙은 12장.

> **장면 메모** — 4컷: ① 빈 캔버스에 우클릭 ② 노드 두 개를 선으로 잇기 ③ 초록 테두리(진입) + 식별자 입력 ④ 저장 → 상태 표시가 "최신" 으로 바뀌며 반짝.

---

## 5. 그래프 창 사용법

### 5.1 화면 구성
```
┌───────────────────────────────────────────────────────────────────────────┐
│ [저장][검증][Export][전체 보기]          디버그: …     상태: 최신 (exportVersion 3) │ ← 툴바
├──────────────────────────────────────────────┬────────────────────────────┤
│                                              │ 노드 인스펙터 (#3 Wait For…) │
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
| 헤더 **파랑** | 명령 노드 (`WaitForSeconds`, `WaitEnterScene`, 새로 만든 명령) |
| 헤더 **보라** | 흐름 노드 (`Start`, `Branch`, `Parallel`, `Join`, `End`) |
| 헤더 **초록** | 데이터 노드 (`SavePoint`, `SetVariable`) |
| 헤더 **빨강** + "Missing" | 클래스를 찾을 수 없는 노드(이름 변경·삭제). 15장 참고 |
| 테두리 초록 | 진입 노드 |
| 테두리 노랑 / 빨강 | 경고 / 오류가 있는 노드. 헤더 배지에 "오류 n / 경고 n" 표시, 마우스를 올리면 내용 |
| 테두리 하늘색 | 선택됨. 선택 노드에 붙은 연결선도 굵게 강조 |
| 테두리 연두 + "실행 중" 배지 | Play Mode 에서 흐름이 지금 이 노드에 있음(14장) |

테두리가 여러 개 해당하면 **실행 중 > 선택 > 오류 > 경고 > 진입** 순으로 보인다.

> **장면 메모** — 노드를 색깔 옷을 입은 캐릭터로: 파랑(일꾼, 명령), 보라(교통정리 요원, 흐름), 초록(기록원, 데이터), 빨강(유령, Missing).

---

## 6. 노드 레퍼런스

`CommandContextType` 의 값 순서대로 정리했다. 모든 노드에는 공통 설정 **Context Flag** 가 있다(6.9).

### 6.1 WaitEnterScene — 씬 준비 대기 (명령)
| 항목 | 내용 |
|---|---|
| 출력 | 1 (Next) |
| 설정 | 없음 |
| 동작 | 씬의 기초 로드·생성(`SceneInstance.OnStart`)이 끝날 때까지 기다린다. 이미 끝났으면 바로 진행한다. |
| 용도 | 로딩 중에 튜토리얼 말풍선이 갑자기 뜨는 것을 막는다. 그래프 첫 노드로 두는 것을 권장한다. |
| 주의 | Title 씬은 현재 `OnStart` 완료 통지를 하지 않아 이 노드가 영원히 기다린다(15장). |

### 6.2 WaitForSeconds — 시간 대기 (명령)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Second` (0 이상) |
| 동작 | 지정한 시간이 지나면 진행한다. **실시간 기준**이라 게임 일시정지(GameSpeed 0) 중에도 시간이 흐른다. |
| 주의 | 클래스 이름이 `UnityEngine.WaitForSeconds` 와 같다. 프로그래머는 유니티 쪽을 쓸 때 `UnityEngine.WaitForSeconds` 로 전체 이름을 쓴다. |

### 6.3 SavePoint — 진행 저장 (데이터)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Wait Scene On Resume` (기본 켬) |
| 동작 | 지나갈 때 "여기까지 왔다" 와 그래프 변수 값을 저장하고 바로 진행한다. 진행 정책이 `ResumeFromSavePoint` 일 때만 저장한다. |
| 재개 | 다음 실행이 이 노드부터 시작한다. `Wait Scene On Resume` 이 켜져 있으면 씬 준비가 끝날 때까지 기다린 뒤 진행한다. |
| 제약 | **병렬 구간(Parallel ~ Join) 안에는 둘 수 없다**(검증 오류). |
자세한 내용은 9장.

### 6.4 SetVariable — 변수 바꾸기 (데이터)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Variable`(그래프 변수 드롭다운), `Operation`(`Assign` 대입 / `Add` 더하기), 값 |
| 동작 | 변수 값을 바꾸고 바로 진행한다. 값 입력칸은 고른 변수의 타입(Bool/Int/Float)에 맞는 것만 보인다. |
| 제약 | Bool 변수에는 `Add` 를 쓸 수 없다. 빼기는 `Add` 에 음수를 넣는다. |

### 6.5 Branch — 분기 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 2 (True / False) |
| 설정 | `Condition` (타입 선택 버튼으로 조건 종류를 고른다. 7장) |
| 동작 | 흐름이 도착한 순간 조건을 **한 번** 평가해 한쪽으로만 진행한다. |
| 제약 | 조건이 비어 있으면 검증 오류. |

### 6.6 Parallel — 병렬 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | `Flow Count` 개 (Flow 0, Flow 1, …), 최소 2 |
| 동작 | 출력 포트마다 새 흐름을 만든다. 이렇게 생긴 흐름들은 서로 "형제" 가 된다. |
| 짝 Join | 각 분기에서 처음 만나는 Join 이 자동으로 짝이 된다. 짝까지가 병렬 구간이다. |
| 제약 | 구간 안에 SavePoint 금지. 구간 안에서 Branch 갈래를 다시 모으는 Join 을 따로 쓰면 짝이 모호해진다 → 각 갈래를 짝 Join 에 **직접** 연결한다(8.5). |
| 팁 | Flow Count 를 줄이면 범위 밖 포트의 연결은 자동으로 정리된다(별도 Undo 단계 "끊어진 연결 정리"). |

### 6.7 Join — 합류 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 1 |
| 설정 | `Mode` — `All` / `Any` |
| `All` | 짝 Parallel 의 모든 분기가 도착하면 흐름 1개로 합쳐 진행한다. |
| `Any` | 처음 도착한 흐름으로 바로 진행하고, **같은 Parallel 에서 나온 나머지 형제 흐름은 정지**한다. 무관한 다른 병렬 흐름은 건드리지 않는다. |
| 짝 없는 Join | Parallel 짝이 없으면 "단순 합류" 다. Branch 의 두 갈래를 모을 때 쓴다. 이때는 **`Any` 를 쓴다**(`All` 은 한쪽만 도착해 멈출 수 있어 경고). |
| 루프 | 발동 후 도착 수가 0 으로 초기화되므로 같은 Join 을 루프에서 다시 지나가도 된다. |

### 6.8 End — 흐름 종료 (흐름)
| 항목 | 내용 |
|---|---|
| 출력 | 0 |
| 동작 | 이 흐름을 끝낸다. 연결 없는 출력도 흐름 종료로 취급되므로, "여기서 끝" 을 눈에 보이게 표시하는 용도다. |
| 그래프 완료 | 모든 흐름이 끝나면 그래프가 완료된다. |

### 6.8-1 Start — 그래프 시작 (흐름)
| 항목 | 내용 |
|---|---|
| 입력 / 출력 | 입력 없음 / 1 (Next) |
| 설정 | 없음(Context Flag 도 표시하지 않는다) |
| 동작 | 진입하면 바로 출력으로 진행한다. 실행 이력에 남지 않으므로 첫 노드에서 Undo 해도 Start 로 돌아가지 않는다. |
| 제약 | 그래프를 만들 때 ID 1 로 1개만 생긴다. 생성 메뉴에 없고, 삭제·복사·잘라내기·복제 대상에서 빠진다(전체 선택 후 삭제해도 남는다). |
| 미연결 | 진입 노드가 Start 인데 출력이 비어 있으면 실행 즉시 그래프가 완료된다(경고 표시). 시작 조건이 `Once` 면 이때도 완료 기록이 남으니 주의한다. |

### 6.9 공통 설정: Context Flag
| 플래그 | 의미 |
|---|---|
| `MoveNextImmediate` | 노드에 진입하자마자 다음으로 진행한다. 명령이 시작만 하고 결과를 기다리지 않게 할 때 쓴다(예: 연출 재생을 걸어 두고 바로 다음 노드로). 출력 0 번 포트로 간다. |
| `BlockBackspace` | 되돌리기(Undo) 차단용으로 남아 있는 플래그다. **현재 런타임에서 참조하는 곳이 없다**(동작하지 않음). |

> **장면 메모** — 노드 도감 페이지 형식이 잘 어울린다. 노드마다 "출력 포트 수 / 하는 일 / 금지 사항" 3칸 카드.

---

## 7. 조건과 그래프 변수

### 7.1 그래프 변수 선언
1. 설정 패널 → **그래프 변수 → 변수 목록** 에서 `+` 로 추가한다.
2. 이름, 타입(`Bool` / `Int` / `Float`), 초기값을 정한다. 이름은 비어 있거나 겹치면 안 된다.
3. 노드에서는 이름 드롭다운으로 고른다. 변수를 지우거나 이름·타입을 바꾸면 그 변수를 쓰던 노드가 빨갛게 표시된다(검증 오류). 드롭다운으로 다시 골라 준다.

알아 둘 점
- 값은 runner(그래프 실행 1회)마다 따로 있다. 같은 그래프를 두 번 동시에 실행해도 서로 섞이지 않는다.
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

- 게임 상태(플레이어 HP 비율, 남은 적 수, 특정 튜토리얼 완료 여부 등)를 직접 보는 조건은 아직 없다. 필요하면 프로그래머가 추가한다(13.3). 추가하면 타입 선택 목록에 자동으로 나타난다.
- 조건은 현재 1개만 둔다. AND/OR 가 필요해지면 `AllCondition` / `AnyCondition` 을 추가하는 방향으로 확장한다(설계 문서 5.5).

### 7.3 그래프 시작 조건
설정 패널 **시작 조건 → 조건**

| 값 | 의미 |
|---|---|
| `None` | 언제나 시작할 수 있다. |
| `OnceBeginCondition` | 한 번 끝까지 완료한 그래프는 다시 시작하지 않는다. 완료 기록은 진행 저장소에 남는다. 진행 정책과 상관없이 완료 기록은 저장된다. |

> **장면 메모** — 그래프 변수 = 그래프 옆에 걸린 칠판(블랙보드). SetVariable 은 칠판에 쓰는 사람, VariableCondition 은 칠판을 읽고 갈림길 표지판을 돌리는 사람.

---

## 8. 흐름 패턴 레시피

### 8.1 순차 실행
```
[WaitEnterScene] → [명령 A] → [명령 B] → [End]
```

### 8.2 조건 분기 후 다시 합치기
```
                ┌─True──▶ [명령 A] ─┐
[Branch] ───────┤                   ├──▶ [Join (Any)] → [다음]
                └─False─▶ [명령 B] ─┘
```
- 짝 없는 Join 이므로 **`Any`** 로 둔다. `All` 이면 한쪽 길만 오기 때문에 영원히 기다릴 수 있다(경고).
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
             ┌─Flow 0─▶ [입력 대기 명령] ─┐
[Parallel] ──┤                            ├──▶ [Join (Any)] → [다음]
             └─Flow 1─▶ [WaitForSeconds 10]┘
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
- 루프 안에 **기다리는 명령이 없으면** 한 프레임 안에서 계속 돈다. 한 프레임에 노드 진입이 4096 회를 넘으면 무한 루프로 보고 Assert 후 그 실행을 중단한다.

### 8.7 중첩 병렬
- 병렬 구간 안에 Parallel 을 또 넣을 수 있다. 안쪽 Parallel 도 **자기 짝 Join** 을 가져야 한다. 안쪽 흐름이 바깥 Join 에 바로 도착하면 오류다.
- Parallel 구간 안에서 같은 Parallel 로 되돌아가는 루프는 오류다.

### 8.8 튜토리얼 체크포인트
```
[WaitEnterScene] → [1단계 안내…] → [SavePoint] → [2단계 안내…] → [SavePoint] → [3단계…] → [End]
```
- 진행 정책을 `ResumeFromSavePoint` 로 둔다. 중간에 게임을 껐다 켜도 마지막 SavePoint 부터 다시 시작한다.

> **장면 메모** — 레시피는 "요리책" 콘셉트. 8.4 타임아웃은 두 기차가 경주해서 먼저 도착한 쪽만 역을 통과하고, 진 기차는 차고로 돌아가는 장면.

---

## 9. 진행 저장과 재개

### 9.1 진행 정책 (설정 패널 → 진행)
| 정책 | 저장 | 다음 시작 위치 |
|---|---|---|
| `AlwaysFromStart` | 저장하지 않는다 | 항상 진입 노드 |
| `ResumeFromSavePoint` | SavePoint 를 지날 때 위치 + 변수 값 저장 | 마지막 SavePoint. 저장이 없으면 진입 노드 |

`Reset Flag` 는 현재 `None` 만 있다(나중에 씬 종료 시 처리 방식을 넣기 위한 확장 지점).

### 9.2 상황별 동작
| 상황 | 결과 |
|---|---|
| SavePoint 를 지남 (`ResumeFromSavePoint`) | `{identifier}.json` 에 위치·변수 저장 |
| 씬이 바뀜 (실행 도중) | 실행 중인 그래프는 정지만 한다. 저장된 진행은 그대로 남는다 |
| 그래프를 끝까지 완료 (`ResumeFromSavePoint`) | 저장을 지운다 → 다음은 처음부터 |
| 그래프를 끝까지 완료 (시작 조건 `Once`) | 완료 기록만 남긴다 → 다시 시작 요청해도 시작하지 않음 |
| 게임 코드가 `ResetProgress(identifier)` 호출 | 저장·완료 기록을 지운다 → 다음은 처음부터 (예: 전투 튜토리얼 패배 후 처음부터) |
| 그래프를 고쳐 다시 export 됨 | `exportVersion` 이 달라져 저장 위치를 믿을 수 없으므로 경고 후 처음부터 |
| 저장 파일이 깨졌거나 읽기 실패 | 경고/에러 로그 후 "저장 없음" 으로 보고 처음부터 |
| 저장된 변수 개수가 데이터와 다름 | 경고 후 처음부터 |

### 9.3 알아 둘 점
- **그래프를 수정해 export 하면 기존 저장은 무효가 된다.** 출시 후 튜토리얼 그래프를 고칠 때는 이 점을 감안한다. 노드 위치만 옮긴 경우는 데이터가 바뀌지 않아 버전도 그대로다.
- 재개 직후에는 Undo 이력이 비어 있다. 재개한 SavePoint 이전으로는 되돌릴 수 없다.
- 저장 파일 위치: `Application.persistentDataPath/CommandProgress/{identifier}.json`. 에디터에서 테스트를 초기화하려면 이 파일을 지우거나 `ResetProgress` 를 부른다.
- 진행 저장소는 인터페이스(`ICommandProgressStore`)로 분리되어 있어, 나중에 정식 세이브 시스템이 생기면 구현체만 교체한다.

> **장면 메모** — SavePoint 는 등산로의 깃발. 다음 날 다시 오면 마지막 깃발에서 출발. 그런데 등산로 지도가 바뀌면(재 export) 관리인이 "지도가 바뀌어서 처음부터 가세요" 라고 안내.

---

## 10. Export 와 빌드

### 10.1 export 되는 시점
| 방법 | 설명 |
|---|---|
| 저장 시 자동 | 설정 패널 "저장 시 자동 export" 가 켜져 있으면(기본) 그래프를 저장할 때 함께 export 된다. 검증 오류가 있어도 그래프 저장은 되지만 export 는 되지 않고 에러 로그가 남는다. |
| 툴바 Export | 검증 → 오류가 있으면 중단하고 목록 표시 → 데이터 갱신. |
| 메뉴 `Utilities/Command Graph/Export All` | 프로젝트의 모든 그래프를 한 번에 export (빌드 검사 제외 그래프는 건너뜀). |

### 10.2 export 결과
- 그래프와 같은 폴더에 `{그래프이름}_Data.asset` 이 생긴다. 이후에는 **같은 파일을 덮어써서 GUID 를 유지**한다(참조가 깨지지 않음).
- Addressables 그룹 `CommandData`(없으면 자동 생성)에 등록되고 라벨 `CommandData` 가 붙는다. 런타임은 이 라벨로 데이터를 모두 로드한다.
- 내용이 바뀌었을 때만 `exportVersion` 이 1 오른다. 노드 위치만 옮기는 등 실행에 영향 없는 변경은 "UpToDate" 로 처리된다.
- 데이터 에셋은 직접 고치지 않는다. 고치려면 그래프를 고치고 다시 export 한다.

### 10.3 빌드 전 검사
빌드를 시작하면 모든 그래프를 검사하고, 문제가 있으면 **빌드를 중단**한다.

| 검사 | 메시지 예 |
|---|---|
| 검증 오류 | `…: 검증 오류` |
| 진입 노드가 Start 가 아님(디버깅용 진입 지정이 남음) | `…: 진입 노드가 Start 가 아닙니다(현재 N). 디버깅용 진입 지정을 Start 로 되돌리세요.` |
| Start 가 연결되지 않음 | `…: Start 가 연결되지 않았습니다.` |
| export 된 데이터가 없음 | `…: export 된 데이터가 없습니다.` |
| 그래프가 데이터보다 최신 | `…: export 필요(그래프가 데이터보다 최신입니다).` |
| identifier 중복 | `…: 데이터 identifier N 가 … 와 중복됩니다.` |
| Addressables 라벨 없음 | `…: Addressables 라벨 'CommandData' 이 지정되지 않아 런타임에 로드되지 않습니다.` |

- 대처: `Utilities/Command Graph/Export All` 을 실행하거나 오류를 고친다.
- 빌드 없이 미리 확인: `Utilities/Command Graph/Check Export State`.
- 샘플·작업 중 그래프는 설정 패널 **빌드 검사 제외** 를 켜 둔다. 빌드 검사와 Export All 에서 빠진다(개별 Export 는 가능). 커밋된 샘플 `Samples/SampleCommandGraph.asset`(identifier 90001)이 이 설정을 쓴다.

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
| Parallel 구간 안에서 같은 Parallel 로 되돌아오는 순환이 있습니다. | | 루프를 구간 밖으로 뺀다 |
| 짝 Join 이 없는 중첩 Parallel 의 흐름이 바깥 구간의 Join 에 도착합니다. | 안쪽 Parallel 에 Join 이 없음 | 안쪽 Parallel 에 짝 Join 을 만든다(8.7) |

### 11.2 경고
| 메시지 | 의미 | 권장 |
|---|---|---|
| 진입 노드에서 도달할 수 없는 노드입니다. | 어디에서도 연결되지 않은 노드. Start 자신은 지울 수 없으므로 진입을 옮겨도 이 경고를 내지 않는다 | 연결하거나 지운다 |
| Start 가 연결되지 않아 실행하면 바로 완료됩니다(…). | 진입이 Start 인데 출력이 비어 있음(새 그래프 직후, 또는 진입 노드를 지워 Start 로 돌아감) | Start 를 첫 노드에 잇는다 |
| 짝 Parallel 이 없는 Join All 은 … 멈출 수 있습니다(Join Any 권장). | Branch 갈래 합류에 `All` 을 씀 | `Any` 로 바꾼다 |
| 들어오는 연결이 1개뿐인 Join 입니다. | 의미 없는 Join | 지우거나 연결을 확인한다 |
| Join All 에 도착하지 않고 끝날 수 있는 Parallel 분기가 있습니다(데드락 가능). | 한 분기가 End 등으로 Join 에 안 옴 | `Any` 로 바꾸거나 연결을 확인한다 |

> **장면 메모** — 검증기는 깐깐한 검표원. 빨간 딱지(오류)를 붙이면 열차 출발 불가, 노란 딱지(경고)는 "출발은 되는데 조심하세요".

---

## 12. 게임 코드에서 사용하기 (프로그래머)

### 12.1 씬 연결 (이미 되어 있음)
`SceneInstance` 가 CommandSystem 에 씬 수명을 알려 준다. 새 씬을 만들 때 `SceneInstance` 를 상속하면 자동으로 연결된다.

| 시점 | 호출 | 하는 일 |
|---|---|---|
| `SceneInstance.PreLoad` | `CommandSystem.OnEnterScene(this)` | 코루틴 호스트 지정. 첫 호출 때 `CommandData` 라벨 데이터 로드 시작 |
| `SetPreLoadState` 에서 `OnStart()` 끝난 뒤 | `CommandSystem.NotifySceneStarted()` | 기다리던 `WaitEnterScene` / 재개 SavePoint 진행 |
| `SceneInstance.Release` | `CommandSystem.OnExitScene()` | 실행 중인 그래프 전부 정지·정리 |

- **씬 전환은 반드시 `GameManager.LoadScene(sceneName)` 을 쓴다.** 그래야 이전 씬의 `Release` 가 불린다. 다른 경로로 전환하면 Assert 로 검출된다.

### 12.2 주요 API
| API | 설명 |
|---|---|
| `bool CreateNewCommandBehaviour(int identifier)` | 그래프를 시작한다. 시작 위치는 진행 정책과 저장 기록으로 정해진다. 데이터 로드 중이면 대기열에 넣고 `true`. 데이터가 없거나(에러 로그) 시작 조건을 만족하지 않으면 `false`. `OnEnterScene` 전이면 에러 로그 후 `false`. |
| `void ResetProgress(int identifier)` | 저장 위치·완료 기록을 지운다. |
| `bool IsCompleted(int identifier)` | 완료 기록이 있는지(`Once` 그래프용). |
| `bool IsSceneStarted` | 현재 씬의 `OnStart` 가 끝났는지. |
| `bool IsDataLoaded` | 데이터 로드가 끝났는지. |
| `int ActiveRunnerCount` / `IReadOnlyList<CommandGraphRunner> ActiveRunners` | 실행 중인 그래프(읽기 전용). |
| `ICommandProgressStore ProgressStore` | 진행 저장소. |
| `RegisterDelayedPause(int identifier, float delay)` / `ReleasePause(int identifier)` | delay(실시간) 뒤 게임 일시정지 / 해제. 중복 일시정지는 횟수로 관리하고 마지막 해제 때 이전 속도로 복원한다. |

### 12.3 예시
```csharp
// Battle.cs 에 추가하는 예시(발췌)
public class Battle : SceneInstance
{
    private const int TUTORIAL_BATTLE_01 = 1001;

    protected override void OnStart()
    {
        // ...기존 준비 코드...

        // 그래프 첫 노드를 WaitEnterScene 으로 두면, 여기서 바로 시작해도 씬 준비 후에 진행된다.
        CommandSystem.CreateNewCommandBehaviour(TUTORIAL_BATTLE_01);
    }

    private void OnTutorialBattleLost()
    {
        // 패배하면 다음 도전은 처음부터.
        CommandSystem.ResetProgress(TUTORIAL_BATTLE_01);
    }
}
```
- 위 코드는 사용 예시다. 현재 프로젝트에는 `CreateNewCommandBehaviour` 를 부르는 곳이 아직 없다.
- identifier 는 상수로 모아 두고, 그래프 설정 패널의 값과 맞춘다.

> **장면 메모** — 게임 코드가 무대 감독에게 번호표(identifier)를 건네면, 감독이 서고에서 대본(데이터)을 찾아 공연을 시작한다. 서고 정리 중(로딩 중)이면 번호표를 받아 두었다가 정리가 끝나면 시작.

---

## 13. 새 명령·조건 만들기 (프로그래머)

### 13.1 순서
1. `RequireImplement/CommandContextType.cs` 의 enum 끝에 값을 추가한다.
2. `CommandContext` 를 상속한 `[Serializable]` 클래스를 만든다(전역 네임스페이스, `Assets/Script/CommandSystem/Command/` 권장).
3. 컴파일하면 그래프 창 노드 추가 메뉴에 **자동으로** 나타난다(`TypeCache` 수집). 별도 switch 등록은 필요 없다.
   - 메뉴 분류와 헤더 색은 `CommandNodeView.GetCategory` 가 정한다. 새 값은 기본 "명령(파랑)" 이다.
4. unity-pipeline 으로 컴파일하고 콘솔 에러 0 을 확인한다.

### 13.2 반드시 지킬 규칙
| 규칙 | 이유 |
|---|---|
| **필드에 실행 중 값을 쓰지 않는다.** 직렬화 필드는 설정값만. | 같은 명령 인스턴스를 여러 흐름·여러 runner 가 동시에 공유한다. |
| 실행 중 값이 필요하면 `CommandContextState` 를 상속한 상태 클래스를 만들고 `CreateState()` 에서 반환한다. `Reset()` 에서 참조를 비운다. | runner 가 타입별로 풀링해 `execution.GetState<T>()` 로 준다. |
| 끝나면 `execution.Complete(port)` 를 **한 번** 호출한다. | 같은 노드에서 중복 호출은 무시된다. |
| 비동기 콜백에서는 진입 때의 `execution.Generation` 을 보관했다가 `execution.IsValid(generation)` 일 때만 `Complete` 한다. | 그 사이 노드를 떠났거나 정지·재사용된 흐름에 잘못 통지하지 않기 위해. |
| `OnStop` 에서 시작한 작업(코루틴, 구독 등)을 정리한다. | runner 정지, Undo, Join Any 로 중단될 때 불린다. |
| 콜백은 정적 캐시 델리게이트로 둔다(`static readonly Action<CommandExecution>`). | 클로저 할당 방지(프로젝트 컨벤션). |
| 전제 조건은 `Debug.Assert`, try/catch 는 쓰지 않는다. | CLAUDE.md 규칙. |
| 출력 포트가 여러 개면 `OutputPortCount` 와 `GetOutputPortName` 을 오버라이드한다. | 에디터 포트 생성·export 에 쓰인다. |
| `[SerializeReference]` 필드를 두면 `[ManagedReferenceType]` 을 붙인다. | 에디터에 타입 선택 버튼이 생긴다. |
| 그래프 변수를 쓰면 `CommandVariableReference` 필드를 두고, 타입별 값 필드에는 `[VariableTypeField(nameof(필드), 타입)]` 을 붙인다. | 변수 드롭다운과 타입별 값칸 표시. export 가 인덱스를 채운다. |
| 클래스 이름을 바꿀 때는 `[MovedFrom]` 을 붙인다. | `SerializeReference` 데이터는 타입 이름으로 저장되어, 그냥 바꾸면 Missing 노드가 된다. |

생명주기
```
흐름 도착 ─▶ OnEnter(e) ──(작업)──▶ e.Complete(port) ─▶ OnExit(e) ─▶ 다음 노드
                │
                └─ 중단(정지 / Undo / Join Any) ─▶ OnStop(e)
상태 객체는 OnExit / OnStop 이 끝난 뒤 풀로 돌아간다(두 메서드 안에서는 GetState 사용 가능).
```

### 13.3 예시 ① 즉시 끝나는 명령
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

### 13.4 예시 ② 외부 통지를 기다리는 명령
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
- 시간 대기가 필요하면 직접 코루틴을 만들지 말고 `CommandSystem.WaitForSeconds(seconds, callback, execution)` / `StopWaitForSeconds` 를 쓴다(`Command/WaitForSeconds.cs` 참고). 씬의 코루틴 호스트와 `WaitForSecondsRealtime` 풀을 쓴다.

### 13.5 되돌리기(Undo)
- 명령 안에서 `execution.Undo(count)` 를 부르면 이 흐름의 방문 이력에서 count 만큼 되돌아가 그 노드에 다시 들어간다(예: 튜토리얼의 "이전" 버튼).
- Branch 는 넘어서 되돌릴 수 있다. **Start 노드, Parallel/Join 경계, SavePoint 재개 지점 이전으로는 되돌릴 수 없다**(Assert 후 요청 무시, 현재 노드 유지).

### 13.6 새 조건 만들기 (게임 상태 조회형)
1. `RequireImplement/Conditions/` 폴더에 `CommandCondition` 을 상속한 `[Serializable]` 클래스를 만든다.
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

## 14. Play Mode 디버그

- Play Mode 에서 그래프 창을 열어 두면 **지금 흐름이 있는 노드**가 연두 테두리와 "실행 중" 배지로 표시된다(100ms 마다 갱신). 한 노드에 흐름이 여러 개면 "실행 중 ×n" 으로 표시된다.
- 툴바에 `디버그: 실행 중 n개 · 흐름 m개` 가 보인다.
- `디버그: … 데이터가 그래프와 달라 위치 표시 불가(export 필요)` 가 보이면 실행 중인 데이터가 지금 그래프와 다르다는 뜻이다. export 후 다시 실행한다.
- 진행 저장을 초기화해서 처음부터 보고 싶으면 `persistentDataPath/CommandProgress/{identifier}.json` 을 지운다.

> **장면 메모** — 노선도 위에서 기차 아이콘이 실시간으로 움직이는 관제실 화면.

---

## 15. 주의 사항과 알려진 제약

설계 문서 11장에 기록된 사항 중 사용자에게 영향이 있는 것들이다. 대부분 CommandSystem 범위 밖이라 보고만 되어 있고 고치지 않았다.

| 항목 | 영향 | 우회 |
|---|---|---|
| `WaitForSeconds` 는 실시간 기준 | 일시정지 중에도 시간이 흐른다 | 게임 시간 기준이 필요하면 별도 명령을 만든다(결정 필요) |
| Title 씬은 `SetPreLoadState` 를 거치지 않음 | Title 에서 `WaitEnterScene` / 재개 대기가 영원히 기다린다 | Title 에서 쓰는 그래프는 `WaitEnterScene` 을 쓰지 않거나, `SavePoint.Wait Scene On Resume` 을 끈다 |
| 커맨드 일시정지 중 다른 코드가 `SetGameSpeed` 호출 | 일시정지가 풀리거나 복원 속도가 틀어진다 | `TimeManager` 일시정지 스택은 별도 작업 |
| `RegisterDelayedPause` 를 같은 identifier 로 두 번 호출 | `ArgumentException` | 먼저 `ReleasePause` |
| 일시정지 중 씬 전환 | 일시정지 카운트가 남을 수 있다 | 씬 전환 전에 `ReleasePause` |
| Addressables 위치 조회 자체 실패 | 예외가 나고 로드 상태가 Loading 에 머문다(시작 요청이 대기열에 쌓임) | 개별 에셋 null 결과는 에러 로그로 처리됨 |
| `BlockBackspace` 플래그 | 현재 동작하지 않는다 | — |
| 클래스 이름 변경 | Missing 노드가 된다 | `[MovedFrom]` |
| `WaitForSeconds` 클래스명 | `UnityEngine.WaitForSeconds` 를 가린다 | 유니티 쪽은 전체 이름 사용 |
| 에디터 코드의 `EditorUtility` | 프로젝트 전역 `EditorUtility` 가 `UnityEditor.EditorUtility` 를 가린다 | `UnityEditor.EditorUtility.SetDirty` 처럼 전체 이름 |
| 에디터 코드의 `EventType` | 프로젝트 전역 `EventType` 이 있다 | `UnityEngine.EventType` 전체 이름 |
| 코드로 그래프 에셋을 고침 | 창이 변경을 감지하지 못한다 | `UnityEditor.EditorUtility.SetDirty(graph)` 호출 |
| Enter Play Mode Options | 현재 꺼져 있어 문제 없음. 켜면 정적 상태가 초기화되지 않는다 | 켤 때 `[RuntimeInitializeOnLoadMethod]` 초기화 추가 필요 |
| Battle 재로드 | `IngameSprite` 미해제로 Assert 50건(현재 게임 흐름에는 재로드 없음) | 범위 밖 버그 |

---

## 16. 자주 묻는 질문

**Q. 그래프를 고쳤는데 게임에서 바뀌지 않는다.**
툴바 상태가 "최신" 인지 확인한다. "export 필요" 면 저장하거나 Export 를 누른다. 자동 export 를 꺼 두었는지도 확인한다. "검증 오류" 면 오류를 먼저 고친다.

**Q. `CreateNewCommandBehaviour` 가 false 를 반환한다.**
콘솔을 본다. ① "등록된 데이터가 없습니다" → identifier 오타, export 누락, Addressables 라벨 누락. ② 로그 없이 false → 시작 조건(`Once`)으로 이미 완료된 그래프. ③ "OnEnterScene 호출 전" → 씬 `PreLoad` 이전에 호출함.

**Q. 튜토리얼이 처음부터 다시 시작된다.**
진행 정책이 `ResumeFromSavePoint` 인지, 지나간 SavePoint 가 있는지, 그래프를 다시 export 해서 버전이 바뀌지 않았는지(콘솔 경고) 확인한다.

**Q. 튜토리얼을 테스트할 때마다 중간부터 시작된다.**
저장 파일(`persistentDataPath/CommandProgress/{identifier}.json`)을 지우거나 `ResetProgress` 를 호출한다. 테스트 중에는 정책을 `AlwaysFromStart` 로 두는 것도 방법이다.

**Q. Join 에서 멈춘다.**
짝 없는 Join 을 `All` 로 두었거나, 병렬 분기 중 하나가 Join 에 오지 않고 끝나는 경우다. 검증 경고를 확인하고 `Any` 로 바꾸거나 연결을 고친다.

**Q. 같은 그래프를 동시에 두 번 실행해도 되나?**
된다. 실행 상태와 변수 값은 실행마다 따로 있다. 단, 진행 저장은 identifier 단위라 저장 파일은 하나다.

**Q. 한 출력에서 두 노드로 동시에 보내고 싶다.**
출력 하나에는 연결 하나만 된다. `Parallel` 노드를 쓴다.

**Q. 노드 위치만 옮겼는데 저장이 무효가 되나?**
아니다. 위치는 데이터에 없으므로 `exportVersion` 이 오르지 않는다.

---

## 부록 A. 파일 구조

```
Assets/Script/CommandSystem/
├─ CommandSystem.cs              진입점: 씬 연결, 데이터 로드, runner 관리, 진행 저장, 대기/일시정지
├─ CommandContext.cs             명령 기반 클래스
├─ BeginCommandCondition.cs      시작 조건 (+ OnceBeginCondition)
├─ ManagedReferenceTypeAttribute.cs / VariableTypeFieldAttribute.cs   에디터 표시용 표식
├─ Command/                      명령: WaitForSeconds, WaitEnterScene, SavePoint, SetVariable
│  └─ Flow/                      흐름: Branch, Parallel, Join, End
├─ Condition/                    CommandCondition, ConstantCondition, VariableCondition
├─ Graph/CommandGraphData.cs     런타임 데이터 (+ CommandProgressPolicy)
├─ Runtime/                      CommandGraphRunner, CommandExecution, CommandContextState, CommandGraphVariables
├─ Progress/                     ICommandProgressStore, CommandProgressRecord, JsonFileCommandProgressStore
├─ RequireImplement/             프로젝트별 구현: CommandContextType, CommandContextFlag, CommandResetFlag,
│                                CommandSystem.Impl(일시정지), Conditions/(게임 조건 추가 위치)
└─ Editor/Graph/                 (에디터 전용)
   ├─ Data/                      CommandGraph, CommandGraphNode, CommandGraphEdge, CommandGraphVariable
   ├─ CommandGraphAnalysis / Validator / Exporter / SaveHook / BuildCheck / CommandGraphEditor(인스펙터)
   └─ View/                      그래프 창, 캔버스, 노드·포트·연결선, 조작기, 인스펙터·드로어, 클립보드, 디버그, USS

관련 범위 밖 파일: Assets/Script/Scene/SceneInstance.cs (씬 연결), Assets/Script/Manager/GameManager.cs (LoadScene)
샘플: Assets/ScriptableObects/CommandSystem/Samples/SampleCommandGraph.asset (identifier 90001, 빌드 검사 제외)
설계: CommandGraph_Design.md / 작업 기록: Claude_Log/2026-11-29/
```

---

## 부록 B. 이미지화(만화) 구성안

나중에 이 문서를 만화·그림 자료로 옮길 때 쓰는 구성 초안이다. 각 에피소드는 위 장의 **장면 메모**를 펼친 것이다.

### B.1 비유 세트 (전 에피소드 공통)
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

### B.2 에피소드 구성
| # | 제목(가제) | 다룰 내용 | 매뉴얼 장 |
|---|---|---|---|
| 1 | 노선도가 생겼다 | 리스트 → 그래프로 바뀐 이유, 3단계 흐름(그리기·인쇄·운행) | 1, 2 |
| 2 | 첫 노선 개통 | 그래프 만들기 → 노드 2개 잇기 → 진입 지정 → 저장 | 4 |
| 3 | 관제실 사용법 | 그래프 창 화면, 조작, 노드 색과 테두리 | 5 |
| 4 | 역무원 도감 | 노드 8종 카드 | 6 |
| 5 | 칠판과 갈림길 | 그래프 변수, Branch, 조건 | 7 |
| 6 | 기차가 나뉘고 다시 만난다 | Parallel / Join All·Any, 타임아웃, 병렬 구간 규칙 | 8 |
| 7 | 깃발을 꽂아라 | SavePoint, 진행 정책, 재 export 시 무효, ResetProgress | 9 |
| 8 | 검표원과 점검반 | 검증 오류·경고, Export, 빌드 전 검사 | 10, 11 |
| 9 | 관제실에 번호표 내기 | 게임 코드에서 시작, 씬 연결, 씬 전환 규칙 | 12 |
| 10 | 새 역무원 채용 | 새 명령·조건 만들기, 공용 책상 vs 개인 사물함(State), 세대 번호 확인 | 13 |
| 11 | 실시간 관제 화면 | Play Mode 디버그 | 14 |
| 12 | 알려진 함정 모음 | 주의 사항, FAQ | 15, 16 |

### B.3 그릴 때 정확해야 하는 사실 (오해 방지)
- 출력 포트 하나에는 선이 **하나만** 나간다. 한 출력에서 두 갈래로 그리면 틀린 그림이다(갈래는 Parallel 로만).
- 입력 포트는 노드당 하나지만 여러 선이 **들어올** 수 있다.
- Join Any 는 **같은 Parallel 에서 나온** 기차만 멈춘다. 다른 노선의 기차는 멈추지 않는다.
- SavePoint 깃발은 복선 구간(Parallel ~ Join) 안에 꽂을 수 없다.
- 기차가 끝 선로(연결 없는 출력)에 닿으면 그 기차는 운행 종료다. End 역은 "명시적인 종착역 표지판" 이다.
- 노선도(그래프)는 운행에 직접 쓰이지 않는다. 운행은 인쇄된 시간표(데이터)로만 한다.
