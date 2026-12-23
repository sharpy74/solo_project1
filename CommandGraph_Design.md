# CommandSystem 그래프 노드 에디터 설계 (UI Toolkit 직접 구현 + 분기·병렬 런타임)

> 작성일: 2026-11-28 / 대상: Unity 6000.3.29f1 / 상태: **1~7단계 전체 구현 완료(2026-11-29), 런타임 Undo 제거(2026-12-07, 9.9)** / 재검토: 2026-11-28 (API 리플렉션 확인, 기존 코드 재조사, 질문 답변 전부 반영)

> **이 문서에서 지금과 다른 부분 (2026-12-23)** — 아래 본문은 당시의 결정 기록이라 고치지 않았다. 다음 표가 본문보다 우선한다. 모듈 분리의 자세한 내용은 `CommandSystem_Module_Design.md` 에 있다. 사용법은 `CommandSystem_Manual.md` 를 본다.
>
> | 이 문서의 내용 | 지금 |
> |---|---|
> | `RequireImplement/` 폴더 | 없어졌다. 프로젝트 몫은 `Assets/Script/CommandSystemProject/` 에 있다 |
> | `CommandContextFlag`(`BlockBackspace`, `MoveNextImmediate`) | 삭제했다. 뒤로가기 차단은 `blockBackInput` 과 `CommandSystem.IsBackInputBlocked` 로 한다 |
> | `WaitEnterScene`, `WaitForSeconds` 명령 | 모듈에서 뺐다. 프로젝트가 만든다 |
> | 진행 저장소 교체는 구현체를 바꿔 끼운다(6장) | 프로젝트가 `CommandSystem.SetProgressStore` 로 등록한다. 기본은 그대로 JSON 파일이다 |
> | 같은 에셋을 여러 runner 가 동시에 실행할 수 있다(3장, 6장) | 같은 그래프는 한 번에 하나만 실행한다(BUG-11). 시작할 때 대상을 넘길 수 없어 동시 실행이 쓸모없고, 진행 기록도 하나라 서로 덮어쓴다. 다른 그래프끼리는 동시에 실행할 수 있다 |
> | runner 는 풀링한다(6장) | 스스로 끝난 runner 만 재사용한다. 씬을 나가며 중단된 runner 는 버린다(BUG-06). 명령이 예외를 던지면 정지가 끝나지 않아 다음 그래프까지 망가졌다 |
> | 짝 없는 Join All 은 경고만 한다(8장, 9장) | 짝 Parallel 을 거치지 않은 흐름이 들어오거나 절대 도착할 수 없는 갈래가 있는 Join All 은 오류로 export 를 막는다(BUG-09). 조건에 따라 끝나는 갈래는 의도한 구성(AND)일 수 있어 경고만 하고, 덜 모인 채 끝나도 완료로 본다 |
> | `CommandSystem.Impl.cs`, `TimeManager`/`GameTime` 일시정지 | 삭제했다. 프로젝트가 `ICommandSystemHost` 를 등록한다 |

## 0. 새 세션 시작 가이드 (대화 초기화 후 이 절부터 읽는다)
1. 이 문서가 **단일 기준(source of truth)** 이다. 대화 기록이 없어도 이 문서와 `CLAUDE.md` 만으로 작업한다. 둘이 충돌하면 `CLAUDE.md` 의 규칙이 우선이다.
2. 아래 진행 현황 표에서 첫 "대기" 단계를 찾고, 10장의 해당 단계 범위만 구현한다. 한 번에 여러 단계를 진행하지 않는다.
3. 단계 시작 전에 그 단계에서 만들고 고칠 파일 목록을 사용자에게 보여주고 확인을 받는다.
4. 단계 종료 시
   - 컴파일하고 콘솔 에러 0 을 확인한다(13.3).
   - 12장의 해당 검증을 수행한다.
   - 진행 현황 표를 갱신한다.
   - 새로 생긴 결정 사항은 9.2 와 13.1 에 기록한다.
5. 문서와 다르게 구현해야 할 이유가 생기면 구현 전에 사용자에게 묻고 문서를 먼저 고친다.

### 진행 현황
| 단계 (10장) | 상태 | 비고 |
|---|---|---|
| 1. 런타임 | 완료 (2026-11-28) | 스모크 20/20 통과(`AgentScripts/CommandGraphSmoke.cs`). 범위 추가: `GameManager.LoadScene` (9.2-4) |
| 2. 편집용 데이터와 Export | 완료 (2026-11-29) | 스모크 Edit 22/22, Play 2/2(`AgentScripts/CommandGraphExportSmoke.cs`), 1단계 스모크 회귀 통과. 결정 9.3 |
| 3. 에디터 골격 | 완료 (2026-11-29) | 스모크 Run 17/17, RunIssues 5/5(`AgentScripts/CommandGraphWindowSmoke.cs`), 2단계 Edit 스모크 22/22 회귀 통과. 결정 9.4 |
| 4. 편집 기능 | 완료 (2026-11-29) | 스모크 57/57(`AgentScripts/CommandGraphEditSmoke.cs`), 3단계 스모크 Run·RunIssues, 2단계 Edit 22/22 회귀 통과. 결정 9.5 |
| 5. 복사/붙여넣기·스타일·디버그 | 완료 (2026-11-29) | 스모크 Edit 29/29 · Play 9/9(`AgentScripts/CommandGraphPolishSmoke.cs`), 4·3·2·1단계 스모크 회귀 통과. 결정 9.6 |
| 6. 기존 클래스·에셋 제거 | 완료 (2026-11-29) | 사용자 확인 후 삭제. 컴파일 에러 0, 5·4·3·2·1단계 스모크 회귀 통과. 결정 9.7 |
| 7. Start 노드 | 완료 (2026-11-29) | 14장, 결정 9.8. 스모크 전부 통과: Export Edit 32/32 · Play 2/2, Edit ALL PASS, Polish Edit 35/35 · Play ALL PASS, Window Run·RunIssues ALL PASS, 런타임 23/23. 생성 메뉴(identifier 자동 지정)는 수동 확인 필요 |

## 1. 배경 (Context)
- 현재 구조: `CommandContextContainer`(SO) → `CommandContextNode`(SO) → `[SerializeReference] List<CommandContext>`.
  노드 SO 마다 기본 인스펙터 리스트로 명령을 추가/제거해야 해서 편집이 불편하다.
- 목표: 블루프린트처럼 그래프로 편집하고, 분기·병렬 흐름까지 표현한다.
- 기존 에셋(`Assets/ScriptableObects/CommandSystem/CommandContextContainer.asset`, `CommandContextNode.asset`)은 리스트가 비어 있어 데이터 마이그레이션이 필요 없었다. 6단계에서 삭제했다. 폴더 이름 철자가 `ScriptableObects` 임에 주의한다.
- CommandSystem 은 `Assembly-CSharp` 에 속한다(asmdef 없음). `Editor/` 하위 폴더는 `Assembly-CSharp-Editor` 이다.

### 1.1 기존 파일별 처리 계획 (`Assets/Script/CommandSystem/` 기준)
| 파일 | 처리 |
|---|---|
| `CommandContext.cs` | 수정: 데이터 전용, `CommandExecution` 기반 시그니처(5.1) |
| `CommandContextNode.cs` | 1단계에서 실행 메서드 제거(직렬화 필드만 유지, 9.2-1), **6단계에서 삭제**(그래프 노드로 대체) |
| `CommandContextContainer.cs` | 1단계에서 실행 메서드 제거(직렬화 필드만 유지, 9.2-1, 파일 인코딩 CP949 → UTF-8), **6단계에서 삭제**(`CommandGraph` / `CommandGraphData` 로 대체) |
| `BeginCommandCondition.cs` | 수정: `IsBeginAble(CommandGraphData)` (6.3). 6단계: 미사용 `BeginCommandConditionType` enum 삭제 |
| `CommandSystem.cs` | 수정: 레지스트리, 로드, runner 관리, `WaitForSeconds` 콜백 시그니처, `OnEnterScene` / `OnExitScene` / `NotifySceneStarted` / `ResetProgress` |
| `Command/WaitForSeconds.cs` | 수정: 새 시그니처, 이름 유지 |
| `RequireImplement/CommandContextType.cs` | 수정: 신규 enum 값(5.3). 6단계: 미사용 `CommandContextGroupType` enum 삭제 |
| `RequireImplement/CommandResetFlag.cs` | 수정: `None` 만 남김(6.1) |
| `RequireImplement/CommandContextFlag.cs` | 유지 |
| `RequireImplement/CommandSystem.Impl.cs` | 수정: 일시정지를 `TimeManager` 로(6.2) |
| `Editor/CommandContextContainerEditor(.Impl).cs`, `Editor/CommandContextNodeEditor.cs` | 3단계: Container 인스펙터를 안내 문구만 표시하도록 교체, 미사용 `.Impl.cs` 삭제(9.4-2). **6단계에서 두 인스펙터 모두 삭제** |
| 범위 밖 수정(승인됨) | `Assets/Script/Scene/SceneInstance.cs` (6장 `SceneInstance` 수정 사항) |
| 범위 밖 수정(승인됨, 1단계 중 추가) | `Assets/Script/Manager/GameManager.cs` (`LoadScene` 추가), `Assets/Script/Scene/Title.cs` (`GameManager.LoadScene` 사용) — 9.2-4 |
| 2단계 신규 파일 (`Editor/Graph/`) | `Data/`(`CommandGraph`, `CommandGraphNode`, `CommandGraphEdge`, `CommandGraphVariable`), `CommandGraphAnalysis`(구조 분석·짝 추론, 검증기·Exporter 공용), `CommandGraphValidator`(+ `CommandGraphIssue`, `CommandGraphValidationResult`), `CommandGraphExporter`, `CommandGraphSaveHook`, `CommandGraphBuildCheck`, `CommandGraphEditor`(임시 인스펙터). 런타임 수정: `Branch.Condition` getter |
| 3단계 신규 파일 (`Editor/Graph/View/`) | `CommandGraphWindow`, `CommandGraphCanvas`, `GridBackground`, `CommandEdgeLayer`, `CommandNodeView`, `CommandPortView`, `PanZoomManipulator`, `CommandGraphSettingsPanel`(+ `CommandGraphVariableDrawer`), `CommandGraphIssueList`, `CommandGraph.uss`. 수정: `CommandGraphEditor`(요약·상태·그래프 열기), `CommandGraph.excludeFromBuildCheck` + `CommandGraphBuildCheck` / `ExportAll` 제외 처리. 샘플: `Assets/ScriptableObects/CommandSystem/Samples/SampleCommandGraph.asset` |
| 4단계 신규 파일 (`Editor/Graph/View/`) | `CommandGraphEditModel`, `CommandGraphSelection`, `NodeDragManipulator`, `RectSelectManipulator`, `EdgeConnectManipulator`, `CommandNodeCreateDropdown`, `CommandNodeInspector`, `ManagedReferenceTypeDrawer`, `GraphVariableReferenceDrawer`. 런타임 신규: `ManagedReferenceTypeAttribute.cs`(표식 속성), `Branch.condition` · `CommandGraph.beginCondition` 에 부착. 수정: Window / Canvas / NodeView / EdgeLayer / SettingsPanel / uss |
| 5단계 신규 파일 (`Editor/Graph/View/`) | `CommandGraphClipboard` + `CommandGraphClipboardPayload`(JSON 직렬화용 ScriptableObject, 별도 파일로 분리), `CommandGraphDebugHighlighter`, `VariableTypeFieldDrawer`. 런타임 신규: `VariableTypeFieldAttribute.cs`(`SetVariable` · `VariableCondition` 값 필드에 부착). 런타임 수정(읽기 전용 조회): `CommandSystem.ActiveRunners`, `CommandGraphRunner.GetActiveFlowNodeIndex`. 수정: EditModel(`PasteNodes`) / Canvas / NodeView / EdgeLayer / Window / uss |
| 1단계 신규 파일 | `Graph/CommandGraphData.cs`, `Runtime/`(`CommandGraphRunner`, `CommandExecution`, `CommandContextState`, `CommandGraphVariables`), `Condition/`(`CommandCondition`, `ConstantCondition`, `VariableCondition`), `Command/Flow/`(`Branch`, `Parallel`, `Join`, `End`), `Command/`(`SetVariable`, `WaitEnterScene`, `SavePoint`), `Progress/`(`ICommandProgressStore`, `CommandProgressRecord`, `JsonFileCommandProgressStore`) |
| 범위 밖 변경(자동) | Addressables 설정 에셋: export 시 라벨 `CommandData` 지정(4.3) |

## 2. 기술 선택과 근거
| 방식 | 상태 | 판단 |
|---|---|---|
| `UnityEditor.Experimental.GraphView` | Experimental, 개발 중단(커뮤니티 언급, 공식 공지는 미확인) | 제외 |
| Graph Toolkit (`com.unity.graphtoolkit`) | 6000.3 에서는 실험 패키지(0.4-exp)뿐. 6.4 부터 패키지 deprecated → 에디터 내장 모듈로 이전 | 제외 |
| **UI Toolkit 직접 구현** | 정식 API만 사용 | **채택** |

