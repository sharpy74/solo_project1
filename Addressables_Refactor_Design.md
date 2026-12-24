# Addressables 리팩토링 설계

> 작성일: 2026-12-24 / 대상: Unity 6000.3.29f1, Addressables 2.10.3, UniTask / 브랜치: `AddressablesRefactor` / 상태: **설계 완료, 구현 전**

## 0. 진행 방법
1. 아래 표에서 첫 "대기" 단계만 진행한다. 한 번에 여러 단계를 진행하지 않는다.
2. 단계가 끝나면 컴파일과 콘솔 오류 0 을 확인하고, 7장의 해당 검증을 한 뒤 표를 갱신한다.
3. 커밋은 사용자가 승인한 뒤에만 한다.
4. 이 문서와 `CLAUDE.md` 가 충돌하면 `CLAUDE.md` 가 우선이다.

| 단계 | 내용 | 상태 |
|---|---|---|
| 사전 | `AtlasManagement` 삭제, `ImageExtensions` 분리 | 완료 (`382834df`) |
| 사전 | XML 정보 클래스 3개 삭제 | 완료 (`ab29cdd8`) |
| 1 | 로더 내부: 캐시 항목, 사용 횟수, 실패 처리 | 완료 (2026-12-24) |
| 2 | `AssetScope`: 묶음 단위 로드, 해제, 취소 | 완료 (2026-12-24) |
| 3 | 사용처 전환, 예전 로드 API 삭제 | 완료 (2026-12-24) |
| 추가 | `AddressableBundleLoader` 의 이름을 `AssetCache` 로 변경 | 완료 (2026-12-24) |
| 4 | 다운로더: 카탈로그·해시 확인, 전체 다운로드, 로드 중 다운로드 차단 | 완료 (2026-12-24) |
| 5 | 유닛을 프레임에 나눠 생성 | 대기 |
| 6 | 번들 빌드 확인, 문서 갱신 | 대기 |

## 1. 목표
에셋마다 **누가 빌려 갔는지**를 기록하고, 그 단위로 로드하고 해제한다.

지금 구조의 문제는 다음과 같다. "실측"은 2026-12-24 에 에디터(Use Asset Database 모드)에서 재현한 것이다.

| # | 문제 | 근거 | 해결 |
|---|---|---|---|
| 1 | 개수는 타입 없이 세고 로드는 `Sprite` 로 해서 진행률이 100% 가 되지 않는다. `IngameSprite` 라벨에 스프라이트를 넣으면 전투 로딩이 끝나지 않는다 | 실측: 스프라이트 1장에 조회 2, 로드 1 | 4.3 |
| 2 | 로드에 실패하면 개발 빌드는 예외, 릴리스는 성공 콜백에 null. 실패한 핸들이 캐시에 남아 재시도해도 계속 실패한다 | 실측(개발 빌드), 코드(릴리스) | 4.4 |
| 3 | 로드 중에 해제하면 단일 로드는 콜백이 그대로 오고, 라벨 로드는 `invalid operation handle` 예외로 중단된다 | 실측 | 4.5 |
| 4 | 같은 에셋을 여러 곳이 써도 한 곳이 해제하면 모두 잃는다 | 코드 | 4.2 |
| 5 | 캐시 키가 주소뿐이라 먼저 로드한 타입만 남는다 | 코드 | 4.1 |
| 6 | `InstantiateAsync` 가 사실상 동기라 전투 시작 때 약 97개를 한 프레임에 만든다 | 실측: 호출이 끝나기 전에 콜백 실행 | 4.7 |
| 7 | `UIController` 는 생성 실패 시 null 을 기대하지만, 로더는 예외(개발)나 동기 로드(릴리스)로 동작한다 | 코드 | 4.6 |
| 8 | 다운로더가 동작하지 않고, 로드 중에 다운로드가 일어나는 것을 막지 못한다 | 코드 | 4.9 |
| 9 | XML 정보 클래스를 쓰는 곳이 없다 | 검색 | 삭제 완료 |

## 2. 결정

