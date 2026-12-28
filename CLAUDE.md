# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Unity **6000.3.29f1** (URP, 3D) project used to develop and test **Foundations**, a set of shared, game-agnostic modules. Foundations is its own repository (`https://github.com/sharpy74/Foundations.git`), included here as a git submodule at `Assets/Foundations`. The game prototype that used to live here (battle, skills, tables, virtual joystick) was removed on 2026-12-25; look in the git history before `41d39a60` if you need it.

Comments, notes and the READMEs are in Korean. Key packages: UniTask (`Cysharp.Threading.Tasks`, used for async), Addressables 2.10.3, Unity UI, Input System, `com.unity.pipeline`.

## Build / compile / test

There is no CLI build script. Use the **`unity-pipeline` skill** (backed by the `com.unity.pipeline` package) to drive the open Editor: compile, run tests, enter Play Mode, evaluate code, take screenshots. The `.csproj`/`.sln` files are Unity-generated — don't edit them.

There are no test assemblies yet (`com.unity.test-framework` is installed but unused). `AgentScripts/` holds CommandGraph smoke tests for `unity command script run`; each file's header says how to run it. They predate the split, and some steps need the removed `Battle` scene or sample graph.

## Code layout

| Path | Contents |
|---|---|
| `Assets/Foundations/` | The submodule. `Script/` has the modules, `FoundationResources/` has `UI.prefab`, `README.md` explains installation (Korean) |
| `Assets/Script/CommandSystem_Impl/` | This project's own part of `CommandSystem`: two enums and an `.asmref` |
| `Assets/Scenes/` | `Initial` → `Title` → `Battle`, in build list order. Each scene has a `SceneInstance` subclass of the same name in `Assets/Script/Scene/` |
| `Claude_Log/` | Design documents (`Design/`), manuals (`Manual/`) and daily logs. Git-ignored, so only on the working PC |

- Assemblies: `Addressable`, `Collections`, `CommandSystem`, `CommandSystem.Editor`, `Singleton`, `Utillites` (spelled that way, folder `Utilites`) and `EditorUtillity` have asmdefs and can't reference `Assembly-CSharp` types. The other modules (`GameTime`, `Manager`, `Scene`, `UIBase`) compile into `Assembly-CSharp`. Code is in the global namespace.
- Logging goes through the project's own `Debug` class (`Utilites/Debug.cs`), which is compiled out of release builds. `LogError` and `LogException` calls stay in, but do nothing there yet: they are reserved for analytics. Never call `UnityEngine.Debug`.
- Documents in `Claude_Log/` written before 2026-12-25 use old paths: `Assets/Script/<module>` is now `Assets/Foundations/Script/<module>`.

## Working with the submodule

- Changing anything under `Assets/Foundations/` changes the **Foundations repository**, not this one. Check which repository a change belongs to before editing or committing.
- Commit and push in this order: Foundations first, then the moved pin (`Assets/Foundations`) here. A pin to an unpushed commit can't be checked out anywhere else.
- Compile in this project before moving the pin. Removing something from Foundations can break this project.
- Keep Foundations free of game rules and of values that differ per game. Give the project a way to supply them instead (an `.asmref` folder, an interface, a subclass).
- If a change alters what a project must add or set up, update `README.md` in Foundations. Guidance for Claude belongs in this file, so don't add other `.md` files there.
- The user also has a separate clone at `D:\Unity Project\Foundations`. Changes pushed from here must be pulled there.

## Architecture

Paths below are relative to `Assets/Foundations/Script/`.