- 제외 근거: GraphView → GTF → Graph Toolkit 패키지로 이어지는 교체 선례. 엔진 기능에 의존하다 지원이 끊기거나 다시 바뀌면 수정 비용이 크다.
- 사용 API (모두 비실험): `EditorWindow`, `VisualElement`, `PointerManipulator`, `generateVisualContent` + `Painter2D`, `PropertyField` / `SerializedProperty`, `TypeCache`, `AdvancedDropdown`, `Undo`, `[OnOpenAsset]`, `MovedFromAttribute`.
- **API 확인 결과** (2026-11-28, 열린 에디터에서 `script eval` 리플렉션으로 Obsolete 특성 / Experimental 네임스페이스 검사)

  | API | 결과 |
  |---|---|
  | `IStyle.translate` / `scale` / `transformOrigin` | ok |
  | `generateVisualContent`, `MeshGenerationContext.painter2D`, `Painter2D.BezierCurveTo` | ok |
  | `PointerManipulator`, `ContextualMenuManipulator`, `WheelEvent` | ok |
  | `AdvancedDropdown`, `OnOpenAssetAttribute`, `MovedFromAttribute` | ok |
  | `PropertyField`, `TypeCache.GetTypesDerivedFrom<T>` | ok |
  | `Undo.RecordObject`, `Undo.undoRedoPerformed`, `Undo.undoRedoEvent` | ok |
  | `SerializedProperty.managedReferenceValue` / `managedReferenceId` | ok |
  | **`VisualElement.transform`** | **Obsolete** → `style.translate` / `style.scale` 사용, 읽기는 `resolvedStyle` |

  업그레이드 시 같은 검사를 다시 돌려 확인한다(13장 참고).
- 공수 이슈: 직접 구현은 공수가 크지만 Claude 로 구현해 상쇄. 정식 API 기반이라 완성 후 유지 비용이 낮다.

## 3. 설계 원칙
1. **데이터 / 실행 상태 / 에디터 뷰 분리.**
   기존 구조는 실행 상태(`contextIndex`, `isExit` 등)가 공유 SO 의 NonSerialized 필드에 있어, 같은 에셋을 동시에 2회 실행할 수 없고 Play Mode 중 에셋 오염 위험이 있다.
2. **에셋은 런타임에 절대 수정하지 않는다.** 실행 상태는 runner/execution 이 보유한다.
3. 인덱스 기반 흐름(`MoveNext`)을 **노드 ID + 포트 기반**으로 바꾼다. 기존 `Undo(count)` 는 옮겼다가 2026-12-07 제거했다(9.9).
4. 프로젝트 컨벤션 준수: 사전 크기 컬렉션, 캐싱된 Count 의 for 루프, 풀링, Assert 로 전제 조건 확인, 의도된 null 만 null 체크, try/catch 없음. 주석은 한국어, 식별자는 영어.

## 4. 데이터 구조 — 편집용 그래프 / 런타임 데이터 분리 (9장 답변 a 반영)
그래프 에셋은 **에디터 전용**이다. 런타임에서는 export 된 **데이터 에셋만** 로드해 실행한다.

```
[에디터] CommandGraph (.asset, 편집용)  ──Export──▶  [런타임] CommandGraphData (.asset, 실행용)
  노드 위치·ID·엣지 목록                          실행에 필요한 평탄화된 배열만
```

### 4.1 편집용: `CommandGraph` (에디터 어셈블리, `Assets/Script/CommandSystem/Editor/Graph/Data/`)
- 클래스를 에디터 어셈블리에 두므로 빌드와 런타임에서 이 에셋을 로드하는 것이 원천적으로 불가능하다.
- 필드
  - `identifier`, 진행 정책(6.1), `entryNodeId`, `[SerializeReference] BeginCommandCondition beginCondition`
  - `List<CommandGraphNode> nodes`, `List<CommandGraphEdge> edges`
  - `int nextNodeId` (ID 발급용, 재사용 안 함), `int version` (데이터 마이그레이션용)
  - `List<CommandGraphVariable> variables` (이름, 타입, 초기값 — 5.5)
  - `CommandGraphData exportTarget` (export 대상 데이터 에셋 참조)
- `CommandGraphNode` [Serializable]: `int id`, `Vector2 position`, `[SerializeReference] CommandContext context`
  - 에디터 전용 에셋이므로 position 이 빌드에 포함되지 않는다.
- `CommandGraphEdge` [Serializable]: `fromNodeId`, `fromPort`, `toNodeId`
  - 흐름 입력 포트는 노드당 1개다.
  - **출력 포트 하나에는 연결도 하나만 허용한다.** 병렬은 `Parallel` 노드로만 표현한다.
  - ID 기준 저장이라 YAML 머지 충돌 시에도 참조가 깨지지 않는다.

### 4.2 런타임용: `CommandGraphData` (런타임 어셈블리, `Assets/Script/CommandSystem/Graph/`)
- export 시점에 모든 조회 정보를 미리 계산해 담는다. 런타임에서 캐시를 만들거나 무효화할 필요가 없다.
  - 이전 설계의 `CommandGraphLookup` 과 SO 캐시 문제는 이 구조로 해소된다.
- 필드 (노드는 ID 가 아닌 0 부터의 인덱스로 변환)
  - `identifier`, 진행 정책, `entryIndex`, `beginCondition`
  - 그래프 변수 초기값 배열 `bool[]` / `int[]` / `float[]` (5.5)
  - `[SerializeReference] CommandContext[] contexts`
  - `int[] outputOffsets` + `int[] outputTargets` (노드별 출력 포트 → 대상 인덱스, 연결 없음은 -1)
  - `int[] incomingCounts` (Join 용), `int[] forkOwners` (Parallel/Join 짝, 6장 fork id)
    - 구현(1단계): `outputOffsets` 길이는 노드 수 + 1(누적 합). `forkOwners[i]` 는 Join 노드면 짝 Parallel 인덱스, 그 외·짝 없음은 -1. 짝 없는 Join 은 Branch 경로 합류 같은 **단순 합류**로 동작하고 fork 를 건드리지 않는다(9.2-5).
    - 에디터 전용 `EditorSetContent(EditorContent)` 로 전체를 채운다(Exporter·스모크 공용, 배열 정합성 Assert).
  - `string sourceGraphGuid`, `string sourceHash`, `int exportVersion` (최신 여부 판정)
- 런타임 코드는 이 에셋을 **읽기만** 한다.

### 4.3 Export
- **Export 버튼**(그래프 창 툴바)
  - 순서: 검증기 실행 → 오류가 있으면 중단하고 목록 표시 → 데이터 에셋 갱신.
  - 처음에는 데이터 에셋을 생성하고, 이후에는 **같은 에셋을 덮어써 GUID 를 유지**한다. Addressables 참조가 깨지지 않게 하기 위함이다.
- **최신 상태 자동화**
  - 그래프 저장 시 자동 export: `AssetModificationProcessor.OnWillSaveAssets` 에서 저장되는 그래프를 감지한다. 그래프 설정에서 켜고 끌 수 있다.
  - 메뉴 "모든 CommandGraph 일괄 Export" 를 제공한다.
  - 빌드 전 검사: `IPreprocessBuildWithReport` 에서 모든 그래프의 해시와 데이터의 `sourceHash` 를 비교한다. 다르면 빌드를 중단하고 대상 목록을 출력한다.
  - 그래프 창에 "export 필요" 상태를 표시한다.
- export 된 데이터 에셋에 Addressables 라벨(예: `CommandData`)을 자동 지정한다. Addressables 에디터 API 사용.
- `SerializeReference` 명령 객체는 그래프와 데이터가 같은 인스턴스를 공유하지 않도록 **깊은 복사**한다. `EditorJsonUtility` 왕복 등을 사용하며, 구현 시 중첩 managed reference 의 복사 동작을 확인한다.
- **구현(2단계)**
  - 깊은 복사 확인 결과(2026-11-29): `Object.Instantiate`, `EditorJsonUtility` 왕복, `EditorUtility.CopySerialized` 모두 중첩 managed reference 를 새 인스턴스로 만들고 객체 내부 공유 참조는 유지한다. Exporter 는 임시 데이터를 `Instantiate` 로 복제해 쓰고, 기존 에셋에는 `CopySerialized` 로 덮어쓴다.
  - 데이터 위치: 그래프와 같은 폴더의 `{그래프이름}_Data.asset`. 이후 `exportTarget` 을 따라 같은 에셋을 덮어쓴다.
  - Addressables: 그룹 `CommandData`(없으면 기본 그룹 스키마를 복사해 생성), 라벨 `CommandData`, 주소는 기본값(에셋 경로).
  - 해시: 결과 데이터의 `SerializedProperty` 를 경로·값으로 이어 붙여 `Hash128` 로 계산한다. managed reference 는 rid 대신 타입 이름을 쓰므로 결정적이다(도메인 리로드 후에도 동일 확인). 노드 위치 등 편집 정보는 데이터에 없으므로 해시에 영향이 없다.
  - `exportVersion` 은 **해시가 바뀔 때만** +1. 같으면 데이터를 건드리지 않는다(`UpToDate`).
  - 변수 참조: 사본의 모든 `CommandVariableReference` 를 순회해 이름 → 타입별 인덱스를 채운다. 그래프 원본의 인덱스는 -1 그대로 둔다.
  - 저장 훅은 저장 중이므로 Exporter 를 `saveAssets: false` 로 부르고, 데이터·Addressables 설정 경로를 저장 목록에 추가한다. 검증 오류가 있어도 그래프 저장은 막지 않는다(에러 로그).
  - 빌드 전 검사는 `BuildFailedException` 으로 빌드를 중단한다(Unity 의 공식 중단 경로라 예외 사용). 메뉴 `Utilities/Command Graph/Export All`, `Check Export State` 제공.

### 4.4 로드
- `CommandSystem` 이 identifier → `CommandGraphData` 레지스트리를 보유한다.
- 데이터는 Addressables 라벨 `CommandData` 로 로드한다. 기존 `AddressableBundleLoader.LoadAssetsAsync<T>(label, ...)` 를 재사용한다.
- 로드 실패는 런타임 실패 가능 데이터이므로 **명시적으로 처리**한다(컨벤션 예외 규칙).
  - 에러 로그를 남긴다.
  - `CreateNewCommandBehaviour` 는 false 를 반환한다.
  - identifier 중복은 로드 시 검출한다. 빌드 전 검사에서도 검출한다.

## 5. 노드 타입
### 5.1 `CommandContext` (수정)
- **데이터만 보유**한다. 실행 상태 필드는 제거한다.
- `abstract int OutputPortCount`, `virtual string GetOutputPortName(int port)`: 에디터 포트 생성용
- `OnEnter(CommandExecution e)`, `OnExit(CommandExecution e)`, `OnStop(CommandExecution e)`
- 완료 통지: `e.Complete(outputPort)` (기존 `MoveNext` 대체). `MoveNextImmediate` / `BlockBackspace` 플래그는 유지. `BlockBackspace` 는 노드 실행 중 **안드로이드 기기의 뒤로가기 버튼을 막는** 플래그다(Undo 와 무관). 게임에 뒤로가기 처리가 아직 없어 런타임에서 참조하지 않는다.
- 노드별 임시 상태(예: 대기 코루틴, 취소 토큰)
  - `virtual CommandContextState CreateState()` 로 상태 객체를 만든다.
  - 상태 객체는 runner 가 타입별로 풀링하고 `CommandExecution` 에 붙인다.
  - 박싱 및 실행마다의 `new` 를 방지한다.

### 5.2 흐름 제어 노드 (신규)
| 노드 | 출력 | 동작 |
|---|---|---|
| `Branch` | True / False | `[SerializeReference] CommandCondition` 결과에 따라 한쪽으로 진행 |
| `Parallel` | N (인스펙터에서 개수 지정) | 출력마다 새 흐름 생성 |
| `Join` | 1 | 모드 `All`(들어오는 연결 수만큼 도착) / `Any`(첫 도착 시 진행, 나머지 흐름 정지). 발동 후 도착 카운트를 0 으로 초기화(루프 재진입 대응) |
| `End` | 0 | 해당 흐름 종료 (연결 없는 출력도 흐름 종료로 취급) |

### 5.3 기존 명령 이전
- `WaitForSeconds` 를 새 시그니처로 옮긴다.
  - 콜백은 정적 캐시 `Action<CommandExecution>` 로 클로저 할당을 없앤다.
  - `CommandSystem.WaitForSeconds` 도 함께 수정한다. `ENABLE_UNITASK` 가 미정의라 코루틴 경로가 컴파일된다.
- 클래스명 `WaitForSeconds` 는 **현행 유지**(9장 답변 e).
  - 전역 네임스페이스에서 `UnityEngine.WaitForSeconds` 를 가리므로 `Assembly-CSharp` 안에서 유니티 쪽을 쓸 때는 `UnityEngine.WaitForSeconds` 전체 이름으로 쓴다.
- 신규 명령 추가 규칙
  - 기존과 같이 `CommandContextType` enum 값과 클래스를 추가한다.
  - 이번에 추가할 enum 값: `SavePoint`, `SetVariable`, `Branch`, `Parallel`, `Join`, `End`. `WaitEnterScene` 과 `WaitForSeconds` 는 이미 있다.
  - 에디터 생성 메뉴는 `TypeCache.GetTypesDerivedFrom<CommandContext>()` 로 자동 수집한다. 수동 switch(기존 `CreateCommandContext`)는 불필요하다.

### 5.4 신규 명령 (9장 답변 c, d 반영)
| 명령 | 출력 | 동작 |
|---|---|---|
| `WaitEnterScene` | 1 | 씬 로드 후 기초 로드·생성 과정(`SceneInstance.OnStart`)이 끝날 때까지 대기한다. 로딩 중 튜토리얼 시퀀스가 갑자기 시작되는 것을 막는다. 이미 끝난 상태면 즉시 진행(의도된 상태) |
| `SavePoint` | 1 | 진입 시 "이 위치"를 진행 저장소에 기록하고 즉시 진행. 데이터 작업자가 그래프에 직접 배치한다 |

- `WaitEnterScene` 구현
  - `SceneInstance` 에 `IsStarted` 를 추가한다. `SetPreLoadState` 에서 `OnStart()` 호출이 끝난 뒤 `IsStarted = true` 로 바꾸고 `CommandSystem.NotifySceneStarted()` 를 호출한다.
  - 대기 중인 명령은 `CommandSystem` 의 사전 크기 대기 목록에 등록하고, 통지 시 일괄 진행한다. 씬 종료(Stop) 시 목록을 비운다.