| 대상 | 결정 | 근거 |
|---|---|---|
| 로드 실패 시 동작 | 오류 로그를 남기고 로딩을 중단한다. 재시도 팝업은 만들지 않는다. 다운로드 실패는 여기에 들지 않는다(4.9) | 다운로드와 검증이 끝난 뒤라 네트워크로 실패할 일이 없다 (사용자) |
| `AddressableBundleDownloader` | **유지하고 다시 만든다.** 다운로드와 해시 확인을 모두 끝낸 뒤에만 로드하고, 로드 중에는 다운로드하지 않는다 | 로딩이 안정적이어야 한다 (사용자) |
| XML 정보 클래스 3개 (`AddressablePath`, `AddressableAssetGroupInfo`, `AddressableAssetInfo`) | **삭제했다** | 어떤 에셋이 들어 있는지 외부 파일로 빼내려던 것인데, 해 보니 필요 없었다 (사용자) |
| 로더의 씬 함수, `Scene` 그룹 | **그대로 둔다.** 이 작업에서 바꾸지 않는다 | 씬 등록은 제거하지 않는다 (사용자) |
| 스프라이트 | 스프라이트마다 주소와 라벨을 붙이고, 아틀라스는 텍스처를 묶는 용도로만 쓴다 | `ObjectReference` → `SetSprite` 흐름을 그대로 쓴다 (제안) |
| 라벨 로드의 타입 | 구체 타입만 받는다. `UnityEngine.Object` 는 Assert 로 막는다 | `Object` 로 조회하면 에디터와 빌드의 개수가 다르다 (제안) |
| 로그 | 프로젝트의 래퍼 `Debug` 만 쓴다 | 릴리스에서 로그를 숨기려고 만든 것이다 (사용자) |
| 인스턴스 생성 | `Addressables.InstantiateAsync` 를 계속 쓴다. `InstantiateFromCache` 는 삭제한다 | 인스턴스가 에셋을 붙잡고 있어, 씬이 언로드되기 전에 묶음을 해제해도 안전하다 (제안) |
| `LoadLabelsData`(라벨 조합), `MaxConcurrentLoads` | 삭제한다 | 값을 넣는 곳이 없다 (제안) |

로더와 `AssetScope` 는 게임 코드를 모르는 모듈로 유지한다(`Addressable` 어셈블리). 예외 처리(try/catch)는 넣지 않고, 결과는 상태 값으로 돌려준다.

## 3. 구조

```
SceneInstance.Assets      CommandSystem 의 묶음        ← 사용하는 쪽
        └──────────┬──────────┘
              AssetScope            빌린 항목 목록. Release() 로 전부 반납
                   ↓
        AssetCache     항목 캐시와 사용 횟수. 0 이 되면 핸들 해제
                   ↓
           Unity Addressables
```

| 파일 (`Assets/Script/Addressable/`) | 내용 |
|---|---|
| `AssetCache.cs` | 캐시, 조회, 인스턴스 생성과 해제 |
| `AssetEntry.cs` (신규, internal) | 캐시 항목 하나 |
| `AssetScope.cs` (신규) | 묶음. 로드, 진행률, 취소, 해제 |
| `AssetRequest.cs` (신규) | 로드 요청 하나 (주소 또는 라벨 + 타입) |
| `AssetLoadStatus.cs` (신규) | `Succeeded`, `Failed`, `Canceled` |
| `AddressableBundleDownloader.cs` | 카탈로그 갱신, 전체 다운로드, 검증 (4.9) |
| `ImageExtensions.cs`, `AssetReference/ObjectReference.cs` | 그대로 |

### 3.1 공개 API

```csharp
public sealed class AssetCache : Singleton<AssetCache>
{
    public AssetScope CreateScope();
    public T TryGetLoadedAsset<T>(string address) where T : UnityEngine.Object;   // 없으면 null
    public GameObject Instantiate(string address, Transform parent);              // 로드되지 않았으면 오류 로그 + null
    public void DestroyInstantiateObj(GameObject obj);
}

public sealed class AssetScope
{
    public bool IsReleased { get; }
    public UniTask<AssetLoadStatus> LoadAsync(IReadOnlyList<AssetRequest> requests, Action<float> onProgress = null);
    public UniTask<AssetLoadStatus> LoadLabelAsync<T>(string label, Action<T> onLoaded = null) where T : UnityEngine.Object;
    public UniTask<AssetLoadStatus> InstantiateBatchAsync(string address, int count, int countPerFrame,
        Transform parent, Action<string, GameObject> onCreated);
    public void Release();
}

public readonly struct AssetRequest
{
    public static AssetRequest Address<T>(string address) where T : UnityEngine.Object;
    public static AssetRequest Label<T>(string label) where T : UnityEngine.Object;
}
```

## 4. 상세

### 4.1 캐시 항목 (`AssetEntry`)
- 가진 것: 주소, 요청한 타입, 핸들, 사용 횟수, 같은 주소의 다음 항목.
- 사전의 키는 주소다. 같은 주소를 다른 타입으로 로드하면 `next` 로 잇는다. 조회할 때 할당이 없다.
- `TryGetLoadedAsset<T>` 는 그 주소의 항목 중 로드가 끝났고 결과가 `T` 인 것을 돌려준다. 그래서 `Texture2D` 로 로드한 것을 `Texture` 로 찾을 수 있다.
- 한 이미지에 `SetSprite` 와 `SetTexture` 를 모두 쓰려면 `Sprite` 와 `Texture2D` 로 **각각 로드해야 한다**. 이제 서로 덮어쓰지 않는다.

### 4.2 사용 횟수
- 사용 횟수는 그 항목을 가진 **묶음의 수**다. 한 묶음이 같은 항목을 여러 번 요청해도 1 이다.
- 묶음을 해제하면 가진 항목의 횟수를 1 씩 줄이고, 0 이 된 항목을 캐시에서 빼고 핸들을 해제한다.
- 개별 에셋 해제와 전체 해제(`ReleaseAllAssets`)는 두지 않는다. 다른 묶음의 에셋까지 지울 수 있어서다. 일부만 먼저 해제하고 싶으면 묶음을 나눈다.