### Scene lifecycle (GameManager → SceneInstance)
- `GameManager` (a plain `MonoBehaviour`, DontDestroyOnLoad) must be placed in the first scene. `GameManager.Instance` only finds it and never creates one: if it is missing, it asserts (and returns null in release builds). It hooks `SceneManager.activeSceneChanged`. The `Initial` scene contains one, so start Play Mode from there.
- Change scenes only with `GameManager.LoadScene`. It releases the current `SceneInstance` (UI, loaded assets) before the old scene unloads, because a Single load destroys the old scene before `activeSceneChanged` fires. Calling `SceneManager.LoadScene` directly trips an assert.
- When a scene changes, it **reflects the scene name to a C# type** (`System.Type.GetType(sceneName)`) and creates a GameObject with that `SceneInstance` subclass. Every scene needs a subclass with exactly the same name, in `Assembly-CSharp` (no asmdef) and the global namespace.
- `SceneInstance.PreLoad()` finds the `"UI"` GameObject (`UIController`, from `UI.prefab`) and sets up the cameras and safe area. The scene must contain that object. `SceneInstance` does not call `CommandSystem`: a project that uses it calls `CommandSystem.LoadGraphDatasAsync` once before the first `OnEnterScene` (here in `Title`, after the download), and `OnEnterScene`, `NotifySceneStarted` and `OnExitScene` itself.
- `OnStart()` runs only when the subclass gets `OnPreLoaded()` called:
  - With assets to preload: create a `SceneAssetLoader` subclass in `PreLoad()`, assign it to `assetLoader`, await `LoadAssets()` and call `OnPreLoaded()` only when it returns `Succeeded`. The subclass fills `requests` with `AssetRequest`s in its constructor. On failure it logs an error; the caller decides what to do.
  - Without assets: leave `assetLoader` null and call `OnPreLoaded()` at the end of `PreLoad()`.
- `SceneAssetLoader` owns its `AssetScope`; `SceneInstance.Release()` releases it.
- The first scene must prepare content before `base.PreLoad()`: `AddressableBundleDownloader` `CheckAsync()` → `DownloadAsync()`. **All downloading finishes there.** Code that loads assets must run after it and must not check or wait for the downloader. The one exception here is `Initial`: it initializes Addressables and loads `InitialSceneAssetLoader` (`LoadingUI`) before `Title` runs the downloader, and never releases it. Only assets in local groups may go there. `Initial` also holds the only `EventSystem`, under `GameManager`; don't add one to other scenes.
- Managers: `Manager<T>`, `UpdateableManager<T>` and `UpdateableManagerWithMono<T>` in `Manager/IManager.cs`. Each registers itself with `GameManager` in `Init()`; `GameManager` calls `OnUpdate()` on the updateable ones every frame and `ClearData()` on all of them. `GameManager` itself is not a manager.

### UI (UIController → UIWindowBase)
- Code is in `UIBase/`. A window derives from `UIWindowBase`, or `UIWindowBase<TParam>` when it is opened with data. Its prefab root needs `Canvas`, `CanvasGroup` and a `SafeArea` (all asserted in `Initialize`); `GraphicRaycaster` and a `UIWindowTransition` are optional. The Addressables address must equal the class name.
- Open windows through `SceneInstance.UIController`: `OpenOrNull<T>()` opens at once; `Enqueue<T>()` shows windows one at a time, each after the previous queued window has closed, ordered by `AppearPriority` and then by request order. Only queued windows take turns: windows opened with `OpenOrNull` neither wait nor make the queue wait, so windows that must not overlap must all be queued. Open the main HUD with `OpenOrNull`, because a queued one holds the queue until it closes. `FindTopWindowOrNull()` gives the top window, HUD layer included. A window closes itself through `RequestClose()`. Closed windows are kept per type and reused; `UIController.Release()` destroys all of them.
- Lifecycle hooks are `OnInitialize` / `OnOpen` / `OnOpened` / `OnClose` / `OnClosed` / `OnRelease`. Subscribe in `OnOpen` and unsubscribe in `OnClose`; `OnClosed` is skipped when a window is reopened while closing.
- A hidden window has `CanvasGroup.alpha` 0. Don't disable its `Canvas` or GameObject: `overrideSorting` is ignored on a disabled `Canvas`, so prefabs must be saved with both enabled.
- Input inside a window is not blocked during open/close transitions (`interactable` is not used because it switches buttons to their disabled color). Check `State == UIWindowState.Opened` where running twice would be a problem.
- Sorting uses `UIWindowLayer` (HUD 0, Popup 1000, System 2000, Loading 3000): each value is the layer's first sorting order. A prefab sets `defaultLayer`, a caller may pass another layer, and a new window gets the highest order in its layer + 1. Layers are stored as numbers in prefabs, so add new ones between existing values and never renumber. Canvases nested inside a window must not use `overrideSorting`.
- A custom `UIWindowTransition` must apply its starting state before its first `await`; `UIProgressTransition` subclasses already do.
- Back input (Android back / Esc) belongs to the scenes, not to `UIController`: `Title` and `Battle` check `BackInput.WasPressedThisFrame` (`Assets/Script/BackInput.cs`, which reads the `System/Back` action in `Assets/InputSystem_Actions.inputactions`) in `Update()` and call their `OnBackPressed()`, which calls `OnBack()` on the top window only. By default that closes the window if `CanClose` is true (default: while open; `LoadingUI` and `HUD` return false). `CanClose` is about the user closing it: `RequestClose()` from code still works. A window that does something other than close overrides `OnBack()`, as `HUD` does. Don't check window types in the scene. `Title` acts on its own when no window is open. A new scene needs the same.
- There is no popup manager or popup base class, on purpose (2026-12-27): one was built and removed, because `UIController` already did its job. A popup is a plain window opened through `UIController`. Before adding a popup manager again, read chapter 1 of `Claude_Log/Design/Popup_Design.md`. One that must pause the game or block player input does so in `OnOpen` and undoes it in `OnClose`.

