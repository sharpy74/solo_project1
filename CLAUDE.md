# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Unity **6000.3.29f1** (URP, 3D) mobile action game prototype. Comments, notes and the README are in Korean. Scenes in build: `Assets/Scenes/Title.unity`, `Assets/Scenes/Battle.unity` (`Lobby.unity` exists but is not in the build list).

Key packages: UniTask (`Cysharp.Threading.Tasks`, used for all async), Addressables 2.x, Input System, Localization, `com.unity.pipeline`.

## Build / compile / test

There is no CLI build script. Use the **`unity-pipeline` skill** (backed by the `com.unity.pipeline` package) to drive the open Editor: compile, run tests, enter Play Mode, evaluate code, take screenshots. The `.csproj`/`.sln` files are Unity-generated — don't edit them.

There are no test assemblies yet (`com.unity.test-framework` is installed but unused).

Editor tool: `Utilities > TableConverter` converts the XML tables to binary (`Tables.Instance.ConvertLocalTableToBinary()`).

## Code layout

All game code is in `Assets/Script/`. Most of it compiles into `Assembly-CSharp`. The separate asmdefs are `Addressable`, `Singleton` and `Utillites` (spelled that way, folder `Utilites`), plus the third-party `VirtualButtonsScripts`. Code in those asmdefs can't reference `Assembly-CSharp` types. Code is in the global namespace.

Design documents are in `Claude_Log/Design/` and manuals in `Claude_Log/Manual/`. `Claude_Log/` is git-ignored, so they exist only on the working PC.

Third-party art and demo content is under `Assets/ExternalAssets/` and `Assets/VirtualButtonsForUnity/`. Leave it alone unless asked.

## Architecture

### Scene lifecycle (GameManager → SceneInstance)
- `GameManager` (`ManagerWithMono`, DontDestroyOnLoad) loads `Resources/ScriptableObject/GlobalVariables` and hooks `SceneManager.activeSceneChanged`.
- Change scenes only with `GameManager.LoadScene`. It releases the current `SceneInstance` (UI, loaded assets) before the old scene unloads, because a Single load destroys the old scene before `activeSceneChanged` fires. Calling `SceneManager.LoadScene` directly trips an assert.
- When a scene changes, it **reflects the scene name to a C# type** (`System.Type.GetType(sceneName)`) and creates a GameObject with that `SceneInstance` subclass (`Title`, `Lobby`, `Battle`). A new scene needs a matching `SceneInstance` class with exactly the same name.
- `SceneInstance.PreLoad()` finds the `"UI"` GameObject (`UIController`) and sets up the cameras and safe area, creates the scene's `AssetScope` (`Assets`) and calls `CommandSystem.OnEnterScene`. `OnStart()` runs only after every `PreLoadCondition` has been marked ready through `SetPreLoadState`.
- `Title` prepares content first: `AddressableBundleDownloader` `CheckAsync()` → `DownloadAsync()`, and only then `base.PreLoad()`. **All downloading finishes here.** Code that loads assets must run after it and must not check or wait for the downloader.
- Asset preloading: a scene that preloads assets has a `PreSceneLoadProcess` subclass (e.g. `BattleLoadProcess`) that adds `AssetRequest`s for Addressable **labels** (`IngamePrefab`, `IngameUI`, `IngameSprite`) and loads them into the scene's `Assets`. On success its callback calls `SetPreLoadState(PreLoadCondition.LoadAsset)`; on failure it logs an error and the scene does not start. `SceneInstance.Release()` releases `Assets`.
- Managers: `Manager<T>`, `ManagerWithMono<T>`, `UpdateableManager<T>` and `UpdateableManagerWithMono<T>` in `Manager/IManager.cs`. Each registers itself with `GameManager` in `Init()`.

### Battle loop
- `Battle` (SceneInstance) owns `Entitys`, `EnemySpawner` and the HUD. It drives the update loop by hand: `Update` passes `Time.deltaTime * TimeManager.Instance.GameSpeed` into `Entity.OnUpdate` and `EnemySpawner.OnUpdate`. Gameplay objects don't use their own `Update()`; they receive `OnUpdate(deltaTime)` / `OnFixedUpdate`. Pause works by setting GameSpeed (it is 0 during loading).
- `Entitys` instantiates units through `AssetCache` (from `PlayData.CreateInAdvanceData`), tracks active units, and **owns the object pools** for `SearchMethod` and `StatusInfluence`, one pool list per enum value.
- Hierarchy: `WorldObject` → `BattleUnit` → `Player` / `Enemy`. Each unit has a `UnitStatus` (`PlayerStatus` / `EnemyStatus`) that wraps `StatusAttributes` and a `StatusInfluenceInfo`.
- Unit AI and state use `BehaviourController`, a dictionary of `BehaviourState` subclasses keyed by `UnitState` (Idle / Stun / Action / Dead). Each unit type has its own state classes under `Battle/Player/BehaviourState` and `Battle/Enemy/BehaviourState`.

### Skill / action system (data-driven)
- Data is authored as ScriptableObjects (`*SO` classes, assets in `Assets/ScriptableObects/`; note the folder spelling). At runtime it becomes pooled plain-C# objects.
- `BaseActionData` (`DefaultActionData`, `RandomActionData`) handles cooldown, resource cost, target search (through a `SearchMethod`: `Self`, `ByDistance`, `InRange`) and async `Execute`. It runs a list of `ActionParameter`s (`MeleeHit`, `Projectile`, `ApplyStatusInfluence`). `AfterActionSO` chains another action after this one finishes.
- `StatusInfluence` subclasses (`Stun`, `Knockback`, `Invincible`, `MoveSpeedUp/Down`) are added through `AddStatusInfluenceData`. The stacking mode is `AddStatusInfluenceType`: Independent / Unique / Stack.
- **Adding a new subtype follows one fixed pattern:** add a value to its enum before the trailing `Length` entry (pools are sized by `(int)Enum.Length`), then add a case to the matching factory switch (`ActionDataPool.CreateActionData`, `ActionParameterPool.CreateActionParameter`, the `Entitys` pool creation, etc.), and create a matching `*SO` class if it is authored as data.
- `BaseActionData` uses ref counting (`IncreaseRefCount` / `DecreaseRefCount`) and returns itself to the pool when the count reaches 0.