### 4.3 로드 순서
`LoadAsync` 는 한 번 조회한 목록으로 개수도 세고 로드도 한다.

1. 요청마다 `LoadResourceLocationsAsync(키, 타입)` 로 위치를 조회한다.
2. 위치를 항목으로 바꾼다. 이미 캐시에 있으면 그것을 쓰고, 없으면 로드를 시작한다. 여러 라벨에 겹친 에셋은 하나로 센다.
3. 전체 개수는 2번의 항목 수다. 항목이 끝날 때마다 `onProgress` 에 비율을 넘긴다. 실패한 항목도 끝난 것으로 센다.
4. 모두 끝나면 상태를 돌려준다. 항목이 0개면 바로 `Succeeded` 다.

- 로드는 `AssetScope` 의 async 함수 하나로 한다. 진행 상태는 지역 변수라 동시에 여러 번 로드해도 섞이지 않는다. 핸들을 `await` 하면 실패가 예외로 오므로, 매 프레임 끝난 항목 수를 확인한다.
- 끝났는지는 핸들이 아니라 `AssetEntry.isCompleted` 로 본다. 로더가 실패 로그와 캐시 제거를 마친 뒤에 켜지므로, `Failed` 를 받자마자 해제해도 로그가 남는다.
- `LoadLabelAsync` 의 `onLoaded` 는 전부 끝난 뒤 성공한 에셋만 라벨 순서대로 부른다.

### 4.4 실패
- 주소를 조회했는데 위치가 없으면 실패다.
- 라벨은 비어 있어도 성공이다. `IngameSprite` 와 `CommandData` 가 지금 비어 있어, 비어 있는 것이 정상일 수 있다. 라벨 이름을 잘못 적은 경우는 구별하지 못한다.
- 실패한 항목은 주소와 타입을 `Debug.LogError` 로 남기고 바로 캐시에서 뺀다. 다음 요청은 새로 로드한다.
- 로그는 모두 프로젝트의 `Debug`(`Utilites/Debug.cs`)를 쓴다. `UnityEngine.Debug` 를 직접 부르지 않는다. 릴리스 빌드에서는 로그가 나오지 않으며, 이는 의도한 동작이다. 실패 여부는 로그가 아니라 반환된 상태로 판단한다.
- 하나가 실패해도 나머지는 끝까지 로드하고 `Failed` 를 돌려준다. 실패한 에셋을 한 번에 모두 알 수 있다.
- 성공한 에셋은 묶음이 계속 가진다. 해제는 묶음을 만든 쪽이 한다.

### 4.5 로드 중 해제 (취소)
- 진행 중인 로드는 다음 프레임에 `Canceled` 로 끝난다. `onProgress` 와 `onLoaded` 는 더 부르지 않는다.
- 진행 중인 핸들도 바로 해제한다. Addressables 는 로드가 끝날 때까지 작업을 스스로 붙잡고 있어 안전하다.
- 호출한 쪽은 `Canceled` 를 받으면 아무것도 하지 않고 돌아간다.
- 해제한 묶음은 다시 쓰지 않는다. 다시 로드를 요청하면 Assert 로 알린다.

### 4.6 인스턴스 생성
- `Instantiate` 는 로드가 끝난 `GameObject` 만 만든다. 없으면 `Debug.LogError` 를 남기고 null 을 돌려준다. 릴리스에서도 로그만 없을 뿐 똑같이 null 이다. 동기 로드로 넘어가지 않는다. `UIController` 는 고치지 않아도 의도대로 동작한다.
- 캐시 항목의 위치로 `Addressables.InstantiateAsync` 를 부르고 `WaitForCompletion` 으로 받는다.
- 프리팹을 `GameObject` 로 로드하는 것이 중요하다. Addressables 는 요청 타입별로 작업을 따로 캐시하므로, 지금처럼 `Object` 로 로드하면 생성할 때 미리 로드한 작업을 재사용하지 못한다.

### 4.7 나눠 생성
- `InstantiateBatchAsync` 는 프레임마다 `countPerFrame` 개를 만들고 다음 프레임으로 넘긴다. 묶음이 해제되면 멈추고 `Canceled` 를 돌려준다.
- 초기 생성은 프레임당 8개로 시작한다(약 97개 → 13프레임). 값은 프로파일러로 확인해 조정한다.
- **보충 생성에는 중복 방지가 필요하다.** 지금은 16개가 그 자리에서 만들어져 바로 8개를 넘지만, 나눠 만들면 보충이 끝나기 전에 `CreateBattleUnit` 이 또 불려 보충이 겹친다. `EnemySpawner` 는 한 번에 3번 부른다. 유닛 종류마다 보충 중인지 기록하고, 보충 중이면 새로 시작하지 않는다.
- 보충이 소비를 따라가지 못해 풀이 비면 `Instantiate` 로 1개를 바로 만든다.