- `SavePoint` 규칙
  - **`Parallel` ~ `Join` 사이(병렬 구간)에는 둘 수 없다.** 복수 흐름 상태 복원을 피하기 위해 검증기에서 오류로 처리한다.
  - 저장 내용: identifier, SavePoint 노드 인덱스, 데이터의 내용 해시(`sourceHash`).
  - 데이터의 내용이 바뀌어 `sourceHash` 가 다르면 저장된 인덱스가 무효일 수 있다. 이때는 처음부터 시작하고 경고를 남긴다. 런타임 실패 가능 데이터이므로 명시적으로 처리한다. `exportVersion` 은 데이터를 지우고 다시 만들면 1 부터 다시 세므로 비교에 쓰지 않는다(BUG-13).
  - 재개 시 `SavePoint` 노드부터 시작한다. 노드에 `waitSceneOnResume`(기본 true) 옵션을 둔다. 재개 직후 씬 준비 전에 다음 명령이 발동하지 않도록, 켜져 있으면 진행 전에 `WaitEnterScene` 과 같은 대기를 한다.
  - SavePoint 가 하나도 없는 그래프, 또는 아직 SavePoint 에 도달하지 않은 경우에는 처음부터 시작한다.
  - SavePoint 저장 시 그래프 변수 값(5.5)도 함께 저장한다. 재개 시 Branch 판정이 저장 전과 같게 유지되도록 하기 위함이다.

### 5.5 Branch 조건 — 게임 상태 조회 + 그래프 변수 (9.1 답변 1)
`Branch` 는 흐름이 도착한 순간 조건을 **한 번** 평가해 True / False 출력 중 한쪽으로만 진행한다.
조건은 `[SerializeReference] CommandCondition` 이며 두 계열을 모두 지원한다.

- `CommandCondition` (추상)
  - `bool Evaluate(CommandConditionContext context)`
  - `context` 는 runner 의 그래프 변수 읽기 접근만 제공하는 readonly struct 다(할당 없음).
- **① 게임 상태 조회형**
  - 게임 쪽 데이터를 직접 읽는다. 예: 플레이어 HP 비율, 적 수, 특정 튜토리얼 완료 여부.
  - 프로젝트 전용 조건은 `RequireImplement/Conditions/` 에 클래스를 추가한다.
  - 1단계에서는 검증용으로 고정값을 반환하는 `ConstantCondition` 만 제공하고, 실제 게임 조건은 필요 시 추가한다.
- **② 그래프 변수형(블랙보드)**
  - 그래프 설정 패널에서 변수를 선언한다: 이름, 타입(`Bool` / `Int` / `Float`), 초기값.
  - export 시 이름을 **타입별 인덱스**로 변환한다. 런타임은 `bool[]` / `int[]` / `float[]` 배열로 보관하므로 박싱과 문자열 조회가 없다.
  - 신규 명령 `SetVariable`: 변수에 값을 대입하거나 증감한다. 출력 1개.
  - 신규 조건 `VariableCondition`: 변수와 상수를 비교한다(==, !=, <, <=, >, >=; Bool 은 ==/!=).
  - 노드에서 변수를 참조할 때는 에디터에서 이름 드롭다운으로 고르고, 데이터에는 인덱스로 저장한다. 변수를 삭제하거나 이름을 바꾸면 검증기가 깨진 참조를 오류로 표시한다.
  - 변수 값은 SavePoint 저장에 포함된다(5.4). 재시작 시에는 초기값으로 되돌린다.
- 조합: 처음에는 조건 1개만 둔다. AND/OR 가 필요해지면 `AllCondition` / `AnyCondition`(자식 조건 배열)을 추가해 확장한다.
- 병렬 흐름이 같은 변수를 쓸 때는 단일 스레드이므로 경쟁 상태는 없다. 대신 기록 순서는 도착 순서를 따른다(문서화만).

## 6. 런타임 실행 (`CommandGraphRunner`, 순수 C#)
- 그래프 1개의 실행 인스턴스다. 같은 에셋을 여러 runner 가 동시에 실행할 수 있다.
- 활성 흐름 목록을 가진다. 각 흐름은 풀링된 `CommandExecution` 이다. 현재 노드 인덱스(런타임 데이터 기준), 상태 객체, fork id 를 보유한다.
- 그래프 변수 값(5.5)은 runner 가 보유한다. 흐름끼리 공유한다.
- 진행: `Complete(port)` → 인접 배열 조회 → 다음 노드 진입. 대상이 없으면 해당 흐름을 종료한다. 모든 흐름이 끝나면 그래프 완료 이벤트를 낸다.
- **재귀 방지 (트램펄린)**
  - `OnEnter` 안에서 즉시 `Complete` 가 호출될 수 있다(`MoveNextImmediate`, 동기 명령).
  - 이 경우 재귀 대신 대기 큐에 넣고, runner 의 단일 루프에서 처리한다.
  - 같은 프레임 내 진입 횟수에 상한을 두어 무한 루프를 Assert 로 검출한다.
- `Join`: runner 가 nodeId 별 도착 카운트를 보관한다. `All` 이 충족되면 1개 흐름으로 합친다.
- **흐름 계보(fork id)**
  - `Parallel` 이 만든 흐름마다 부모 fork id 를 기록한다.
  - `Join Any` 가 정지시키는 "나머지 흐름"은 같은 fork id 를 가진 형제 흐름으로 한정한다. 무관한 병렬 흐름을 잘못 정지시키지 않기 위함이다.
- 되돌리기(Undo)는 **없다**(2026-12-07 제거, 9.9). 흐름은 방문 이력을 보관하지 않는다. 이전 단계로 돌아가는 진행은 그래프에 되돌아가는 연결을 그려 만든다.
- Stop: 활성 흐름 전부에 `OnStop` 을 호출한 뒤 상태와 execution 을 풀에 반환한다. `Complete` 처리 중 Stop 이 호출되는 경우(재진입)는 플래그로 지연 처리한다.
- SavePoint: 노드 플래그가 아닌 `SavePoint` 명령으로 구현한다(5.4).
- 진행 저장소 `ICommandProgressStore`
  - 기능: 저장 / 조회 / 삭제(identifier 단위).
  - 프로젝트에 세이브 시스템이 아직 없으므로 인터페이스로 분리해, 나중에 세이브 시스템이 생기면 구현체만 교체한다.
  - **초기 구현체 `JsonFileCommandProgressStore`**(9.1 답변 2)
    - 경로: `Application.persistentDataPath/CommandProgress/{identifier}.json`
    - 형식: `JsonUtility` 로 직렬화하는 `CommandProgressRecord`(`identifier`, `sourceHash`, `savePointIndex`, `isCompleted`, 그래프 변수 값 배열 — 5.5)
    - 쓰기: 임시 파일에 먼저 쓴 뒤 교체한다. 쓰는 도중 종료되어도 파일이 깨지지 않게 하기 위함이다.
    - 실패 처리: 파일 없음, 읽기/쓰기 실패, JSON 파손, `sourceHash` 불일치는 모두 **명시적으로 처리**한다. 에러/경고 로그를 남기고 "저장 없음"으로 간주해 처음부터 시작한다.
    - I/O 예외를 잡으려면 try/catch 가 필요하다. CLAUDE.md 의 예외 규칙(파일 I/O 는 명시 처리) 해석에 따라 **이 클래스 내부의 파일 I/O 호출에 한해** 사용한다(13.2 참고).

### 6.1 진행 정책 (9장 답변 b, 9.1 답변 3 반영)
그래프 창의 설정 패널에서 그래프마다 지정한다. 지정값은 export 시 데이터에 포함된다.

| 설정 | 값 | 의미 |
|---|---|---|
| `progressPolicy` | `AlwaysFromStart` | 진행을 저장하지 않는다. 언제나 초기 상태로 시작 |
| | `ResumeFromSavePoint` | 마지막 SavePoint 부터 재개. 저장이 없으면 처음부터 |
| `resetFlag` (`CommandResetFlag`) | `None` | 현재는 `None` 만 둔다(확장 지점) |

- **`CommandResetFlag` 정리**
  - `ResetByExit...` / `UnSaveEndByExit...` 값은 **모두 삭제**하고 `None` 만 남긴다(`RequireImplement/CommandResetFlag.cs`).
  - 기존 값은 마땅한 방법이 없어 넣었던 파생형이며 상시 필요하지 않다(사용자 답변).
  - 필요해지면 값을 추가하고 6.3 의 씬 종료 처리에서 분기한다.
- 처음부터 다시 시작해야 하는 경우(예: 전투 튜토리얼 패배 후 처음부터)에는 게임 코드가 `CommandSystem.ResetProgress(identifier)` 를 호출해 저장을 지운다.
- 씬 종료 시 실행 중인 runner 는 정지만 한다. 저장된 진행은 정책에 따라 유지된다(`AlwaysFromStart` 는 애초에 저장하지 않음).
- 시작 조건 `BeginCommandConditionType.Once`
  - "한 번 완료된 그래프는 다시 시작하지 않음"이라는 의미다.
  - 완료 기록은 진행 저장소에 함께 저장한다(완료 플래그).

### 6.2 일시정지 (9장 답변 7 반영)
- `CommandSystem.SetPauseInternal` / `SetResumeInternal` 은 `Time.timeScale` 대신 `TimeManager.Instance.SetGameSpeed` 를 사용한다.
- 일시정지 직전의 속도를 보관했다가 재개 시 복원한다. 1.0 고정 복원이 아니다. 중복 일시정지는 카운트로 관리해 마지막 해제 시에만 복원한다.
- 위험
  - `TimeManager` 에는 일시정지 소유자 개념이 없다.
  - 커맨드 일시정지 중에 다른 코드(예: `Battle.OnStart` 의 `SetGameSpeed(1.0f)`)가 속도를 바꾸면 덮어쓰인다.
  - `TimeManager` 에 일시정지 스택을 넣는 것은 범위 밖이라 보고만 하고, 필요해지면 별도 작업으로 진행한다.

### 6.3 진입점과 씬 연결
- 진입점
  - `CommandSystem.CreateNewCommandBehaviour(identifier, ...)` 를 runner 생성/시작으로 연결한다. 현재는 빈 구현이고 호출하는 곳도 없다.
  - 기존 `contextIndex` 인자는 의미가 없어지므로 제거한다. 시작 위치는 진행 저장소와 정책으로 결정한다.