### UI (UIController → UIWindowBase)
- Code is in `Assets/Script/UIBase/`. A window derives from `UIWindowBase`, or `UIWindowBase<TParam>` when it is opened with data. Its prefab root needs `Canvas`, `CanvasGroup` and a `SafeArea` (all asserted in `Initialize`); `GraphicRaycaster` and a `UIWindowTransition` are optional. The Addressables address must equal the class name.
- Open windows through `SceneInstance.UIController`: `OpenOrNull<T>()` opens at once; `Enqueue<T>()` shows windows one at a time, ordered by `AppearPriority` and then by request order. A window closes itself through `RequestClose()`. Closed windows are kept per type and reused; `UIController.Release()` destroys all of them.
- Lifecycle hooks are `OnInitialize` / `OnOpen` / `OnOpened` / `OnClose` / `OnClosed` / `OnRelease`. Subscribe in `OnOpen` and unsubscribe in `OnClose`; `OnClosed` is skipped when a window is reopened while closing.
- A hidden window has `CanvasGroup.alpha` 0. Don't disable its `Canvas` or GameObject: `overrideSorting` is ignored on a disabled `Canvas`, so prefabs must be saved with both enabled.
- Input inside a window is not blocked during open/close transitions (`interactable` is not used because it switches buttons to their disabled color). Check `State == UIWindowState.Opened` where running twice would be a problem.
- Sorting uses `UIWindowLayer` (HUD 0, Popup 1000, System 2000, Loading 3000): each value is the layer's first sorting order. A prefab sets `defaultLayer`, a caller may pass another layer, and a new window gets the highest order in its layer + 1. Layers are stored as numbers in prefabs, so add new ones between existing values and never renumber. Canvases nested inside a window must not use `overrideSorting`.
- A custom `UIWindowTransition` must apply its starting state before its first `await`; `UIProgressTransition` subclasses already do.

### Other systems
- `Addressable/` (design and decisions in `Claude_Log/Design/Addressables_Refactor_Design.md`):
  - `AssetScope`: a group of assets loaded and released together. Create it with `AssetCache.Instance.CreateScope()`, load with `LoadAsync` / `LoadLabelAsync`, and call `Release()` once. Loads return an `AssetLoadStatus`; they don't throw. Request concrete types (`GameObject`, `Sprite`), not `UnityEngine.Object`.
  - `AssetCache`: finds loaded assets (`TryGetLoadedAsset`) and instantiates loaded prefabs (`Instantiate` / `DestroyInstantiateObj`). It never loads on demand: an asset that isn't loaded gives null.
  - `AddressableBundleDownloader`: updates the catalog, then downloads and verifies every bundle. Once it is `Ready`, remote requests are blocked through `Addressables.WebRequestOverride`, so don't replace that hook afterwards. Tested against a local HTTP server; all groups are local for now.
- `Utilites/Tables/`: XML tables in `Assets/Tables/` (template: `Template.xml`) are converted to binary in `Resources/Tables`. A new table type needs a `TableType` enum entry, a `TRFoundation` subclass and a case in `TableFactory`.
- `CommandSystem/`: a partial static class. Project-specific pieces go in `Assets/Script/CommandSystem_Impl/` (compiled into the `CommandSystem` assembly through an `.asmref`), and commands are authored in the `CommandGraph` graph editor (`CommandSystem/Editor/Graph`, design in `Claude_Log/Design/CommandGraph_Design.md`, usage in `Claude_Log/Manual/CommandSystem_Manual.md`). It switches between UniTask and coroutine code paths on `ENABLE_UNITASK`, which is **not** defined in this project, so the coroutine path is the one that compiles.
- `UserController/`: virtual joystick and action buttons for mobile input. The camera follows the player through `ObjectFollower`, set up in `Battle.OnStart`.

## Rules
- Write all code comments, XML doc comments (<summary>), and your explanations/responses in Korean.
- Keep identifiers (class, method, variable names) in English.
- Don't modify code outside the requested scope. Report bugs found there instead of fixing them.
- After editing C#, compile with unity-pipeline and confirm 0 console errors.
- Do not commit after finishing work until I explicitly approve it.

## Code Convention Rules
- Allocation-conscious style: pre-sized collections, `for` loops over cached `Count` instead of LINQ or `foreach` in hot paths, object pools instead of `new` per use, `readonly struct` for small data carriers.
- Check invariants with `Debug.Assert` / `UnityEngine.Assertions.Assert` instead of throwing exceptions.
- Don't add try/catch unless asked.
- Check preconditions with Assert, not null-check branches. This applies to method parameters and any value passed in from other code.
- Use a null check only where null is a valid, intended state (e.g. an optional field or a value deliberately set to null).
- Exception: data that can fail at runtime in release builds (file or network I/O, save data, Addressables load results) must be handled explicitly, not only asserted.
- The precondition and null-check rules above do not apply to GameObject and Component references (they can be destroyed indirectly via parent or scene unload). Until their lifetime rules are written, ask before adding null checks for them.