### 4.8 사용처

| 파일 | 변경 |
|---|---|
| `SceneInstance` | `AssetScope Assets` 를 갖는다. `PreLoad` 에서 만들고 `Release` 에서 해제한다. 순서는 지금처럼 `CommandSystem` → `UIController` → 묶음이다 |
| `PreSceneLoadProcess` | 묶음과 `AssetRequest` 목록만 갖는다. 개수 계산과 해제 코드는 없앤다. `Succeeded` 일 때만 `onLoadEndAction` 을 부르고, `Failed` 면 오류 로그를 남기고 멈춘다 |
| `BattleLoadProcess` | `Label<GameObject>("IngamePrefab")`, `Label<GameObject>("IngameUI")`, `Label<Sprite>("IngameSprite")` |
| `CommandSystem` | 전용 묶음을 만들어 `LoadLabelAsync<CommandGraphData>` 로 로드한다. 이 묶음은 씬과 관계없이 유지한다. 실패하면 오류 로그를 남기고 성공한 데이터로 계속한다 |
| `Entitys` | `Battle` 의 묶음으로 나눠 생성한다. `requestInstantiateCount` 와 `WaitUntil` 은 반환된 상태로 대신한다 |
| `GameManager` | `InitInstance()` 호출을 지운다. 초기화할 것이 없다 |
| `Title` | 다운로더로 모든 번들을 받고 검증한 뒤에 `base.PreLoad()` 를 부르고 전투로 넘어간다 (4단계) |

`UIController`, `ActionBtn`, `SetSprite`, `SetTexture` 는 바꾸지 않는다.

### 4.9 다운로드와 로드의 분리
**원칙: 다운로드와 검증을 모두 끝낸 뒤에만 로드한다. 로드 중에는 에셋이 없더라도 다운로드하지 않는다.** (사용자)

**경계: 다운로드는 `Title` 에서 모두 끝내고, 로드하는 쪽(`AssetScope`, `AssetCache`)은 다운로드를 신경 쓰지 않는다.** (사용자) 로드 코드에는 다운로더의 상태를 확인하거나 기다리는 처리를 넣지 않는다. 로드 중 다운로드는 다운로더가 `Ready` 가 될 때 한 번에 막는다.

다운로더의 순서는 다음과 같다.

1. 원격 카탈로그의 해시를 비교해 바뀌었으면 갱신한다(`CheckForCatalogUpdates` → `UpdateCatalogs`).
2. 카탈로그에 있는 모든 번들을 대상으로 받을 용량을 구한다. 라벨 목록은 필요 없고, 여러 라벨이 함께 쓰는 번들도 한 번만 센다.
3. 용량을 게임에 알린다. 받을지 묻는 화면은 게임이 만든다.
4. 전체 번들을 한 번에 받는다. 진행률은 `GetDownloadStatus` 의 바이트로 계산한다. 받은 번들은 CRC 로 확인하고, 해시를 버전으로 하여 캐시에 저장된다.
5. 용량을 다시 구해 0 이면 모든 번들이 카탈로그의 해시와 같은 버전으로 있는 것이다. 이때만 상태를 `Ready` 로 바꾼다.

이미 캐시에 있던 번들도 4번을 거친다. CRC 설정이 지금처럼 `Enabled, Including Cached` 이면 이때 함께 확인된다. 받을 용량이 0 이어도 4번을 건너뛰지 않는다.

`Ready` 이후에는 다음과 같이 다운로드를 막는다.

| 상황 | 처리 |
|---|---|
| 다운로드가 끝나기 전에 로드를 요청 | 일어나지 않게 순서로 막는다. `Title` 은 `Ready` 가 된 뒤에 `base.PreLoad()` 를 부르므로, `CommandSystem` 을 포함한 모든 로드가 그 뒤에 시작한다 |
| `Ready` 이후 캐시가 지워지거나 손상됨 | `Ready` 가 될 때 `Addressables.WebRequestOverride` 로 원격 요청의 주소를 지운다. 캐시에 없는 번들의 다운로드, Addressables 의 재시도, `UnityWebRequest` 가 손상된 캐시를 스스로 다시 받는 것이 모두 막히고 로드는 `Failed` 가 된다. 정상인 캐시는 번들 이름과 해시로 찾으므로 영향이 없다. `AssetScope` 를 거치지 않는 로드도 막힌다 |

- `Ready` 이후에는 카탈로그를 갱신하지 않는다.
- 로드 단계에서 `Failed` 가 나면 게임을 다시 시작했을 때 다운로더가 빠진 번들을 받는다.
- 다운로드 실패는 네트워크 때문에 실제로 자주 일어난다. 로드 실패와 달리 게임이 다시 시도할 수 있게 상태로 돌려준다. 다시 시도하면 이미 받은 번들은 받지 않는다.
- `Title` 이 다운로더를 가장 먼저 시작한다. `CommandSystem` 은 `base.PreLoad` 에서 데이터 로드를 시작하므로, 준비가 끝난 뒤에 부른다.
- 모든 그룹이 로컬이면 받을 것이 없어 바로 `Ready` 가 된다.

