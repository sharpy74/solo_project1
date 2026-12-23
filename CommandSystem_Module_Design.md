# CommandSystem 모듈 분리 설계

> 작성일: 2026-12-23 / 상태: **1~6단계 완료** / 관련 문서: `CommandGraph_Design.md`, `CommandSystem_Manual.md`

## 1. 목표
`Assets/Script/CommandSystem/` 을 다른 프로젝트에서도 **모듈 코드를 고치지 않고** 쓸 수 있게 한다(git 서브모듈로 옮길 수 있는 상태).

지금 막는 것은 세 가지다.

| 문제 | 위치 |
|---|---|
| 프로젝트가 채울 코드(`RequireImplement/`)가 모듈 안에 있다 | enum 3개, `CommandSystem.Impl.cs` |
| 모듈 asmdef 가 이 프로젝트의 어셈블리를 참조한다 | `GameTime`. `Addressable`, `Singleton`, (에디터) `EditorUtillity` 는 함께 배포한다(4.4) |
| `partial class` 와 enum 은 어셈블리를 넘지 못해, `RequireImplement/` 를 지우고 프로젝트 폴더에 다시 만드는 것만으로는 컴파일되지 않는다 | asmdef 추가(2026-12-06) 이후 |

## 2. 결정

| 대상 | 결정 | 근거 |
|---|---|---|
| `CommandContextType` | 프로젝트가 갖는다. `.asmref` 로 모듈 어셈블리에 포함 | 프로젝트마다 값을 추가한다 (사용자) |
| `CommandResetFlag` | 위와 같음 | 위와 같음 (사용자) |
| `WaitEnterScene`, `WaitForSeconds` 명령 | **모듈에서 삭제**. 필요한 프로젝트가 만든다 | 프로젝트별 명령이다 (사용자) |
| `CommandContextFlag` | **삭제**. 뒤로가기 차단만 모듈 기본 기능(bool)으로 남긴다 | 프로젝트별로 늘릴 필요가 없다 (사용자) |
| `CommandSystem.Impl.cs` | **삭제**. 프로젝트가 구현체를 등록한다 | 게임 코드를 불러야 하므로 `.asmref` 로는 풀리지 않는다 (제안) |
| BUG-04, 17 | 이 작업에서 고치지 않는다 | 보류 (사용자) |

## 3. 최종 구조

```
Assets/Script/CommandSystem/              모듈
  CommandSystem.asmdef                    UniTask, Addressable, Singleton, Utillites 참조
  ICommandSystemHost.cs                   신규
Assets/Script/{Addressable, Singleton, Utilites}/   함께 배포(4.4)
Assets/Script/CommandSystemProject/       프로젝트마다 만든다(내용은 4.3)
  CommandSystem.asmref                    이 폴더를 CommandSystem 어셈블리에 포함
  CommandContextType.cs
  CommandResetFlag.cs
(게임 코드 어디든, 일시정지 등이 필요할 때만)
  ICommandSystemHost 구현 클래스
```

## 4. 상세

### 4.1 뒤로가기 차단 (`CommandContextFlag` 삭제)
명령이 실행되는 동안 안드로이드 뒤로가기 버튼과 Windows·에디터의 Esc 로 하는 동작을 막기 위한 기능이다.

- `CommandContext` 의 `contextFlag` 를 `[SerializeField] private bool blockBackInput` 으로 바꾼다. 지금처럼 노드마다 켜고 끈다.
- 모듈은 입력을 직접 읽지 않고 **막아야 하는지만 알려 준다.** 입력 방식과 뒤로가기로 할 일은 프로젝트마다 다르기 때문이다.

```csharp
/// <summary>실행 중인 노드 중 하나라도 뒤로가기(안드로이드 뒤로가기, Esc)를 막고 있는지.</summary>
public static bool IsBackInputBlocked { get; }
```

```csharp
// 프로젝트의 뒤로가기 처리
if (isBackPressed && !CommandSystem.IsBackInputBlocked)
{
    // 창 닫기 등
}
```