- 데이터 로드 시점 **(기본안, 구현 중 변경 가능)**
  - 첫 `OnEnterScene` 에서 Addressables 라벨 `CommandData` 비동기 로드를 1회 시작하고, 로드한 데이터는 해제하지 않고 유지한다.
  - 로드 완료 전에 들어온 `CreateNewCommandBehaviour` 요청은 대기열에 보관했다가 완료 후 처리한다.
  - 이렇게 하면 `PreSceneLoadProcess` 와 `PreLoadCondition` 은 수정하지 않아도 된다.
  - **`CommandSystem.OnEnterScene(MonoBehaviour)` 를 호출하는 곳이 없다.**
    - 코루틴 경로에서 `monoBehaviour` 가 null 이라, `WaitForSeconds` 실행 시 NRE 가 난다.
    - `SceneInstance.PreLoad` 에서 `CommandSystem.OnEnterScene(this)` 를 호출하도록 연결한다. 씬 종료 시 `SceneInstance.Release` 에서 활성 runner 를 정리한다.
  - **`SceneInstance.Release` 가 호출되지 않던 문제 (1단계에서 발견, 9.2-4)**
    - Single 모드 전환은 `sceneUnloaded`(이전 씬 오브젝트 파괴) → `activeSceneChanged` 순서라, `GameManager.ActiveSceneChanged` 의 `if (sceneInstance != null)` 이 항상 거짓이었다.
    - `GameManager.LoadScene(sceneName)` 을 추가해 **로드 요청 전에** `Release` 를 호출한다. `ActiveSceneChanged` 는 더 이상 `Release` 를 부르지 않고, 이 경로를 거치지 않은 전환을 Assert 로 검출한다. 씬 전환은 반드시 `GameManager.LoadScene` 을 쓴다.
    - 주의: `Release` 후 실제 씬 교체까지 1프레임 동안 이전 씬의 `Update` 가 더 돈다(Title 에서는 영향 없음).
  - `BeginCommandCondition.IsBeginAble(CommandContextNode)` 는 제거되는 타입을 받는다. 런타임에서 조회하는 것은 데이터 에셋이므로 `IsBeginAble(CommandGraphData)` 로 시그니처를 바꾼다.
  - 정적 상태 초기화
    - 현재 Enter Play Mode Options 는 꺼져 있다(`ProjectSettings/EditorSettings.asset`, `m_EnterPlayModeOptionsEnabled: 0`). 따라서 Play Mode 진입 시 도메인 리로드로 정적 상태가 초기화된다.
    - 이 옵션을 켜면 도메인 리로드가 생략된다. 그때는 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` 로 `CommandSystem` 정적 컬렉션과 runner 레지스트리를 비우는 처리가 필요하다.
  - 진행 정책(6.1) 처리를 위해 활성 runner 레지스트리를 둔다.
- 기존 `CommandContextNode` SO 는 6단계에서 삭제했다(그래프 노드로 대체).
- `CommandContextContainer` 는 편집용 `CommandGraph` 와 런타임용 `CommandGraphData` 로 나뉘어 대체되었고 6단계에서 삭제했다.
- **`SceneInstance` 수정 사항** (9장 답변 8 승인, CommandSystem 범위 밖 파일)
  - `PreLoad`: `CommandSystem.OnEnterScene(this)`
  - `SetPreLoadState`: `OnStart()` 후 `IsStarted = true` + `CommandSystem.NotifySceneStarted()`
  - `Release`: `CommandSystem.OnExitScene()` 에서 활성 runner 를 정지·정리한다(`resetFlag` 확장 시 여기서 분기)

## 7. 에디터 (`Assets/Script/CommandSystem/Editor/Graph/`)
| 클래스 | 역할 |
|---|---|
| `CommandGraphWindow : EditorWindow` | `[OnOpenAsset]` 더블클릭 열기. 툴바(저장/검증/프레임 맞춤). 좌측 캔버스 + 우측 인스펙터 |
| `CommandGraphCanvas` | 루트. 그리드/엣지/노드 레이어를 담는 content 컨테이너를 `style.translate` / `style.scale` 로 줌·팬 (`VisualElement.transform` 은 6000.3 에서 Obsolete — 사용 금지) |
| `GridBackground` | `generateVisualContent` + `Painter2D` 로 격자 |
| `CommandEdgeLayer` | 모든 연결을 요소 1개에서 베지어로 그림(요소 수 최소화). 드래그 중 임시 연결선 |
| `CommandNodeView` / `CommandPortView` | 제목, 입력 포트 1개, 출력 포트 N개, 선택/오류/실행 중 표시(5단계: 헤더 배지) |
| `PanZoomManipulator` | 휠 줌(포인터 기준), 중클릭/Alt+드래그 팬 |
| `NodeDragManipulator` | 노드 클릭 선택(Shift 추가 / Ctrl 토글) + 선택된 노드 일괄 이동(드래그 1회 = Undo 1단계) |
| `RectSelectManipulator` | 빈 곳 드래그 사각 선택, Shift 추가 / Ctrl 토글, 빈 곳 클릭 시 선택 해제 |
| `EdgeConnectManipulator` | 포트 드래그로 연결/재연결(출력 포트 연결 교체). 입력 포트에서 출력 포트로도 연결. 해제는 포트 우클릭 메뉴(9.5-5) |
| `CommandNodeCreateDropdown : AdvancedDropdown` | 우클릭/스페이스로 노드 검색·생성. 포트에서 드래그해 빈 곳에 놓으면 생성 후 자동 연결 |
| `CommandNodeInspector` | 선택 노드의 `nodes[i].context` 를 `PropertyField` 로 표시(SerializedObject 바인딩) |
| `ManagedReferenceTypeDrawer` | 노드 내부의 `[SerializeReference]` 필드용 타입 선택 드로어. 대상은 Branch 의 `CommandCondition`, 그래프의 `beginCondition` 등이다. `PropertyField` 는 managed reference 의 타입 선택 UI 를 제공하지 않는다고 보고 직접 만든다. 구현(4단계): 런타임 표식 `[ManagedReferenceType]` 을 필드에 붙여 연결(9.5-2) |
| `CommandGraphEditModel` | 모든 편집 연산을 한 곳에서 처리: Add/Remove/Move/Connect/Disconnect(+ 진입 노드 지정, 끊긴 연결 정리). Copy/Paste 는 5단계. `Undo.RecordObject` + `SetDirty`. `Undo.undoRedoPerformed` 시 뷰 재구성 |
| `CommandGraphValidator` | 진입 노드 없음, 포트 중복 연결, Join 입력 부족, 도달 불가 노드, null context(타입 누락), Join 데드락 가능성(Branch 한쪽만 Join 에 연결) 경고, **병렬 구간 내 SavePoint 오류**, identifier 중복 오류, 깨진 그래프 변수 참조 오류. Export 전 필수 실행 |
| `CommandGraphExporter` | 그래프 → `CommandGraphData` 변환(4.3). 해시 계산, 깊은 복사, Addressables 라벨 지정 |
| `CommandGraphSaveHook` / `CommandGraphBuildCheck` | 저장 시 자동 export(`AssetModificationProcessor`) / 빌드 전 최신 여부 검사(`IPreprocessBuildWithReport`) |
| `CommandGraphSettingsPanel` | 그래프 설정 UI: identifier, 진행 정책, `resetFlag`, 시작 조건, 그래프 변수 선언(추가/삭제/이름·타입·초기값), 자동 export 여부 |
| `GraphVariableReferenceDrawer` | 노드 인스펙터에서 그래프 변수를 이름 드롭다운으로 선택하는 드로어 |
| `CommandGraph.uss` | 스타일 |

- 뷰·창 클래스(3단계 이후)는 `Editor/Graph/View/` 에 둔다(9.4-1). `CommandGraphEditor` 인스펙터는 요약·export 상태·"그래프 열기" 버튼만 둔다.
- 기존 `CommandContextContainerEditor.cs` 는 3단계에서 안내 문구만 표시하는 인스펙터로 교체했고(9.4-2), 6단계에서 `CommandContextNodeEditor.cs` 와 함께 삭제했다.
- 공용 헬퍼 `Assets/Script/Editor/EditorUtility.cs` 의 `DrawScriptHeader` / `DrawProperty` 를 재사용한다.
- **이름 충돌 주의**
  - 프로젝트의 전역 `EditorUtility` 정적 클래스가 에디터 어셈블리 전체에서 `UnityEditor.EditorUtility` 를 가린다.
  - 그래서 `EditorUtility.SetDirty(...)` 는 컴파일 에러가 난다.
  - 에디터 코드에서는 `UnityEditor.EditorUtility.SetDirty` 처럼 전체 이름으로 쓴다. 헬퍼 클래스 이름 변경은 범위 밖이므로 하지 않는다.
- 복사/붙여넣기 시 nodeId 를 새로 발급하고, 선택 범위 내부 엣지만 ID 를 재매핑해 복제한다(5단계 구현, 9.6).
- (선택) Play Mode 디버그: 실행 중 노드를 하이라이트한다. 구현(5단계): 별도 레지스트리 대신 `CommandSystem.ActiveRunners` 를 100ms 마다 읽기 전용으로 조회한다(9.6-4).

## 8. 예상 이슈와 대응
| 이슈 | 대응 |
|---|---|
| `SerializeReference` 대상 클래스 이름 변경/삭제 시 데이터 유실 | 이름 변경 시 `[MovedFrom]` 사용. 타입 누락 노드는 검증기에서 경고하고 그래프에는 "Missing" 노드로 표시 |
| Undo 후 뷰와 데이터 불일치 | 뷰는 상태를 보유하지 않고, Undo/Redo 시 데이터로부터 전체 재구성 |
| `PropertyField` 바인딩 경로가 노드 삭제 후 어긋남 | 삭제/재정렬 후 인스펙터 재바인딩 |
| 줌 시 텍스트 흐림, 대형 그래프 성능 | content `style.scale` + `style.transformOrigin` 사용, 엣지는 단일 요소에서 그림. 줌 범위 제한 |
| 동기 명령 연속 진입으로 스택 오버플로/무한 루프 | 트램펄린 큐 + 프레임당 진입 상한 Assert |
| Join 데드락(도착하지 않는 입력) | Join `Any` 모드 제공 + 검증기 경고 |
| Play Mode 중 에셋 오염 | 에셋은 읽기 전용. 실행 상태는 runner 만 보유 |
| Assembly-CSharp 은 테스트 asmdef 에서 참조 불가 | 자동 테스트 대신 `script run` 스모크 스크립트로 검증 |
| 그래프 identifier 중복 | 데이터 로드 시 + 빌드 전 검사에서 검출 |
| 그래프 수정 후 export 누락 (런타임이 옛 데이터로 동작) | 저장 시 자동 export, 창에 "export 필요" 표시, 빌드 전 해시 비교로 빌드 중단 |
| 재 export 후 저장된 SavePoint 인덱스 불일치 | `sourceHash`(내용 해시) 비교, 다르면 처음부터 + 경고 |
| 재개 직후 로딩 중 명령 발동 | `SavePoint.waitSceneOnResume` |
| 커맨드 일시정지가 다른 코드의 `SetGameSpeed` 에 덮어쓰임 | 보고 사항(6.2). `TimeManager` 일시정지 스택은 별도 작업 |
| `Join Any` 가 무관한 병렬 흐름까지 정지 | fork id 로 형제 흐름만 정지 |
| 에디터 코드의 `EditorUtility` 이름 충돌 | `UnityEditor.EditorUtility` 전체 이름 사용 |
| `VisualElement.transform` Obsolete | `style.translate` / `style.scale` 사용 |
| 코루틴 호스트(`OnEnterScene`) 미연결로 대기 명령 NRE | `SceneInstance.PreLoad` 에서 연결 |

## 9. 질문과 답변 (2026-11-28)
| # | 질문 | 답변 | 반영 위치 |
|---|---|---|---|
| a(1) | 그래프 에셋 로드 방식 | 그래프는 에디터 전용. Export 로 데이터 에셋을 뽑고, 런타임은 데이터 에셋만 로드. Export 로 최신화 자동화 | 4장 |
| b(2) | `CommandResetFlag` 의미 | 실행 도중 초기화하거나 위치를 저장해 재사용하는 경우가 있음(예: 전투 튜토리얼 패배 → 처음부터 또는 저장 위치부터). 반대로 언제나 초기 상태인 경우도 있음. 그래프 에셋 UI 에서 변경 가능해야 함 | 6.1 |
| c(3) | SavePoint 저장 위치·시점 | 데이터 작업자가 직접 지정(명령 클래스로). 저장이 없는 경우도 있으며, 그때는 처음부터 | 5.4 |
| d(4) | `WaitEnterScene` 의도 | 씬 로드 후 기초 로드·생성이 끝난 뒤 다음 명령이 동작하도록 하는 대기 명령(로딩 중 갑작스러운 튜토리얼 방지) | 5.4 |
| e(5) | `WaitForSeconds` 이름 변경 | 현행 유지 | 5.3 |
| f(6) | Branch 조건 | 게임 상태 조회형 + 그래프 변수형 둘 다 | 5.5 |
| 7 | 일시정지를 `TimeManager` 로 통일 | 통일 | 6.2 |
| 8 | 코루틴 호스트를 `SceneInstance` 에 연결 | 승인(R&D 목적, 전체 검토 후 재고 가능) | 6장 `SceneInstance` 수정 사항 |

### 9.1 추가 질문과 답변 (2026-11-28)
| # | 질문 | 답변 | 반영 위치 |
|---|---|---|---|
| 1 | Branch 조건 종류 | ③ 둘 다(게임 상태 조회 + 그래프 변수) | 5.5 |
| 2 | 진행 저장소 초기 구현체 | `persistentDataPath` JSON 파일 | 6장 진행 저장소 |
| 3 | 기존 `CommandResetFlag` 해석 | `UnSaveEnd...` 등 파생값 삭제. `None` 만 있어도 무방 | 6.1 |

### 9.2 구현 중 결정 사항 (1단계, 2026-11-28)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | 시그니처 변경으로 컴파일이 깨지는 `CommandContextNode` / `CommandContextContainer` 처리 | 1단계에서는 실행 메서드만 제거하고 직렬화 필드·인스펙터는 유지. 파일 삭제는 6단계 | 1.1 |
| 2 | 시작 조건 Once + 정책 AlwaysFromStart 의 완료 기록 | Once(`RequiresCompletionRecord`)가 있으면 정책과 무관하게 **완료 플래그만** 저장. SavePoint 위치는 저장 안 함. "AlwaysFromStart 는 파일 없음" 검증은 Once 없는 그래프에만 적용 | 6.1, `OnceBeginCondition` |
| 3 | 스모크 스크립트 커밋 | `AgentScripts/CommandGraphSmoke.cs` 커밋에 포함 | 12장 |
| 4 | `SceneInstance.Release` 미호출(기존 버그) | `GameManager` 도 수정: `LoadScene` 추가, `Title` 이 사용 | 6.3 |
| 5 | (구현 세부, 보고) 짝 없는 Join | 단순 합류로 동작. Join Any 가 무관한 형제 흐름을 정지시키지 않도록 함 | 4.2 |
| 6 | (구현 세부, 보고) 범위 밖 Undo | Assert 후 요청만 버리고 현재 노드 유지(흐름이 멈춘 채 남지 않게). **2026-12-07 Undo 제거로 폐기**(9.9) | 6장 |
| 7 | (구현 세부, 보고) 프레임당 진입 상한(4096) 초과 | Assert 후 runner 스스로 중단하고 `CommandSystem` 에 통지해 레지스트리에서 정리. 진행 기록은 건드리지 않음 | 6장 트램펄린 |
| 8 | (구현 세부, 보고) `JsonFileCommandProgressStore` 의 try 범위 | 파일 읽기와 같은 블록에서 `JsonUtility.FromJson`(파손 JSON 예외)까지 처리 | 6장 진행 저장소, 13.2 |
| 9 | (구현 세부, 보고) `WaitForSeconds` 시간 기준 | 기존과 같이 실시간(`WaitForSecondsRealtime`). 일시정지(GameSpeed 0) 중에도 흐른다. 게임 시간 기준이 필요하면 별도 결정 | 5.3 |

- 남은 질문: 없음. 구현 중 새로 생기는 결정 사항은 이 절에 추가하고 사용자에게 묻는다.

### 9.3 2단계 결정 사항 (2026-11-29)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | export 데이터 위치·이름 | 그래프 옆 `{그래프이름}_Data.asset` | 4.3 |
| 2 | Addressables 그룹 | `CommandData` 그룹 신설(기본 로컬 그룹 스키마 복사) | 4.3 |
| 3 | `exportVersion` 증가 규칙 | 해시가 바뀔 때만 | 4.3 |
| 4 | Parallel–Join 짝 결정 | **자동 추론**: 각 분기에서 처음 만나는 Join 의 합집합이 1개면 짝, 2개 이상이면 오류(모호), 0개면 짝 없음. 중첩 Parallel 은 재귀로 짝을 구한 뒤 그 Join 다음부터 탐색 | `CommandGraphAnalysis` |
| 5 | (구현 세부, 보고) 짝 Join 의 `incomingCounts` | 들어오는 **연결 수가 아니라 연결된 Parallel 분기 수**를 넣는다. 분기 안에서 Branch 두 경로가 같은 Join 으로 들어가도 흐름은 1개이므로 연결 수를 쓰면 데드락. 짝 없는 Join 은 연결 수 | 4.2, Exporter |
| 6 | (구현 세부, 보고) 짝 추론의 제약 | 병렬 구간 안에서 Branch 경로 합류용 Join 을 쓰면 "처음 만나는 Join" 이 여러 개가 되어 모호 오류가 난다. 구간 안에서는 합류 없이 각 경로를 짝 Join 으로 직접 연결한다 | 검증기 메시지 |
| 7 | (구현 세부, 보고) 검증기 추가 항목 | 명령 인스턴스 공유, Branch 조건 없음, Bool 변수에 Add / 대소 비교, 짝 없는 중첩 Parallel 흐름이 바깥 Join 에 도착, Join 이 여러 Parallel 의 짝, Parallel 구간 순환 | 7장 |
| 8 | (구현 세부, 보고) 스모크 정리 | 테스트가 만든 빈 `CommandData` 그룹·라벨은 Cleanup 에서 제거한다. 실제 첫 export 때 다시 만들어진다 | 13.3 |

### 9.4 3단계 결정 사항 (2026-11-29)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | 새 파일 위치 | `Editor/Graph/View/` 하위 폴더 신설 | 1.1 |
| 2 | 구 `CommandContextContainerEditor` | Container 에는 연결된 그래프가 없으므로 안내 문구만 표시. 미사용 `.Impl.cs` 삭제 | 1.1 |
| 3 | 검증용 샘플 그래프 | `Samples/SampleCommandGraph.asset` 커밋(identifier 90001, 자동 export 끔). 스모크 `CreateSample` 로 재생성 가능 | 12장 |
| 4 | 커밋된 샘플이 빌드 전 검사를 실패시키는 문제 | `CommandGraph.excludeFromBuildCheck` 추가. 켜진 그래프는 빌드 전 검사와 `Export All` 에서 제외(개별 Export 는 가능). 샘플은 켜 둠 → Addressables 설정 변경 없음 | 4.3, `CommandGraphBuildCheck` |
| 5 | 설정 패널의 시작 조건(SerializeReference) | 3단계는 현재 타입 이름과 값 표시만. 타입 선택은 4단계 `ManagedReferenceTypeDrawer` | 7장 |
| 6 | (구현 세부, 보고) 연결선 레이어 위치 | content(줌 변환) 밖, 캔버스 크기로 두고 포트 위치를 `ChangeCoordinatesTo` 로 변환해 그림. 선 두께는 배율에 비례. content 가 크기 0 이어도 잘림·컬링 영향 없음 | 7장 |
| 7 | (구현 세부, 보고) 데이터 변경 감지 | 창이 250ms 마다 `GetDirtyCount` 를 비교하고 `Undo.undoRedoPerformed` 도 구독해 캔버스 전체 재구성 + 검증·해시 재계산. 에셋 삭제 시 빈 상태로 전환. 코드로 그래프를 고치면 `SetDirty` 가 필요 | `CommandGraphWindow` |
| 8 | (구현 세부, 보고) 창 상태 유지 | 그래프 참조와 줌·팬을 창에 직렬화해 도메인 리로드 후 복원(확인함). 창은 1개를 재사용. 새 창은 1280×720, 최소 640×360 | `CommandGraphWindow` |
| 9 | (구현 세부, 보고) `[OnOpenAsset]` 시그니처 | 6000.3 에서 `InstanceIDToObject(int)` 가 Obsolete 라 `(EntityId, int)` + `EntityIdToObject` 사용 | 2장 API |
| 10 | (구현 세부, 보고) 변수 선언 표시 | `CommandGraphVariableDrawer` 로 타입에 맞는 초기값 필드만 표시 | 설정 패널 |

### 9.5 4단계 결정 사항 (2026-11-29)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | 4단계 파일 목록 | 제시한 목록대로 진행(`View/`) | 1.1 |
| 2 | `[SerializeReference]` 타입 선택 UI 연결 방식 | **표식 속성 방식**: 런타임 `ManagedReferenceTypeAttribute`(PropertyAttribute)를 `Branch.condition`, `CommandGraph.beginCondition` 에 붙이고 `ManagedReferenceTypeDrawer` 가 그린다. 기본 인스펙터·중첩 필드·리스트 요소에서도 동작. 새 SerializeReference 필드는 속성만 붙이면 된다 | 7장 |
| 3 | 포트 수 감소로 범위 밖 포트에 남은 연결 | **자동 정리**. 창이 데이터 변경을 감지(dirty count)하면 `PruneDanglingEdges` 를 별도 Undo 단계("끊어진 연결 정리")로 실행. Undo/Redo 로 인한 갱신에서는 정리하지 않는다(정리를 Undo 할 수 없게 되는 것을 막음). Missing 노드의 연결은 포트 수를 알 수 없어 건드리지 않음 | `CommandGraphWindow.Refresh` |
| 4 | (구현 세부, 보고) Undo 단위 | 편집 모델의 각 연산은 `Undo.IncrementCurrentGroup` 후 기록해 항상 1단계. 노드 생성 + 자동 연결도 1단계. 노드 드래그는 놓을 때 1회 기록. 인스펙터·설정 패널 값 변경은 바인딩이 자동 기록 | `CommandGraphEditModel` |
| 5 | (구현 세부, 보고) 연결 해제 조작 | 출력 포트를 빈 곳에 놓으면 노드 생성 메뉴가 뜨므로, 해제는 포트 우클릭 "연결 해제" / 입력 포트·노드 우클릭 "들어오는 연결 모두 해제" 로 한다. 자기 자신과의 연결은 만들지 않는다 | `EdgeConnectManipulator`, 캔버스 메뉴 |
| 6 | (구현 세부, 보고) 키 입력 | Delete/Backspace·F·Ctrl+A 는 에디터 공용 명령(`SoftDelete`/`Delete`, `FrameSelected`, `SelectAll`)을 `ValidateCommand`/`ExecuteCommand` 에서 처리. 처리하지 않으면 Delete 가 프로젝트 창의 에셋 삭제 같은 전역 명령으로 넘어갈 수 있음. Space: 포인터 위치에 생성 메뉴, Esc: 선택 해제 | `CommandGraphCanvas` |
| 7 | (구현 세부, 보고) 생성 메뉴 위치 | `AdvancedDropdown.Show` 의 GUI → 화면 변환 기준이 UI Toolkit·메뉴 콜백에서 보장되지 않아, 창 화면 좌표 + 패널 좌표로 원하는 화면 위치를 구하고 현재 변환의 역으로 넘긴다. 열린 위치가 기대값과 같음을 확인(1프레임 뒤 적용) | `CommandNodeCreateDropdown.Show` |
| 8 | (구현 세부, 보고) 노드 인스펙터 재바인딩 | 노드 인덱스·`managedReferenceId` 가 바뀔 때만 다시 바인딩. 값 입력마다 캔버스가 재구성되어도 입력 포커스가 유지됨. 타입 선택 드로어도 참조가 바뀔 때만 하위 필드를 다시 만든다 | `CommandNodeInspector` |
| 9 | (구현 세부, 보고) 생성 메뉴 분류 | `CommandContextType` 으로 흐름(Branch/Parallel/Join/End) / 데이터(SavePoint/SetVariable) / 명령(그 외). 노드 색과 같은 분류(`CommandNodeView.GetCategory`) | `CommandNodeCreateDropdown` |
| 10 | (구현 세부, 보고) 변수 참조 드로어 | 그래프 안에서는 선언된 변수 드롭다운(이름·타입 복사, 인덱스 -1). 이름 없음·선언 없음·타입 불일치는 빨간 표시. 그래프 밖(데이터 에셋)에서는 이름·타입·인덱스 읽기 전용 | `GraphVariableReferenceDrawer` |

### 9.6 5단계 결정 사항 (2026-11-29)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | 5단계 파일 목록, 디버그 하이라이트 포함 여부, 클립보드 위치 | 제시한 목록대로. 디버그 하이라이트 포함. 클립보드는 **시스템 클립보드**(`systemCopyBuffer`, JSON 문자열, 머리말 `CommandGraphClipboard/1`) — 다른 그래프로·도메인 리로드 후 붙여넣기 가능 | 1.1 |
| 2 | 머리말은 있지만 JSON 이 깨진 클립보드 | **처리하지 않음**(try/catch·사전 검사 없음). 잡아도 복구할 방법이 없고 결론은 "기존 데이터 유지"로 같다. `EditorJsonUtility` 예외는 노드 추가 전에 나므로 그래프·Undo 는 바뀌지 않고, UI 이벤트 콜백 예외는 Unity 가 콘솔 로그로 남겨 원인 확인이 된다. 머리말 없는 일반 텍스트는 붙여넣기 불가로 거른다(메뉴 비활성) | `CommandGraphClipboard.TryDeserialize`, 13.2 |
| 3 | 값 필드 표시(4단계 보고 사항) | 런타임 표식 `[VariableTypeField(nameof(variable), 타입)]` 을 `SetVariable` · `VariableCondition` 의 bool/int/float 값 필드에 붙이고, 같은 객체의 변수 참조 타입과 같을 때만 표시. 4단계 표식 방식과 같은 원칙 | `VariableTypeFieldDrawer` |
| 4 | (구현 세부, 보고) 디버그 하이라이트 방식 | 데이터의 `sourceGraphGuid` 로 그래프를 찾고, `sourceHash` 가 현재 그래프 해시와 같을 때만 데이터 인덱스 → 그래프 노드 순서로 변환해 표시. 다르면 `Outdated`("export 필요")로 표시를 막는다. 런타임에는 읽기 전용 조회 2개만 추가 | `CommandGraphDebugHighlighter` |
| 5 | (구현 세부, 보고) 붙여넣기 규칙 | 상대 위치 유지, 붙여넣기는 포인터 위치(복사 범위 왼쪽 위 기준), 복제(Ctrl+D)는 +30 이고 클립보드를 바꾸지 않음. 진입 노드 지정은 복사 안 함. 타입을 찾을 수 없는 명령은 건너뜀. 다른 그래프로 붙여넣은 변수 참조는 그 그래프의 선언 기준으로 검증기가 판정 | `CommandGraphCanvas`, `CommandGraphEditModel.PasteNodes` |
| 6 | (구현 세부, 보고) 스타일 | 선택 노드에 붙은 연결 강조(색·두께 1.4배), 헤더 배지(오류 n / 경고 n / 실행 중), 노드 호버, 상태 테두리 우선순위: 실행 중 > 선택 > 오류 > 경고 > 진입 | `CommandGraph.uss` |

### 9.7 6단계 결정 사항 (2026-11-29)
| # | 질문 / 사안 | 결정 | 반영 위치 |
|---|---|---|---|
| 1 | 삭제 대상 | `CommandContextNode.cs`, `CommandContextContainer.cs`, `Editor/CommandContextNodeEditor.cs`, `Editor/CommandContextContainerEditor.cs`, 빈 에셋 `CommandContextContainer.asset` · `CommandContextNode.asset`(각 `.meta` 포함) 모두 삭제. 사전 조사: 코드 참조는 서로의 인스펙터뿐, 에셋 GUID 는 씬·프리팹·에셋·Addressables 어디에도 없음 | 1.1 |
| 2 | 삭제 후 미사용 enum | 둘 다 삭제: `BeginCommandConditionType`(구 Node 전용), `CommandContextGroupType`(이미 미사용) | 1.1 |
| 3 | 범위 밖 `CLAUDE.md` | CommandSystem 설명 중 "CommandContextContainer 커스텀 인스펙터" 문장만 "CommandGraph 그래프 에디터(`CommandSystem/Editor/Graph`, 설계는 이 문서)" 로 갱신(사용자 승인) | CLAUDE.md |

### 9.8 7단계 결정 사항 (2026-11-29, 14장)
1. 진입 노드 지정(`entryNodeId`)은 유지한다. 새 그래프의 기본 진입이 Start 이고, 디버깅용으로 다른 노드로 옮길 수 있다.
2. Start ID = 1, `NO_NODE` = 0 유지. 기존 에셋 마이그레이션 없음(샘플은 `CreateSample --args '[true]'` 로 재생성).
3. Start 미연결(진입 = Start)은 경고. Start 자신은 도달 불가 경고에서 제외.
4. "진입 = Start + Start 연결" 은 빌드 전 검사에서만 강제한다.
5. 진입 노드를 지우면 Start 로 되돌린다.
6. 새 그래프 identifier 는 생성 메뉴에서 기존 최대값 + 1 로 1회 지정한다. `CreateAssetMenu` 를 같은 경로의 `[MenuItem]` + `ProjectWindowUtil.CreateAsset` 으로 바꿨다.
7. 사용자 메모: 써 보고 과스펙이면 7단계 전체를 되돌릴 수 있다. 그래서 변경은 7단계 커밋 하나로 묶는다.

### 9.9 런타임 Undo 제거 (2026-12-07)
1. **경위**
   - 기존 `CommandContextNode.Undo(count)` 는 위치 인덱스만 빼고 다시 진입하는 코드였다.
   - 설계 때 이 기능의 의미를 사용자에게 묻지 않고, 흐름별 이력 스택과 Parallel/Join 경계 규칙을 붙여 그대로 옮겼다.
   - 이 기능은 사용자가 요청한 적이 없다. 9장·9.1 Q&A 에 Undo 항목이 없다.
2. **문제**
   - 지나온 노드의 실행 결과(변수, 저장, 외부 효과)를 되돌리지 않고 위치만 옮긴다. 대상 노드를 다시 실행하므로 `SetVariable` Add 같은 결과가 이중으로 적용된다.
   - Join 을 넘어 병렬 구간 전체를 되돌리는 동작도 정의되지 않았다.
   - `BlockBackspace` 를 "Undo 차단" 으로 잘못 해석했다. 실제 의미는 안드로이드 뒤로가기 차단이다(5.1).
3. **결정**
   - 런타임 Undo 를 제거한다: `CommandExecution.Undo`, 방문 이력, `StepKind.Undo` / `StepKind.Begin`, `UndoNode`.
   - Start 는 `Complete(0)` 로 진행한다. 스모크의 Undo 항목도 삭제한다.
   - `BlockBackspace` 는 유지한다(Undo 와 무관).
4. **다시 필요해질 때**
   - 각 명령이 자기 실행 결과를 역순으로 되돌리는 구조(방문 단위 상태 보관, `OnUndo`)부터 새로 설계한다.
   - 병렬 구간을 넘는 범위와 되돌릴 수 없는 명령의 처리도 함께 정한다.
5. **검증**: 컴파일 에러 0. 런타임 스모크 20/20 통과. Start → WaitEnterScene → Parallel → Join All → SetVariable → Branch 샘플 그래프를 Play Mode 에서 실행해 정상 완료를 확인했다(검증 후 삭제).

#### 5단계 API 요약 (6단계 참고)
- `CommandGraphClipboard`: `Serialize` / `TryDeserialize` / `Copy` / `CanPaste` / `CanDeserialize`, `PREFIX`. `CommandGraphEditModel.PasteNodes(entries, edges, offset)` → 새 ID 목록.
- `CommandGraphCanvas`: `CopySelection` / `CutSelection` / `PasteAt(panelPos)` / `DuplicateSelection`, `ApplyRunningCounts`. 공용 명령 Copy/Cut/Paste/Duplicate 처리.
- `CommandGraphWindow`: `DebugHighlighter`, `DebugText`. `CommandNodeView`: `RunningFlowCount`, `SetRunningFlowCount`, `IssueBadgeText`. `CommandEdgeLayer.SelectedEdgeCount`.
- 런타임: `CommandSystem.ActiveRunners`, `CommandGraphRunner.GetActiveFlowNodeIndex(flow)`.

#### 4단계 편집 API 요약 (5·6단계 참고)
- `CommandGraphEditModel`: `AddNode(type, pos)` → id, `AddNodeConnected(type, pos, anchorNode, anchorPort, fromOutput)`, `RemoveNodes(ids)`, `MoveNodes(ids, positions)`, `Connect` / `Disconnect` / `DisconnectInput`, `SetEntryNode`, `PruneDanglingEdges` / `HasDanglingEdges`, `Changed`. 5단계 Copy/Paste 도 여기에 추가한다.
- `CommandGraphSelection`: `Ids`, `Count`, `Single`, `Set` / `SetRange` / `Add` / `Toggle` / `Clear`, `RemoveMissing(graph)`, `Changed`.
- `CommandGraphWindow`: `EditModel`, `Selection`, `NodeInspector` 추가. `CommandGraphCanvas`: `SetEditContext`, `HostWindow`, `OpenCreateMenu` / `OpenCreateMenuAt`, `DeleteSelection`, `SelectAll`, `FrameSelection`, `GetNodeCanvasRect`, `FindNodeViewOf` / `FindPortViewOf`.
- `CommandEdgeLayer`: `SetPreview` / `ClearPreview` / `HasPreview`, `TryGetConnectorCenter`. `CommandNodeView.SetPosition`(드래그 미리보기).
- 드로어: `ManagedReferenceTypeDrawer.GetCandidateTypes` / `SetType`, `GraphVariableReferenceDrawer.ApplyVariable` / `Describe`.

#### 3단계 에디터 API 요약 (4·5단계 참고)
- `CommandGraphWindow.Open(graph)`, `Graph`, `Canvas`, `StatusText`. 편집 후 `Refresh` 는 dirty count 폴링이 처리한다.
- `CommandGraphCanvas`: `Rebuild(graph)`, `ApplyIssues(result)`, `FindNodeViewOrNull(id)`, `NodeViews`, `SetView` / `Pan` / `ZoomAt(pivot, factor)` / `CanvasToGraph`, `FrameAll` / `FrameNode`, `Translate` / `Scale`, `ViewChanged`. 4단계 조작기는 캔버스에 `AddManipulator` 로 붙인다(팬은 중클릭·Alt+좌클릭만 사용하므로 좌클릭은 비어 있음).
- `CommandNodeView`: `NodeId`, `InputPort`, `GetOutputPortOrNull`, `SetSelected`(표시만), `AddIssue` / `ClearIssues`, `HasError`. `CommandPortView`: `Node`, `Direction`, `PortIndex`, `Connector`.
- `CommandEdgeLayer.DrawnEdgeCount`(검증용). 드래그 중 임시 연결선은 4단계에서 이 레이어에 추가한다.

#### 2단계 편집 API 요약 (3·4단계 참고)
- `CommandGraph`: `AddNode(context, position)` → id, `RemoveNode`, `Connect(from, port, to)`(기존 연결 교체), `Disconnect`, `AddVariable` / `RemoveVariableAt`, `FindNodeIndex` / `FindNodeOrNull`, 속성(identifier, 정책, `EntryNodeId`, `BeginCondition`, `ExportTarget`, `AutoExportOnSave`). **Undo 를 기록하지 않는 저수준 연산**이며, 4단계 `CommandGraphEditModel` 이 Undo 와 함께 감싼다. 노드 ID 는 1 부터(`NO_NODE = 0`).
- `CommandGraphValidator.Validate(graph)` → `CommandGraphValidationResult`(issues, `HasError`, `Analysis`). 이슈는 nodeId 를 가지므로 3단계 노드 오류 표시에 그대로 쓴다.
- `CommandGraphExporter`: `Export(graph, saveAssets, out result)` → Failed / UpToDate / Exported, `TryComputeHash`, `IsUpToDate`, `FindAllGraphs`, `ExportAll`.

#### 1단계 런타임 API 요약 (다음 단계 참고)
- `CommandSystem`: `OnEnterScene` / `NotifySceneStarted` / `OnExitScene`, `CreateNewCommandBehaviour(identifier)`, `ResetProgress`, `IsCompleted`, `RegisterGraphData`(로드 콜백·테스트), `IsSceneStarted`, `IsDataLoaded`, `ActiveRunnerCount`, `ProgressStore`, `COMMAND_DATA_LABEL = "CommandData"`.
- `CommandContext`: `OutputPortCount`, `GetOutputPortName`, `CreateState`, `OnEnter/OnExit/OnStop(CommandExecution)`.
- `CommandExecution`: `Complete(port)`, `GetState<T>()`, `Generation` + `IsValid(generation)`(비동기 콜백 무효화), `Variables`, `ConditionContext`, `IsResumeEntry`. 흐름 노드 전용 `EndFlow` / `Fork` / `ArriveJoin` 은 internal.
- 그래프 변수 참조는 `CommandVariableReference`(이름·타입·인덱스). Exporter(2단계)가 이름으로 인덱스를 채운다.

## 10. 작업 순서
1. 런타임
   - `CommandGraphData`, `CommandContext` 시그니처 변경, `CommandGraphRunner`, 흐름 노드(Branch / Parallel / Join / End)
   - 그래프 변수, `SetVariable`, `CommandCondition`(`ConstantCondition`, `VariableCondition`)
   - `WaitForSeconds` 이전, `WaitEnterScene`, `SavePoint`, 진행 정책, `CommandResetFlag` 를 `None` 만 남기고 정리
   - `ICommandProgressStore` + `JsonFileCommandProgressStore`
   - 일시정지 `TimeManager` 통일
   - `SceneInstance` 연결, Addressables 로드
2. 편집용 데이터와 Export
   - `CommandGraph`, 검증기, Exporter
   - 저장 시 자동 export, 빌드 전 검사
   - 코드로 만든 그래프로 export → 로드 → 실행까지 먼저 검증
3. 에디터 골격: 창, 캔버스, 줌/팬, 그리드, 노드 표시(읽기 전용), 설정 패널
4. 편집: 노드 생성/이동/삭제, 포트 연결, 사각 선택, 인스펙터, 타입 선택 드로어, Undo/Redo
5. 복사/붙여넣기, 스타일, (선택) Play Mode 디버그 하이라이트
6. 기존 `CommandContextNode` / `CommandContextContainer` / 빈 에셋 2개 제거(확인 후) — 완료

각 단계가 끝날 때마다 unity-pipeline 으로 컴파일하고 콘솔 에러 0 을 확인한다.

## 11. 기존 코드에서 발견한 버그
- 새 구조에서 자연 해소되는 것
  - `CommandContextContainer.allNodes` 를 채우는 코드가 없다.
  - `RegisterSavePoint` 가 빈 구현이다.
  - `BeginCommandConditionType.None` 일 때 `beginCondition` 이 null 이라 `IsBeginCommandBehaviour` 에서 NRE 가 난다.
  - 빈 리스트에서 `OnStart` 시 인덱스 예외가 난다.
  - 마지막 명령 완료 후 종료를 통지하지 않는다.
  - 에디터 `CreateCommandContext` 가 항상 null 을 반환하고, `TryCreateBeginCommandBehaviourCondition` 은 미사용이다.
- 범위 밖, 보고만 함
  - ~~`CommandSystem.DelayedInvoke` 가 `WaitForSecondsRealtime` 를 풀에 반환하지 않는다.~~ → 1단계에서 `WaitForSeconds` 재작성 시 함께 수정.
  - `WaitForSeconds` 명령 클래스명이 `UnityEngine.WaitForSeconds` 를 가린다.
  - ~~`WaitEnterScene` 에 대응 클래스가 없다.~~ → 1단계에서 구현.
  - ~~`CommandContextContainer.asset` 에 구버전 `beginCondition` 필드가 잔존한다.~~ → 6단계에서 에셋 삭제.
  - ~~`CommandSystem.OnEnterScene` 을 호출하는 곳이 없다.~~ → 1단계에서 `SceneInstance.PreLoad` 에 연결.
  - `CommandSystem.RegisterDelayedPause` 가 같은 identifier 로 두 번 호출되면 `Dictionary.Add` 에서 `ArgumentException` 이 난다.
  - ~~`CommandSystem.cs` 의 `using` 중복, 미사용 `using UnityEngine.Identifiers`~~ → 1단계에서 정리.
  - `RegisterDelayedPause` 코루틴은 씬 종료 시 정리되지 않는다(`EXECUTED_PAUSE_COROUTINES` 잔존). 일시정지 중 씬이 바뀌면 카운트가 남을 수 있다.
- 1단계에서 새로 발견 (CommandSystem 밖)
  - ~~`GameManager.ActiveSceneChanged` 에서 `SceneInstance.Release` 가 호출되지 않는다~~ → 사용자 승인으로 수정(9.2-4).
  - `PreSceneLoadProcess.ReleaseLoadedAssets` 가 `spriteLabelNames`(`IngameSprite`) 를 해제하지 않는다. Battle 을 두 번째 로드하면 `AddressableBundleLoader` 의 `Asset Name: Icon/*.png` Assert 가 50개 난다(스모크 12번에서 확인, 현재 게임 흐름에는 재로드가 없음).
  - `TimeManager.Init` 을 호출하는 곳이 없다. `Manager<T>.Instance` 는 `new T()` 만 하므로 `GameSpeed` 초기값이 1.0 이 아니라 0 이다(Battle 이 직접 설정해서 드러나지 않음).
  - `GameManager.UnRegisterUpdateableManager` 가 `Remove` 대신 `Add` 를 한다. `GameManager.ClearData` 는 `managers` 를 두 번 순회하고 `updateableManagers` 는 순회하지 않는다.
  - `Title` 은 `SetPreLoadState` 를 거치지 않고 `PreLoad` 에서 `OnStart` 를 직접 호출하므로 `IsStarted` / `NotifySceneStarted` 가 발생하지 않는다(Title 에서 `WaitEnterScene` 은 영원히 대기).
  - `AddressableBundleLoader.LoadAssetsAsync` 는 위치 조회 자체가 실패하면 예외를 던진다. try/catch 금지 규칙 때문에 `CommandSystem` 은 이를 명시 처리하지 못하고 로드 상태가 Loading 에 머문다(개별 에셋 실패 = null 결과는 처리함).

## 11-1. 참고: 같은 세션에서 발견한 다른 시스템 버그 (CommandSystem 과 무관)
2026-12-21 `UIBase` 를 `UIWindowBase` / 새 `UIController` 로 교체하면서 아래 버그는 모두 해결됐다.
- `UIBase.ResetVariables`: `SequenceID = SequenceID;` 로 자기 자신을 대입했다. → `UIBase` 삭제, 대기열 순번은 `UIWindowRequest.SequenceID` 가 담당.
- `UIController.CloseUI`
  - `sequenceDisplayUI` 가 null 일 때 NRE 가 났다.
  - 닫은 뒤 `sequenceDisplayUI` 를 null 로 되돌리지 않아 다음 대기 UI 가 표시되지 않았다.
  - `cachedUis.TryGetValue` 실패 시 null 리스트에 `Add` 했다.
  - → `UIController` 를 다시 작성. 창의 `Closed` 이벤트에서 목록을 정리하고 다음 요청을 연다.
- `UIBaseComparer`: 우선순위만 비교해 같은 우선순위의 순서가 보장되지 않았다. → `UIWindowRequestComparer` 가 우선순위 다음 순번을 비교.
- `UIBase.VisibleUI` / `InvisibleUI`: SafeArea 미지정 시 NRE 가 나고, 반복 호출 시 중복 등록됐다. → `UIWindowBase` 가 SafeArea 를 필수로 검사하고 열기/닫기 시작 시점에 한 번씩 등록/해제.
- 함께 발견: `PriorityQueue.heap` 을 생성하지 않아 `UIController.Show` 가 NRE 가 났다. → `heap` 생성.

## 12. 검증 계획
- 컴파일: `unity command script recompile` → `recompile_status` 가 completed, `console status` 의 consoleErrors 가 0.
- 런타임 스모크
  - `AgentScripts/CommandGraphSmoke.cs`(Assets 밖)를 `unity command script run` 으로 실행한다.
  - 코드로 Parallel → WaitForSeconds ×2 → Join → Branch → End 그래프를 만들고 Play Mode 에서 실행한다.
  - 진입/완료 순서 로그, 동시 2회 실행 독립성을 확인한다.
  - Export 왕복: 코드로 만든 `CommandGraph` → export → `CommandGraphData` 의 배열과 해시를 확인한다. 그래프를 수정하면 해시가 달라지는지도 확인한다.
  - 진행 정책
    - `ResumeFromSavePoint` 그래프: SavePoint 도달 → 정지 → 재실행 시 저장 위치부터 시작하는지, 변수 값이 복원되는지 확인한다.
    - `ResetProgress` 호출 후에는 처음부터 시작하는지 확인한다.
    - `AlwaysFromStart` 그래프는 저장 파일이 생기지 않는지 확인한다.
  - 진행 저장소: JSON 파일을 일부러 깨뜨리거나 `sourceHash` 를 바꾸면 경고 후 처음부터 시작하는지 확인한다(파일은 `persistentDataPath/CommandProgress/`).
  - Branch: `ConstantCondition` true/false 양쪽과 `SetVariable` → `VariableCondition` 판정을 확인한다.
  - `WaitEnterScene`: 씬 로드 중에는 대기하고, `SceneInstance.OnStart` 이후 진행하는지 로그로 확인한다.
- 에디터
  - 샘플 에셋을 열고 `unity command capture editor_window --window CommandGraphWindow` 로 노드와 연결선 표시를 확인한다(3단계: `CommandGraphWindowSmoke`, 13.3).
  - 편집 후 Undo/Redo 를 하고 `script eval` 로 nodes/edges 수와 ID 를 비교한다(4단계: `CommandGraphEditSmoke`, 13.3).
- 수동: 줌/팬, 드래그 연결의 조작감은 사용자가 확인한다.

## 13. 새 세션에서 이어 작업할 때 필요한 컨텍스트
### 13.1 결정 이력
| 날짜 | 결정 | 근거 |
|---|---|---|
| 2026-11-28 | GraphView / Graph Toolkit 제외, UI Toolkit 직접 구현 | 유니티 그래프 도구의 반복 교체 선례. 직접 구현 공수는 Claude 로 상쇄 |
| 2026-11-28 | 런타임을 분기·병렬 지원 그래프 구조로 재설계 | 블루프린트 수준의 흐름 표현 요구 |
| 2026-11-28 | 구현 전 설계 문서 우선 작성 | 예상치 못한 이슈 대비, 대화 초기화 후에도 확인 가능하도록 |
| 2026-11-28 | 그래프(에디터 전용) / 데이터(런타임) 분리 + Export 자동화 | 9장 답변 a |
| 2026-11-28 | 진행 정책을 그래프 설정 UI 로, SavePoint·WaitEnterScene 을 명령으로 | 9장 답변 b, c, d |
| 2026-11-28 | `WaitForSeconds` 이름 유지, 일시정지 `TimeManager` 통일, `SceneInstance` 연결 승인 | 9장 답변 e, 7, 8 |
| 2026-11-28 | 이후 응답은 한국어로 | 사용자 요청 |
| 2026-11-28 | Branch 조건은 게임 상태 조회형 + 그래프 변수형 둘 다 | 9.1 답변 1 |
| 2026-11-28 | 진행 저장소는 `persistentDataPath` JSON 파일 | 9.1 답변 2 |
| 2026-11-28 | `CommandResetFlag` 는 `None` 만 유지, 파생값 삭제 | 9.1 답변 3 |
| 2026-11-28 | `com.unity.pipeline` 1.0.1 설치(별도 커밋) | manifest 에 없어 unity-pipeline 연결 불가였음 |
| 2026-11-28 | 구 Node/Container 는 필드만 유지, Once 는 완료 기록만 저장, 스모크 커밋 포함 | 9.2-1~3 |
| 2026-11-28 | `GameManager.LoadScene` 추가로 `SceneInstance.Release` 호출 보장 | 9.2-4 |
| 2026-11-29 | 데이터는 그래프 옆 `_Data`, 그룹 `CommandData`, 버전은 해시 변경 시만, Join 짝은 자동 추론 | 9.3-1~4 |
| 2026-11-29 | 3단계: `View/` 폴더, 구 Container 인스펙터는 안내만, 샘플 그래프 커밋 + `excludeFromBuildCheck`, 시작 조건 타입 선택은 4단계 | 9.4-1~5 |
| 2026-11-29 | 4단계: 타입 선택은 표식 속성(`ManagedReferenceType`) 방식, 범위 밖 포트 연결은 자동 정리(별도 Undo, Undo 중에는 정리 안 함) | 9.5-1~3 |
| 2026-11-29 | 5단계: 시스템 클립보드, 깨진 클립보드 JSON 은 처리하지 않음(기존 데이터 유지·예외 로그), 값 필드는 `VariableTypeField` 표식, 디버그 하이라이트 포함 | 9.6-1~3 |
| 2026-11-29 | 6단계: 구 Node/Container 클래스·인스펙터·빈 에셋 삭제, 미사용 enum 2개 삭제, CLAUDE.md CommandSystem 설명 1문장 갱신 | 9.7-1~3 |
| 2026-11-29 | 7단계: Start 노드(ID 1, 추가·삭제 불가), 진입 지정 유지, 미연결 경고, 빌드 규칙, 진입 삭제 시 Start 복귀, identifier 자동 지정 | 9.8, 14장 |
| 2026-12-07 | 런타임 Undo 제거(요청되지 않은 기능, 결과를 되돌리지 않음). `BlockBackspace` 는 안드로이드 뒤로가기 차단용으로 유지 | 9.9 |

### 13.2 지켜야 할 규칙 (CLAUDE.md 요약 — 원문 우선)
- 주석/설명은 한국어, 식별자는 영어. 요청 범위 밖 코드는 수정하지 않고 버그는 보고만 한다.
- Assert 로 전제 조건을 확인한다. null 체크는 의도된 null 에만 쓴다. GameObject 계열 null 체크는 추가 전에 사용자에게 묻는다. try/catch 는 요청 시에만 쓴다. 단, I/O·세이브·Addressables 로드 실패는 명시적으로 처리한다.
- 이 설계에서 try/catch 를 쓰는 곳은 `JsonFileCommandProgressStore` 내부의 파일 I/O 호출 **한 곳뿐**이다(읽기 블록에는 저장 파일 파싱 `JsonUtility.FromJson` 포함, 9.2-8). 그 외에는 추가하지 않는다.
  - 클립보드 붙여넣기의 깨진 JSON 은 try/catch 없이 처리하지 않는 것으로 결정했다(9.6-2).
- C# 수정 후 unity-pipeline 으로 컴파일하고 콘솔 에러 0 을 확인한다.

### 13.3 작업 환경 메모
- unity CLI 는 `--project-path .` 를 주어야 프로세스 전체 검사를 건너뛴다(프로젝트 루트에서 실행).
- 컴파일 전 `unity command editor set_auto_tick --enabled true` 를 켠다. 끄면 컴파일이 `compiling` 상태로 멈춘 적이 있다. 작업 후에는 다시 끈다.
- `console get --level error` 는 과거 이력도 반환한다. 현재 에러 수는 `console status` 의 `groundTruth.consoleErrors` 로 판단한다.
- Bash 에서 한글·따옴표가 많은 C# 을 heredoc 으로 쓰면 파싱에 실패한 적이 있다. 파일 작성은 Write 도구를 쓴다. 이 PC 에서는 `python` 실행이 불가했다.
- 스모크 실행 순서: `Assets/Scenes/Title.unity` 를 연다 → `editor.playmode start` → Battle 의 `CommandSystem.IsSceneStarted` 가 true 가 될 때까지 대기 → `unity command script run --file AgentScripts/CommandGraphSmoke.cs --entry CommandGraphSmoke.Run --timeout 120`. 의도된 Assert 2개·Error 1개·Warning 1개가 나고, 12번(Battle 재로드)에서 11장의 `IngameSprite` 미해제로 `Asset Name: Icon/*.png` Assert 가 난다. 끝나면 Play Mode 종료 후 콘솔을 비우고 재컴파일로 에러 0 을 확인한다.
- 2단계 Export 스모크 순서: Edit Mode 에서 `--entry CommandGraphExportSmoke.RunEdit` → Title 씬 Play Mode 진입 후 `RunPlay` → Play Mode 종료 후 `Cleanup`(테스트 에셋 `Assets/ScriptableObects/CommandSystem/_Smoke/` 와 빈 `CommandData` 그룹·라벨 제거). 파일: `AgentScripts/CommandGraphExportSmoke.cs`.
- 3단계 창 스모크 순서(모두 Edit Mode): `--entry CommandGraphWindowSmoke.CreateSample`(샘플이 없을 때만 생성, `--args '[true]'` 로 재생성) → `Run`(창 열기·노드/연결 수·줌/팬·전체 보기·Undo) → `unity command capture editor_window --window CommandGraphWindow --output-path Screenshots/CommandGraphWindow.png` → `RunIssues`(임시 그래프로 오류 표시·연결 해제·에셋 삭제 시 빈 상태, `_Smoke/` 는 스스로 삭제). `Screenshots/` 는 커밋하지 않는다.
- 4단계 편집 스모크(Edit Mode): `--entry CommandGraphEditSmoke.Run --timeout 120`. 임시 그래프(`_Smoke/`)로 편집·Undo/Redo, 끊긴 연결 정리, 선택·인스펙터, 드로어, 실제 마우스 이벤트(`EditorWindow.SendEvent` 로 MouseDown/Drag/Up → 노드 드래그·사각 선택·포트 연결), 명령 이벤트(SoftDelete·SelectAll)를 확인하고 스스로 지운다. 중간에 실패하면 `--entry CommandGraphEditSmoke.Cleanup`.
- 5단계 스모크 순서: Edit Mode `--entry CommandGraphPolishSmoke.RunEdit --timeout 120`(복사/붙여넣기·값 필드·강조·배지, 의도된 예외 로그 1건) → `PreparePlay`(디버그용 그래프 생성·export) → Title 씬 Play Mode, `CommandSystem.IsDataLoaded && IsSceneStarted` 대기 → `RunPlay --timeout 60` → Play Mode 종료 후 `Cleanup`(`_Smoke/`, 빈 `CommandData` 그룹·라벨 제거, 샘플 다시 열기). 파일: `AgentScripts/CommandGraphPolishSmoke.cs`.
- 스크립트에서 연속 편집 후 `Undo.PerformUndo` 를 쓸 때는 단계마다 `Undo.IncrementCurrentGroup` 이 필요하다(같은 호출 안의 기록은 한 그룹으로 합쳐짐). 편집 모델은 내부에서 처리한다.
- 프로젝트에 전역 `EventType` 이 있어 에디터 스크립트에서 IMGUI 이벤트 타입은 `UnityEngine.EventType` 전체 이름으로 쓴다.
- 팝업(AdvancedDropdown 등)은 포커스를 잃으면 닫히므로 `script eval` 의 지연 뒤에는 남아 있지 않다. 위치는 열고 1프레임 뒤에 확인한다.
- Bash 에서 입력 없는 `cat > 파일` 은 표준 입력을 기다리며 멈춘다(heredoc 만 사용).
- Addressables 설정 에셋에 `m_DisableWriteTypeTree: 0` 줄이 추가되는 diff 는 패키지 재직렬화로 생긴 것이다(커밋 대상 아님).
- `capture editor_window --window Inspector` 는 Inspector 가 다른 대상에 고정되어 있으면 선택을 바꿔도 반영되지 않는다.
- `script eval` 인자에 작은따옴표 문자열을 쓰면 C# 문자 리터럴로 해석되어 실패한다. 큰따옴표를 쓰고 셸 인자는 작은따옴표로 감싼다.
- API 검사 스크립트는 리플렉션으로 Obsolete / Experimental 을 확인한다. 같은 방식으로 `unity command script eval --file <파일>` 을 실행하면 재검증할 수 있다. 스크립트는 Assets 밖에 둔다.

### 13.4 구현 가능성 재검토 결론 (2026-11-28)
- **구현 가능**
  - 사용할 에디터 API 는 모두 6000.3 에서 비실험·비 Obsolete 로 확인했다.
  - `VisualElement.transform` 만 Obsolete 라 대체 API 로 설계를 수정했다.
- 설계 보완 사항(이번 재검토에서 반영)
  - 조회 정보는 export 시 데이터 에셋에 미리 계산해 둔다(런타임 캐시 없음)
  - fork id 기반 `Join Any` 정지 범위와 Undo 경계(Undo 는 2026-12-07 제거, 9.9)
  - Join 카운트 초기화
  - 코루틴 호스트 연결
  - `BeginCommandCondition` 시그니처 변경
  - 중첩 `SerializeReference` 타입 선택 드로어
  - `EditorUtility` 이름 충돌 회피
  - 정적 상태 초기화 조건
- 구현 착수 조건
  - 9장과 9.1 의 질문은 모두 답변을 받았다(2026-11-28). 남은 질문은 없다.
  - 0장의 진행 현황 표 기준으로 1단계부터 착수할 수 있다.

## 14. 7단계: Start 노드 (2026-11-29 구현 완료)

### 14.1 요구 사항
- 목적 1: 그래프 SO 를 처음 만들었을 때 바로 오류를 보지 않고 간단하게 시작할 수 있게 한다.
- 목적 2: Start 노드는 사용자가 추가·제거할 수 없고, 그래프당 정확히 1개만 있다.
- Start 노드 ID 는 언제나 **1** 이다. `NO_NODE` 는 지금처럼 **0** 을 유지한다.
- **진입 노드 지정(`entryNodeId`)은 그대로 둔다.** 새 그래프의 기본 진입 노드가 Start 이고, 다른 노드로 바꿀 수도 있다.
- 기존 그래프 에셋 마이그레이션은 고려하지 않는다(사용자 확인: 별도로 만든 SO 없음). 커밋된 샘플(`Samples/SampleCommandGraph.asset`)은 스모크의 `CreateSample` 로 다시 만든다.

### 14.2 현재 동작 (새 그래프 생성 직후)
- 노드 0개, `entryNodeId = 0`, `identifier = 0`.
- 검증 결과: "진입 노드가 지정되지 않았거나 존재하지 않습니다." **오류**. 저장 시 자동 export 가 실패로 표시된다.
- 다른 그래프가 identifier 0 을 쓰면 "identifier 중복" **오류**도 난다(14.5-3).

### 14.3 설계
| 항목 | 내용 | 근거 |
|---|---|---|
| 런타임 클래스 | `Command/Flow/Start.cs`: `CommandContext` 파생, 출력 1(`Next`), 입력 없음. `OnEnter` 에서 `execution.Complete(0)` 호출(아래 "진행" 참고) | `End` 와 같은 흐름 노드 패턴. `CommandGraphData` 형식은 바꾸지 않고 일반 노드로 export 한다 |
| 진행 | `OnEnter` 에서 `execution.Complete(0)` 로 바로 다음 노드로 진행한다 | 처음에는 Undo 경계용으로 `StepKind.Begin`(이력에 남기지 않는 진행)을 두었으나 2026-12-07 Undo 제거와 함께 없앴다(9.9) |
| enum | `CommandContextType.Start` 를 `End` 뒤에 추가 | 기존 값 유지. 상태 풀은 `Type` 키라 영향 없음 |
| 입력 포트 | `CommandContext` 에 `virtual bool HasInputPort => true`, Start 는 false. 노드 뷰는 입력 포트를 숨긴다(객체는 유지해 null 분기를 늘리지 않음) | `OutputPortCount` 와 같은 수준의 포트 정의 |
| ID | `CommandGraph.START_NODE_ID = 1`. 필드 초기값 `nextNodeId = 2`. 일반 노드는 2 부터 | 요청 |
| 생성 시 존재 | `CommandGraph` 필드 초기화에서 `nodes` 에 Start(ID 1, 위치 (0,0)) 를 넣고 `entryNodeId = START_NODE_ID` 로 둔다. 에셋 메뉴 생성·`CreateInstance` 모두 생성자를 거친다. 기존 에셋 로드 시에는 역직렬화가 덮어쓴다 | `Reset` 은 `CreateInstance` 에서 호출되지 않아 쓰지 않는다 |
| 추가 불가 | `CommandNodeCreateDropdown` 에서 Start 제외(노드 추가 후 연결 메뉴도 같은 드롭다운). `CommandGraph.AddNode` / `EditModel.AddNode` 는 Start 타입이면 Assert | 코드 전제 조건이므로 Assert |
| 제거 불가 | `CommandGraph.RemoveNode(START_NODE_ID)` 는 Assert. `EditModel.RemoveNodes` 는 Start 를 건너뛰고, 남는 대상이 없으면 Undo 단계도 만들지 않는다(전체 선택 후 Delete 대응). 우클릭 "삭제" 는 Start 만 선택했을 때 비활성 | 사용자 조작은 조용히 건너뛰고, 코드 직접 호출은 Assert |
| 복사/잘라내기/복제/붙여넣기 | `Clipboard.Copy` 는 Start 제외(Start 만 선택이면 복사 안 함 → 잘라내기·복제도 아무것도 안 함). `PasteNodes` 는 Start 명령 항목을 건너뛴다 | 클립보드 텍스트는 외부 데이터라 명시적으로 건너뜀 |
| 연결 | `EdgeConnectManipulator`: 노드 본체에 놓아 입력으로 연결할 때 `HasInputPort` 가 false 면 무시. `EditModel.Connect` 는 Assert. Start 출력 → 다른 노드는 일반 노드와 같다 | |
| 진입 노드 삭제 시 | `CommandGraph.RemoveNode` 에서 지운 노드가 진입 노드면 `NO_NODE` 대신 **Start 로 되돌린다** | 목적 1. 진입 노드를 지워도 오류가 생기지 않는다(14.6-2) |
| 표시 | 제목 "Start", 분류 흐름. 진입이면 기존처럼 "▶" + 초록 테두리 | 기존 진입 표시 재사용 |
| 인스펙터 | Start 는 편집할 값이 없으므로 `contextFlag` 도 숨기고 "설정 항목이 없습니다" 안내만 표시 | `MoveNextImmediate`·`BlockBackspace`(뒤로가기 차단) 는 머무르지 않는 Start 에서 의미가 없다 |
| 분석 | 변경 없음(진입은 `entryNodeId` 기준). Start 는 입력이 없어 병렬 구간 추론에 끼지 않는다 | |
| 검증 (오류) | Start 가 없음 / Start 가 2개 이상 / Start 의 ID 가 1 이 아님 / Start 로 들어오는 연결. 편집기로는 만들 수 없고 YAML 직접 수정·옛 샘플에서만 생긴다 | 목적 2 |
| 검증 (도달 불가) | 진입 노드를 Start 가 아닌 노드로 바꾸면 Start 는 도달 불가가 된다. Start 는 지울 수 없어 고칠 방법이 없으므로 **Start 자신은 도달 불가 경고에서 제외**한다. Start 뒤에 연결된 노드는 지금처럼 경고 | 해결 불가능한 경고는 남기지 않는다(14.6-1) |
| 검증 (Start 미연결) | 진입이 Start 이고 출력이 비어 있으면 **경고**(오류 아님, export 가능): "Start 가 연결되지 않아 실행하면 바로 완료됩니다." 부작용은 14.5-10 | 목적 1 은 "오류 없음"이므로 경고는 허용. 진입 노드를 지워 Start 로 돌아간 경우 알아챌 수 있게 한다(14.6-1) |
| 빌드(릴리즈) 규칙 | 에디터에서는 디버깅을 위해 진입을 아무 노드로 바꿔 export·실행할 수 있다. **빌드 전 검사(`CommandGraphBuildCheck`)에서만** "진입 노드가 Start 가 아님", "Start 가 연결되지 않음" 을 문제로 보고 빌드를 중단한다. `Check Export State` 메뉴도 같은 검사를 쓴다. `excludeFromBuildCheck` 그래프는 제외 | 사용자 결정(2026-11-29): 에디터 플레이 중 빠른 디버깅이 주목적, 최종 형태 보장은 빌드 단계에서 |

### 14.4 수정·생성 파일
- 런타임: `Command/Flow/Start.cs`(신규), `RequireImplement/CommandContextType.cs`, `CommandContext.cs`(`HasInputPort`), `Runtime/CommandExecution.cs`(`BeginFlow`), `Runtime/CommandGraphRunner.cs`(`StepKind.Begin`). `BeginFlow` / `StepKind.Begin` 은 2026-12-07 Undo 제거와 함께 삭제(9.9)
- 에디터 데이터·검증: `Editor/Graph/Data/CommandGraph.cs`, `CommandGraphValidator.cs`, `CommandGraphBuildCheck.cs`(빌드 규칙)
- 에디터 뷰: `View/CommandGraphEditModel.cs`, `View/CommandGraphCanvas.cs`(삭제 메뉴 상태), `View/CommandNodeView.cs`(입력 포트 숨김, 분류), `View/EdgeConnectManipulator.cs`, `View/CommandGraphClipboard.cs`, `View/CommandNodeCreateDropdown.cs`, `View/CommandNodeInspector.cs`(Start 안내), `CommandGraph.uss`(입력 포트 숨김이 클래스 방식이면)
- 에셋: `Samples/SampleCommandGraph.asset` 재생성(Start → `WaitEnterScene` …, 진입 = Start), `_Data` 재 export
- 스모크(`AgentScripts/`): 모든 그래프에 Start 가 1개 먼저 있으므로 노드 수·ID 기대값(1·2·3 → 2·3·4), 전체 선택 수, 사각 선택 수, export 노드 수·인덱스 검사가 바뀐다. Export·Window·Edit·Polish 4개 수정 + Start 검사 추가. 1단계 런타임 스모크(`CommandGraphSmoke.cs`)는 데이터를 직접 만들므로 Start 런타임 검사만 추가
- 문서: 이 문서(9.8·13.1·진행 현황), `CommandSystem_Manual.md`(새 그래프 만들기 절, 진입 노드 설명, 흐름 노드 표, 오류 표)

### 14.5 추가로 발견한 문제와 검토
1. **진입 노드를 다른 노드로 옮기면 Start 가 해결할 수 없는 경고를 낸다** → Start 만 도달 불가 경고에서 제외(14.3).
2. **진입 노드를 지우면 `NO_NODE` 가 되어 오류** → Start 로 되돌림(14.3). 설정 패널에서 직접 0 이나 없는 ID 를 입력한 경우는 지금처럼 오류.
3. **새 그래프의 identifier 가 0 이라 두 번째 새 그래프부터 "identifier 중복" 오류**가 난다. 목적 1 과 직접 관련된다. 방안: (a) 그대로 두고 사용자가 입력, (b) 생성 시 기존 그래프 최대값 + 1 을 자동 지정. (b) 는 생성자에서 `AssetDatabase` 를 쓸 수 없어 `OnValidate`/에셋 후처리기가 필요하다 → 14.6-3 에서 확인.
4. **저장 시 자동 export**: 새 그래프(Start 만)도 이제 유효하므로 처음 저장할 때 `_Data` 에셋과 Addressables `CommandData` 그룹 항목이 바로 생긴다. 지금은 오류라 생기지 않았다. 의도된 동작으로 본다.
5. **이름 `Start`**: 전역 네임스페이스라 `Start()` 메서드를 가진 클래스(MonoBehaviour, `CommandGraphRunner`) 안의 식 위치(`x is Start`)에서는 메서드로 해석될 수 있다. 그래프 코드에서는 그런 위치에 쓰지 않고, 판별은 `CommandContextType.Start` 로 한다. `End` 와 맞춰 `Start` 로 한다.
6. **Undo/Redo**: 모든 편집이 `Undo.RecordObject` 로 그래프 전체를 기록하고 Start 는 어떤 편집으로도 지워지지 않으므로 Undo 로 Start 없는 상태가 생기지 않는다.
7. **Start 의 `MoveNextImmediate` 플래그**: 인스펙터에서 숨기지만 YAML 로 켜져 있어도 `OnEnter` 의 `Complete(0)` 요청이 먼저 들어가 중복 요청으로 무시된다. 문제 없음.
8. **디버그 하이라이트**: Start 는 진입 즉시 넘어가 같은 프레임에 끝나므로 실행 중 표시가 보이지 않는다. 의도된 동작.
9. **노드 배치**: Start 는 (0,0) 에 생긴다. 창을 처음 열면 전체 보기로 Start 가 화면 중앙에 온다(기존 FrameAll 동작 확인 필요).
10. **Start 미연결 그래프를 실행했을 때의 부작용** (진입 노드 삭제 → Start 로 복귀하면 생길 수 있음)
    - 실행: `StartRunner` 안에서 Start 진입 → 대상 없음 → 흐름 종료 → 그 자리에서 "정상 완료" 처리. 런타임 오류는 없다.
    - 저장 시 자동 export: 지금은 진입 노드를 지우면 오류라 export 가 막히고 이전 `_Data` 가 남았다. 바뀐 뒤에는 빈 그래프가 그대로 export 되어 이전 데이터를 덮어쓴다.
    - 시작 조건 `Once`: 완료로 처리되므로 완료 기록(`CommandProgress/{identifier}.json`)이 저장된다. 이후 노드를 다시 이어 export 해도 `Once` 는 완료 기록만 보므로 **다시 시작되지 않는다**(`ResetProgress` 또는 파일 삭제 필요). 가장 눈에 띄지 않는 부작용이다.
    - 진행 정책 `ResumeFromSavePoint`: 완료 시 저장 기록을 지우므로 로컬 저장 위치가 사라진다(어차피 export 버전이 바뀌면 저장 위치는 무효 처리된다).
    - 위 부작용은 "그래프가 즉시 완료됨" 에서 오는 것이고, 노드가 있는 그래프를 끝까지 실행했을 때와 같은 동작이다. 영향은 개발 PC 의 로컬 진행 파일뿐이고, 빌드는 빌드 규칙(14.3)으로 막힌다.
    - 대응: 검증 **경고**로 창 배지·이슈 목록에 보이게 한다(14.3). 런타임 동작은 바꾸지 않는다.

### 14.6 확인 결과와 남은 질문
1. (확정 2026-11-29) Start 는 도달 불가 경고에서 제외. 대신 "export 시 Start 연결 + 진입 = Start" 는 빌드 전 검사에서 보장한다(14.3 빌드 규칙).
2. (확정 2026-11-29) 진입 노드를 지우면 Start 로 되돌린다.
3. (확정 2026-11-29) Start 미연결은 경고로 표시한다.
4. (확정 2026-11-29) 새 그래프 identifier 를 생성 메뉴에서 자동 지정한다(9.8-6). identifier 의 의미는 4.1·6.1·6.3 참고: 게임 코드가 그래프를 시작·조회할 때 쓰는 고유 정수 키.

### 14.7 검증
- 컴파일 에러 0.
- 새 스모크 항목: 새 그래프에 Start(ID 1) 1개·진입 = Start·검증 오류 0 / 삭제·전체 선택 삭제·잘라내기·복제 후에도 Start 1개 / 생성 메뉴에 Start 없음 / Start 입력으로 연결 불가 / 복사 데이터에 Start 없음 / 진입 노드 삭제 시 Start 로 복귀 + Undo 로 원래 진입 복원 / 진입을 옮겨도 Start 에 경고 없음 / Export 결과에 Start 포함, `entryIndex` 가 Start / 런타임 Start → 다음 노드 진행. (첫 노드 Undo 거부 항목은 2026-12-07 Undo 제거로 삭제)
- 1~5단계 스모크 회귀.