#### 로드 중 재다운로드 차단의 근거와 부작용 (2026-12-24 조사)
**아래 조사에서 검토한 전용 프로바이더(`ShouldRetryDownloadError` 재정의)는 쓰지 않는다.** 위의 주소 지우기만으로 같은 효과가 나고, 그룹마다 설정을 바꿀 필요가 없어 표의 마지막 세 부작용도 생기지 않는다(2026-12-24 확인). 앞의 두 부작용은 그대로다.

Addressables 는 1.11.2(2020-06)부터 캐시에서 읽지 못한 번들을 캐시에서 지우고 다시 받는다(패키지 `CHANGELOG.md`). 매뉴얼에는 설명이 없다. 재정의하는 함수는 2.0.3 에서 추가된 공식 확장 지점이다.

| 부작용 | 대응 |
|---|---|
| 온라인이면 저절로 복구되던 손상이 로딩 중단으로 드러난다 | 게임을 다시 시작하면 다운로더가 그 번들만 받는다 |
| 일시적인 읽기 실패도 바로 `Failed` 가 된다. 캐시는 재시도를 묻기 전에 지워지므로 멀쩡한 번들도 다시 받아야 한다 | 받아들인다. 4단계에서 실제로 일어나는지 본다 |
| 같은 함수가 네트워크 재시도(`Retry Count`)도 정한다. 항상 false 면 다운로드 단계의 재시도까지 꺼진다 | 다운로드 단계(`Preparing`)에서는 기본 동작을 따른다 |
| 프로바이더는 그룹마다 지정한다. 빠뜨린 그룹은 기본 동작을 한다. 공용 번들(셰이더, MonoScript)은 기본 그룹의 설정을 따른다 | `Default Local Group` 을 포함해 모든 그룹에 지정하고, 검증할 때 빠진 그룹이 없는지 확인한다 |
| 프로바이더 종류는 카탈로그에 기록된다. 이 클래스가 없는 예전 앱은 새 카탈로그를 읽지 못한다 | 첫 배포 전에 적용한다 |

`Retry Count` 를 -1 로 두는 방법은 쓰지 않는다. 포럼에서 권한 방법이지만, 2.10.3 의 코드는 캐시를 읽다 실패한 경우 이 값을 보지 않고 한 번 다시 시도한다.

CRC 설정은 우선 지금 값(`Enabled, Including Cached`)을 유지한다. 시작할 때 손상을 찾을 수 있지만, 로드할 때마다 번들 전체의 압축을 풀어 확인한다. Unity 매뉴얼은 저장할 때 한 번만 확인하기를 권한다. 4단계에서 로드 시간을 재서 부담이 크면 `Enabled, Excluding Cached` 로 바꾼다. 그러면 캐시의 손상은 로드할 때에야 드러난다.

```csharp
public enum ContentState { NotStarted, Preparing, Ready, Failed }

public sealed class AddressableBundleDownloader : Singleton<AddressableBundleDownloader>
{
    public ContentState State { get; }
    public UniTask<ContentCheckResult> CheckAsync();                                  // 성공 여부, 받을 용량
    public UniTask<bool> DownloadAsync(Action<long, long> onProgress = null);         // 받은 바이트, 전체 바이트
}
```

지금 다운로더에서 고치는 것: 라벨 목록이 채워지지 않아 바로 NullReference 가 난다. 다운로드 실패를 완료로 처리한다. 용량 조회에 실패하면 받을 것이 없다고 본다. `IsDone()` 이 항상 false 다. 라벨마다 용량을 더해 공유 번들이 겹쳐 세어진다.

## 5. 작업 순서

### 1단계. 로더 내부
- `AssetCache.cs` 를 CP949 에서 UTF-8 로 바꾼다. 내용 변경과 섞이지 않게 먼저 한다.
- `AssetEntry`, `AssetLoadStatus`, `AssetRequest` 와 항목 캐시를 만든다.
- 예전 API 와 캐시는 3단계까지 그대로 둔다. 이 단계에서 게임 동작은 바뀌지 않는다.

구현 메모 (2단계에서 쓸 것)
- `AcquireEntry` / `ReleaseEntry` / `FindLoadedAssetOrNull<T>` 는 internal 이다. `AcquireEntry` 는 부를 때마다 사용 횟수를 늘리므로, 한 묶음이 같은 항목을 한 번만 세게 하는 것은 `AssetScope` 가 한다.
- 묶음은 `AssetEntry.isCompleted` 로 완료를 확인한다. 이 값이 켜졌을 때는 실패 로그와 캐시 제거가 끝나 있다.
- 라벨이나 주소에 위치가 없는 경우의 실패 처리는 조회를 하는 2단계에서 넣는다.
- 에셋을 읽다 실패하면 로더의 로그와 별도로 Addressables 도 오류 로그를 1개 남긴다.