- 활성 흐름이 머문 노드를 순회해 구한다. 뒤로가기를 누른 순간에만 부르므로 따로 세어 두지 않는다.
- 이 프로젝트에는 아직 뒤로가기 처리가 없다. 조회용 Getter 까지만 만든다. `Battle`, `Lobby` 등이 뒤로가기를 처리할 때 이 값을 확인한다 (사용자, 2026-12-23).

**`MoveNextImmediate` 도 함께 없어진다.**
- 노드에 들어가자마자 다음으로 넘기는 옵션이다. `CommandGraphRunner.EnterNode` 의 분기와 함께 지운다.
- 쓰는 에셋이 없다(현재 저장된 `contextFlag` 는 모두 0).
- 대신할 방법: 명령이 `OnEnter` 에서 `Complete(0)` 을 부르거나, 그래프에서 Parallel 로 나눈다.

### 4.2 `ICommandSystemHost`

```csharp
/// <summary>CommandSystem 이 프로젝트에 요청하는 동작. 프로젝트가 구현해 CommandSystem.SetHost 로 등록한다.</summary>
public interface ICommandSystemHost
{
    /// <summary>첫 일시정지 때 한 번 호출된다. 겹친 일시정지는 모듈이 센다.</summary>
    void Pause();

    /// <summary>마지막 일시정지가 풀릴 때 한 번 호출된다.</summary>
    void Resume();

    /// <summary>씬을 나가면서 실행 중이던 그래프가 중단될 때 호출된다. data.ResetFlag 에 따라 진행을 지울 수 있다.</summary>
    void OnGraphInterrupted(CommandGraphData data);
}
```

- 등록: `CommandSystem.SetHost(host)`. 첫 씬에 들어가기 전에 한 번 부른다(이 프로젝트라면 `GameManager.Awake`).
- **이 프로젝트에는 아직 구현체를 두지 않는다** (사용자, 2026-12-23). 일시정지를 부르는 곳이 없다. 필요해지면 `GameTime` 으로 멈추는 구현체를 만들어 등록한다. 예시는 `AgentScripts/CommandGraphSmoke.cs` 의 `SmokeHost`.
- 등록하지 않아도 그래프는 실행된다. 일시정지를 쓰면 Assert 로 알린다.
- `pauseCount` 는 모듈에, 일시정지 직전 속도를 되돌리는 일은 구현체가 맡는다.
- `OnGraphInterrupted` 는 `CommandResetFlag` 를 프로젝트가 늘릴 수 있게 하려고 둔다. 이것이 없으면 값을 추가해도 처리할 때마다 모듈의 `OnExitScene` 을 고쳐야 한다. 지금은 값이 `None` 뿐이라 할 일이 없다.

### 4.3 enum 2개와 `.asmref`
- `CommandSystemProject/` 로 옮긴다. 어셈블리 이름이 `CommandSystem` 그대로라 그래프 에셋의 명령 타입 정보는 바뀌지 않는다.
- 규칙
  - 모듈이 쓰는 값은 지우지 않는다: `CommandContextType` 의 기본 명령 7개, `CommandResetFlag.None`. 빠지면 컴파일 오류가 난다. 파일에 "모듈 필수 값" 주석으로 구분해 둔다.
  - `CommandContextType` 은 에셋에 저장되지 않으므로 순서를 바꿔도 된다.
  - `CommandResetFlag` 는 에셋에 **숫자로 저장된다.** `None = 0` 을 고정하고, 이미 쓴 값의 숫자를 바꾸지 않는다.
- 남는 단점: 모듈에 기본 명령을 추가하면 각 프로젝트도 `CommandContextType` 에 값을 추가해야 한다. 컴파일 오류로 드러난다.
- `.asmref` 폴더의 코드는 모듈 asmdef 가 참조하는 것만 쓸 수 있다. enum 만 두고, 새 명령·조건 클래스는 게임 코드 쪽에 둔다.