### Addressables (`Addressable/`)
Design and decisions are in `Claude_Log/Design/Addressables_Refactor_Design.md`.
- `AssetScope`: a group of assets loaded and released together. Create it with `AssetCache.Instance.CreateScope()`, load with `LoadAsync` / `LoadLabelAsync`, and call `Release()` once. Loads return an `AssetLoadStatus`; they don't throw. Request concrete types (`GameObject`, `Sprite`), not `UnityEngine.Object`.
- `AssetCache`: finds loaded assets (`TryGetLoadedAsset`) and instantiates loaded prefabs (`Instantiate` / `DestroyInstantiateObj`). It never loads on demand: an asset that isn't loaded gives null.
- `AddressableBundleDownloader`: updates the catalog, then downloads and verifies every bundle. Once it is `Ready`, remote requests are blocked through `Addressables.WebRequestOverride`, so don't replace that hook afterwards. Tested against a local HTTP server; all groups are local for now.
- Addressables settings and groups belong to each project (`Assets/AddressableAssetsData`), not to the submodule. Assets inside Foundations must be registered in every project that uses them.

### CommandSystem (`CommandSystem/`)
- A partial static class that runs scripted sequences (tutorials, cutscenes). Commands are authored in the `CommandGraph` graph editor (`CommandSystem/Editor/Graph`; create one with `Assets > Create > Command Context > Command Graph`) and exported to `CommandGraphData` assets, which are loaded by the Addressables label `CommandData`. Design: `Claude_Log/Design/CommandGraph_Design.md`. Usage: `Claude_Log/Manual/CommandSystem_Manual.md`.
- Each project supplies `CommandContextType` and `CommandResetFlag` in a folder with a `CommandSystem.asmref`, which compiles them into the `CommandSystem` assembly. Here that is `Assets/Script/CommandSystem_Impl/`. Don't remove the values marked as required by the module, and never renumber `CommandResetFlag`, because assets store its numbers.
- The module asks the project to pause, resume and handle interrupted graphs through `ICommandSystemHost`, registered with `CommandSystem.SetHost`. This project doesn't implement it.
- It switches between UniTask and coroutine code paths on `ENABLE_UNITASK`, which is **not** defined in this project, so the coroutine path is the one that compiles.

## Rules
- Write all code comments, XML doc comments (<summary>), and your explanations/responses in Korean.
- Keep identifiers (class, method, variable names) in English.
- Don't modify code outside the requested scope. Report bugs found there instead of fixing them.
- Don't treat changing Foundations code (`Assets/Foundations/`) as the first option. Look for a solution on the project side first (`Assets/Script/`, a subclass, an interface implementation, an `.asmref` folder). If only a Foundations change can solve it, explain why and ask before editing.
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