### 2단계. `AssetScope`
- 로드, 실패, 취소, 해제를 구현한다. 아직 게임 코드는 쓰지 않으며 검증 스크립트로만 확인한다.
- `InstantiateBatchAsync` 는 5단계에서 넣는다.

처음에는 요청마다 `AssetLoadOperation` 객체를 만들었다가 async 함수로 합쳤다(2026-12-24, 사용자 제안). 기다리는 비용을 에디터에서 재 보니 에셋 500개에 프레임당 약 16µs 로 차이가 의미 없었고, 콜백 등록이 없어 할당은 줄었다.

구현 메모 (3단계에서 쓸 것)
- `LoadAsync` 는 모두 캐시에 있어도 다음 프레임에 끝난다. 로드할 에셋이 하나도 없으면(빈 라벨 등) 부른 자리에서 바로 끝난다.
- 진행률은 프레임마다 한 번만 보낸다. 한 프레임에 모두 끝나면 1 만 온다. 로드할 것이 없어도 1 을 한 번 보낸다.
- 묶음을 해제하면 `LoadAsync` 를 기다리던 코드는 다음 프레임에 이어진다. 그때는 씬이 이미 바뀌었을 수 있으므로 `Canceled` 면 아무것도 하지 않고 돌아간다.
- `TryGetLoadedAsset` 과 `Instantiate` 는 3단계에서 새 캐시를 보도록 바꿨다.

### 3단계. 사용처 전환
- 4.8 의 `SceneInstance`, `PreSceneLoadProcess`, `BattleLoadProcess`, `CommandSystem`, `GameManager` 를 바꾼다. `Entitys` 는 호출 방식만 새 API 에 맞춘다.
- 같은 단계에서 `TryGetLoadedAsset`, `Instantiate` 가 새 캐시를 보게 하고 예전 로드 API 와 캐시를 지운다.
- **전투 로딩이 끝나지 않는 문제가 여기서 해결된다.** 그 전에는 `IngameSprite` 라벨에 에셋을 넣지 않는다.

구현 메모
- `Entitys` 는 `Instantiate` 로 바로 생성한다. 로드가 끝난 프리팹은 예전에도 같은 프레임에 생성됐으므로 `requestInstantiateCount` 와 `WaitUntil` 을 없앴다. 전투는 예전보다 한 프레임 일찍 시작한다. 5단계에서 나눠 생성하기로 하면 `Initialize` 를 다시 async 로 바꾼다.
- 미리 생성할 오브젝트를 하나라도 만들지 못하면 전투를 시작하지 않는다. 로더가 주소를 로그로 남긴다.
- `PreSceneLoadProcess` 를 상속한 클래스는 생성자에서 `requests` 를 채운다. 에셋마다 남기던 `Load Success` 로그는 없앴다.
- `AssetEntry` 에 `location` 을 추가했다. `Instantiate` 가 로드할 때와 같은 위치로 생성한다.
- 3단계 뒤에 `AddressableBundleLoader` 를 `AssetCache` 로 바꿨다(사용자). 번들을 직접 다루지 않고, 로드 요청도 `AssetScope` 가 받기 때문이다. 이 문서의 "로더" 는 `AssetCache` 를 뜻한다.

### 4단계. 다운로더
- 다운로더가 가장 먼저 `Addressables.InitializeAsync` 를 부르고 결과를 확인한다. 실패하면 `Failed` 다. 부르지 않아도 첫 요청 때 저절로 초기화되지만, 초기화가 실패해도 라벨 조회는 빈 목록으로 성공해서 원인을 알기 어렵다(2.10.3 코드로 확인, 2026-12-24).
- `AssetScope` 의 "카탈로그를 읽지 못하면 조회 자체가 실패한다" 주석은 위와 같이 사실이 아니므로 고친다.
- `AddressableBundleDownloader` 를 4.9 대로 다시 만든다. 클래스 이름은 유지한다.
- 로드 중에는 다시 받지 않게 한다.
- `Title` 의 시작 순서를 바꾼다.
- 그룹의 원격 경로와 카탈로그 설정은 검증할 때만 바꾸고 되돌린다. 실제 배포 주소는 따로 정한다.