#### 새 프로젝트에서 만들 파일
모듈만으로는 컴파일되지 않는다. 프로젝트에 폴더를 만들고 아래 3개를 넣는다. 모듈 안에 견본은 두지 않는다. 같은 내용을 두 벌로 관리하게 되기 때문이다 (사용자, 2026-12-23).

| 파일 | 내용 |
|---|---|
| `CommandSystem.asmref` | `{ "reference": "GUID:3b16165a026037e47ba259f876dc0861" }` (모듈 `CommandSystem.asmdef` 의 GUID) |
| `CommandContextType.cs` | `SavePoint, SetVariable, Branch, Parallel, Join, End, Start` + 프로젝트 값 |
| `CommandResetFlag.cs` | `None = 0` + 프로젝트 값 |

#### 대기 명령 2개 삭제 (사용자, 2026-12-23)
- `WaitEnterScene`, `WaitForSeconds` 명령과 enum 값을 모듈에서 지운다. 모듈에는 Start, End, Branch, Parallel, Join, SavePoint, SetVariable 이 남는다.
- 프로젝트가 같은 명령을 만들 수 있도록 필요한 기능은 공개한다.
  - 시간 대기: `CommandSystem.WaitForSeconds(seconds, callback, execution)`
  - 씬 시작 대기: `CommandSystem.IsSceneStarted`, `CommandSystem.RegisterSceneStartWaiter(execution)` (`internal` 에서 `public` 으로 변경)
- 예시는 `AgentScripts/CommandGraphSmoke.cs` 의 `SmokeWait`, `SmokeWaitScene`. 지운 원본은 git 기록(커밋 `1f668ac6`)에 있다.
- `WaitEnterScene` 을 `CommandSystemProject/` 에 넣어 확인했다. 파일 하나와 enum 값 하나로 노드 메뉴에 나타나고 동작한다(확인 뒤 삭제).

### 4.4 함께 배포할 폴더와 참조 정리
데이터 로드는 `AddressableBundleLoader` 를 그대로 쓴다. `Addressable` 도 같은 서브모듈로 함께 배포하므로, CommandSystem 에 로드 코드를 따로 두지 않는다 (사용자, 2026-12-23).

| 폴더 | 필요한 이유 |
|---|---|
| `CommandSystem` | 본체 |
| `Addressable` | `CommandSystem.LoadGraphDatasAsync` 의 데이터 로드 |
| `Singleton` | `AddressableBundleLoader` 가 상속한다 |
| `Utilites` | `Addressable.asmdef` 와 `CommandSystem.asmdef`, `CommandSystem.Editor.asmdef`(로그용 `Debug` 클래스)가 참조한다. `Utilites/Editor` 의 `EditorUtility` 확장 메서드를 `CommandGraphEditor` 가 쓴다 |

- UniTask 와 Addressables 는 패키지이므로 쓰는 프로젝트가 설치한다.
- 프로젝트는 `CommandSystem.OnEnterScene` 보다 먼저 `AddressableBundleLoader.Instance.InitInstance()` 를 한 번 부른다(이 프로젝트는 `GameManager.Awake`).
- 로드 실패 (사용자, 2026-12-23)
  - 이 모듈에서 재시도하거나 복구하지 않는다. 파일 손상·용량 부족은 코드로 고칠 수 없고, 네트워크·버전 문제는 데이터를 내려받는 단계에서 처리한다.
  - 원인은 Addressables 가 오류로 남긴다(`AddressableAssetSettings` 의 `m_LogResourceManagerExceptions` 가 켜져 있어야 한다). 실패하면 `IsDataLoaded` 는 false 로 남는다.
- 지운 참조

| 참조 | 처리 |
|---|---|
| `GameTime` | 4.2 로 없어졌다 |
| `using UnityEngine.Identifiers` | 쓰는 코드가 없어 삭제 (`CommandSystem.cs`, `CommandFunctionHandles.cs`) |