구현 메모 (2026-12-24)
- `Title` 은 `CheckAsync` → `DownloadAsync` → `base.PreLoad` → 전투 순서로 진행한다. 준비가 끝날 때까지 `enabled` 를 꺼서 `SceneInstance.Update` 가 돌지 않게 한다.
- 용량을 묻거나 다시 시도하는 화면은 아직 없어, 실패하면 로그를 남기고 `Title` 에 머문다. 창 프리팹도 번들에 있으므로 그 화면은 `UIController` 로 열지 않고 `Title` 씬에 직접 두어야 한다.
- 처음에는 `AssetScope` 가 `Ready` 를 기다리게 했다가 뺐다(사용자). 다운로드와 로드의 경계가 섞이기 때문이다.
- 다시 시도할 때는 `CheckAsync` 부터 부른다. 초기화 실패는 앱 안의 카탈로그가 없는 경우라 다시 시도해도 실패한다.
- 로드 중 다운로드는 `AddressableBundleDownloader.BlockRemoteRequest` 하나로 막는다. 처음에는 전용 프로바이더를 만들어 모든 그룹에 지정했지만, 기본 프로바이더로도 서버 요청이 0번인 것을 확인하고 뺐다. **그룹과 Addressables 설정은 바꾸지 않았다.**
- 원격 경로와 원격 카탈로그 만들기(`Build Remote Catalog`)는 배포 주소를 정할 때 설정한다.
- **원격 카탈로그를 켤 때 `Only update catalogs manually` 도 함께 켠다.** 끄면 Addressables 가 초기화하면서 카탈로그를 스스로 갱신한다. 이때 해시는 받고 카탈로그 파일을 받지 못하면 초기화 자체가 실패하고, 앱을 다시 켜기 전에는 재시도해도 복구되지 않는다. 켜면 같은 상황에서 재시도로 복구된다(2026-12-24 확인). 지금은 원격 카탈로그를 쓰지 않아 영향이 없다.
- 진행률이 필요 없는 핸들은 `await handle.Task` 로 기다린다. 핸들을 바로 `await` 하면 실패가 예외로 나와 `Failed` 로 바뀌지 못하고 `Preparing` 에 멈춘다. 매 프레임 `UniTask.Yield` 는 진행률을 알리는 다운로드와 묶음 로드 두 곳에만 쓴다.
- **원격 카탈로그를 켜면 오프라인으로 시작할 수 없다.** 번들을 모두 받아 두었어도 서버의 해시를 확인하지 못하면 `Failed` 다.
- `Ready` 이후에는 `Addressables.WebRequestOverride` 를 다운로더가 쓴다. 인증 헤더 등을 넣으려면 그 전에 넣는다.
- 모두 캐시된 42MB 를 CRC 까지 확인하는 데 에디터(PC)에서 약 0.2초 걸렸다. CRC 설정은 바꾸지 않았고, 기기에서 다시 잰다.

### 5단계. 나눠 생성
- 시작하기 전에 전투 시작과 보충 생성에서 실제로 얼마나 끊기는지 잰다. 효과가 작으면 이 단계를 하지 않는다.
- `Entitys` 의 초기 생성과 보충 생성을 4.7 대로 바꾼다. `Entitys.cs` 도 UTF-8 로 바꾼다.

### 6단계. 정리
- `Addressable.asmdef` 의 `Utillites` 참조는 남긴다. 빼면 `Debug` 가 `UnityEngine.Debug` 로 바뀌어 릴리스에 로그가 나온다.
- Use Existing Build 모드로 번들을 빌드해 확인한다.
- 문서: 바뀐 이름 `AssetCache` 를 반영하고, `CLAUDE.md` 의 Addressable 과 에셋 프리로드 설명, `CommandSystem_Manual.md` 의 `Addressable` 관련 설명, `InitInstance()` 항목, 데이터 로드 실패 설명(이제 실패해도 `IsDataLoaded` 가 true 가 된다)을 고친다. `CommandSystem_Module_Design.md` 의 같은 내용도 고친다.

## 6. 영향과 위험

| 위험 | 대응 |
|---|---|
| 로드하지 않은 에셋을 생성하던 곳이 동기 로드 대신 null 을 받는다 | 지금 생성하는 에셋(`Player`, `Golem_1`, `ActionObject`, `HUD`)은 모두 프리로드 라벨에 있다. 새 창을 추가할 때 라벨을 빠뜨리면 오류 로그로 드러난다 |
| 전투 시작까지 걸리는 프레임이 늘어난다 | 로딩 중이라 보이지 않는다. 총 시간은 7장에서 비교한다 |
| 묶음을 해제하지 않으면 에셋이 남는다 | 씬의 묶음은 `SceneInstance.Release` 한 곳에서 해제한다 |
| `CommandSystem` 은 다른 프로젝트에 가져가는 모듈이다 | `Addressable` 과 함께 배포하는 구성은 그대로다. API 변경은 매뉴얼에 적는다 |

## 7. 검증
테스트 어셈블리가 없으므로 `unity-pipeline` 으로 스크립트를 실행해 확인한다. 임시 에셋과 설정 변경은 끝나면 되돌린다. **측정 전에 반드시 재컴파일한다.** 브랜치를 바꾼 뒤 에디터가 예전 코드를 돌린 적이 있다.