### 4.5 진행 저장소 교체
- 저장소는 `ICommandProgressStore` 로 분리되어 있었지만 구현체가 `CommandSystem` 안에 고정되어, 바꾸려면 모듈을 고쳐야 했다.
- `CommandSystem.SetProgressStore(store)` 로 등록한다. 등록하지 않으면 `JsonFileCommandProgressStore` 를 쓴다 (사용자, 2026-12-23).
- 그래프 실행 중에는 바꿀 수 없다(Assert). 한 그래프의 기록이 두 저장소로 나뉘는 것을 막기 위해서다. 이전 저장소의 기록은 옮기지 않는다.

## 5. 진행 단계
단계마다 컴파일과 스모크 시험을 하고, 확인받은 뒤 따로 커밋한다.

| 단계 | 상태 | 내용 | 주요 파일 |
|---|---|---|---|
| 1 | 완료 (2026-12-23) | `CommandContextFlag` 삭제, `blockBackInput` 과 `IsBackInputBlocked` 추가 | `CommandContext`, `CommandGraphRunner`, `CommandSystem`, `CommandNodeInspector`(주석) |
| 2 | 완료 (2026-12-23) | `ICommandSystemHost` 추가, `Impl.cs` 삭제, `GameTime` 참조 제거 | `CommandSystem`, `ICommandSystemHost`, asmdef, `AgentScripts/CommandGraphSmoke` |
| 3 | 완료 (2026-12-23) | enum 2개 이동, `.asmref` 추가, 대기 명령 2개 삭제 | 파일 이동, `Command/`, `AgentScripts` |
| 4 | 완료 (2026-12-23) | 쓰지 않는 참조 제거. `Addressable` 등은 함께 배포하기로 결정(4.4) | `CommandSystem`, `CommandFunctionHandles` |
| 5 | 완료 (2026-12-23) | 매뉴얼을 모듈용으로 새로 작성(설치 방법 포함, 이 저장소 전용 내용은 부록 B 로 분리). `CommandGraph_Design.md` 에 바뀐 부분 표시 | `CommandSystem_Manual.md`, `CommandGraph_Design.md` |
| 6 | 완료 (2026-12-23) | 진행 저장소를 프로젝트가 등록할 수 있게 `SetProgressStore` 추가(4.5) | `CommandSystem`, `ICommandProgressStore`, `AgentScripts/CommandGraphSmoke` |

git 서브모듈로 실제로 떼어 내는 일(저장소 생성, 문서와 `AgentScripts` 배치)은 이 문서의 범위 밖이다.

## 6. 영향과 위험

| 항목 | 내용 |
|---|---|
| 기존 그래프 | 1단계 뒤 내용 해시가 바뀌어 한 번 "export 필요"로 표시된다. 다시 export 하면 된다. SavePoint 로 저장된 위치는 버전이 올라가 처음부터 시작한다 |
| `.asmref` 없이 enum 만 만든 경우 | 모듈이 컴파일되지 않는다. 매뉴얼의 설치 순서에 만들 파일 3개와 내용을 적었다(매뉴얼 2.2) |
| BUG-04, 17 | 2단계 뒤에도 남는다. 속도 쪽(BUG-17)은 프로젝트의 구현체에서, 씬 이동 정리(BUG-04)는 모듈에서 고치게 된다 |

## 7. 확인할 것

| # | 질문 | 제안 |
|---|---|---|
| 1 | `MoveNextImmediate` 를 함께 없애도 되는가 | **결정: 없앤다** (사용자, 2026-12-23) |
| 2 | 프로젝트 쪽 폴더 이름 | **결정:** `Assets/Script/CommandSystemProject/` |
| 3 | `OnGraphInterrupted` 를 지금 넣을 것인가 | **결정: 넣는다** (2단계에서 추가). 나중에 추가하면 이미 쓰는 프로젝트의 구현체가 모두 깨진다 |