| 단계 | 확인할 것 | 기대 결과 |
|---|---|---|
| 1 | 타이틀 → 전투 | 지금과 같다 |
| 2 | 없는 주소 로드 | `Failed`, 오류 로그 1개, 예외 없음 |
| 2 | 실패한 주소를 다시 요청 | 새로 로드를 시도한다 |
| 2 | 로드 중 `Release` | `Canceled`, 이후 콜백 0회 |
| 2 | 두 묶음이 같은 에셋을 로드하고 하나만 해제 | 남은 묶음에서 계속 조회된다 |
| 2 | 같은 이미지를 `Sprite` 와 `Texture2D` 로 로드 | 둘 다 조회된다 |
| 3 | `IngameSprite` 라벨에 스프라이트 1장을 넣고 전투 시작 | 로딩이 끝나고 진행률이 1 이다 |
| 3 | 전투에서 나간 뒤 | 씬 묶음의 항목은 0개, `CommandData` 는 남는다 |
| 3 | 로드하지 않은 창 열기 | 오류 로그와 null, 예외 없음 |
| 4 | 로컬 서버에서 처음 다운로드 | 진행률이 1 에 도달하고 `Ready`, 다시 시작하면 받을 용량 0 |
| 4 | 받는 중 서버를 끊고 다시 연결 | `Failed` 후 재시도로 `Ready`. 완료로 처리되지 않는다 |
| 4 | 번들 하나를 바꿔 다시 배포 | 바뀐 번들만 받는다 |
| 4 | `Ready` 후 캐시를 지우고 로드 | `Failed`, 서버로 가는 요청 0회 |
| 4 | 캐시된 번들 파일을 손상시키고 로드 | `Failed`, 서버로 가는 요청 0회. Unity 가 요청 안에서 스스로 다시 받지 않는지도 확인한다 |
| 5 | 전투 시작과 보충 생성 | 프레임당 생성 수가 상한 이하이고 보충이 겹치지 않는다 |
| 6 | 번들 빌드 후 Use Existing Build 모드로 전투 시작 | 에디터 모드와 같다 |

전투를 시작할 때 나오는 스프라이트 Assert 2개는 이미 아는 것이라 오류로 세지 않는다.

## 8. 이 작업에서 하지 않는 것
- **원격 배포 환경.** 서버 주소, 업로드 방법, 다운로드 확인 화면은 여기서 정하지 않는다.
- **씬 등록.** `Title`, `Battle` 은 빌드 씬 목록과 Addressables 의 `Scene` 그룹에 모두 있다. 실제 전환은 씬 목록을 쓰므로 `Scene` 번들은 쓰이지 않은 채 함께 빌드된다. 지금은 그대로 두기로 했다.
- **Sprite Packer 설정.** 지금 `Disabled` 라 아틀라스를 쓰려면 켜야 하지만, 로더와는 별개다.
- **여러 스프라이트가 든 시트(Multiple).** 라벨이나 주소만으로는 안의 스프라이트를 모두 얻지 못한다. 낱장으로 등록한다.
- **`ObjectReference` 의 주소 갱신.** 주소를 문자열로 저장하므로, 주소를 바꾸거나 등록을 빼면 에셋을 다시 저장할 때까지 예전 값이 남는다.
- **리뷰에서 발견한 다른 버그.** 미리 만든 `ActionObject` 64개에 `Init()` 이 불리지 않아 풀로 돌아오지 않는 문제(`Entitys.OnCreateActionObject`), `Battle.EntityRoot` 가 항상 null 인 문제. 5단계에서 같은 코드를 만지므로 그 전에 고칠지 정한다.

## 9. 알려진 문제 (고치지 않고 기록만 함)

### 9.1 `CommandSystem` 의 데이터 로드 완료를 관리하는 곳이 없다 (2026-12-24, 사용자)
- **현상:** 첫 씬의 `SceneInstance.PreLoad` → `CommandSystem.OnEnterScene` 에서 `LoadGraphDatasAsync` 를 시작만 하고 아무도 완료를 기다리지 않는다. `IsDataLoaded` 를 읽는 곳이 없고, `PreLoadCondition`(`LoadAsset`, `Entitiy`)에도 들어 있지 않다.
- **영향**
  - 그래프 데이터가 준비되기 전에 씬이 시작될 수 있다.
  - 로드 중에 들어온 시작 요청은 보관했다가 처리하지만, 그 전에 씬을 나가면 버려진다. `Title` 은 로드를 시작한 직후 전투로 넘어간다.
  - 일부가 실패해도 로그만 남고 상태는 `Loaded` 가 된다. 게임은 실패를 알 수 없다.
- **지금 드러나지 않는 이유:** `CommandData` 라벨이 비어 있고 `CreateNewCommandBehaviour` 를 부르는 게임 코드가 없다.
- **방향:** 로드를 부르는 위치 등을 바꾸면 될 것으로 본다(사용자). 구체적인 방법은 정하지 않았다. 4단계에서 `Title` 의 다운로드와 로드 순서를 정하므로 그때 함께 검토할 수 있다.
- 로드가 여러 번 불리는 문제는 아니다. 게임을 실행하는 동안 한 번만 불리는 것을 확인했다(2026-12-24).
