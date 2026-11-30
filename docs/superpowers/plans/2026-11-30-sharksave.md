# SharkSave Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Easy Save'e bağlı, oyuna gömülü kayıt sistemini Newtonsoft JSON kullanan, VContainer'sız da çalışan taşınabilir SharkSave sistemine dönüştürmek ve Sharkadula'yı ona bağlamak.

**Architecture:** Taşınabilir kod `Assets/SharkSave/` altında `SharkSave` namespace'inde; saf C# katman (veri, serializer, storage, oturum) + Unity katmanı (`SharkSaveManager`, `SharkSaveScene`, `SaveableEntity`, hazır saver'lar). Sharkadula'ya özel bağlantı (`VContainer`, `GameService`, `ItemCatalog`, oyun doğrulayıcısı) `Assets/Scripts/Systems/SaveSystem/` altında kalır.

**Tech Stack:** Unity 6000.5.9f1, C#, Newtonsoft JSON (`com.unity.nuget.newtonsoft-json` 3.2.2), UniTask, VContainer (yalnız Sharkadula tarafı), Unity CLI `script run` kontrolleri.

**Spec:** [docs/superpowers/specs/2026-11-30-portable-save-system-design.md](../specs/2026-11-30-portable-save-system-design.md)

## Global Constraints

- `Assets/SharkSave/**` içinde `VContainer`, `ES3`, `PrimeTween`, `ItemCatalog`, `GameService`, `PlayerSaveData`, `sharkadula` geçmez (Task 1'deki `Independence` kontrolü her task sonunda çalışır).
- `TypeNameHandling.None` her yerde; JSON'da tür adı yok.
- Format sürümü `3`; varsayılan klasör `Application.persistentDataPath/SaveData`, dosya `<slot>.json`, varsayılan slot `quickSave`, görünen ad `Quick Save`.
- Eski `SavesV3`, `SavesV2`, `Saves` dosyalarına dokunulmaz.
- Testler yalnız `<proje>/Temp/SharkSaveChecks/<guid>` altına yazar; `Application.persistentDataPath` kullanılmaz.
- Asset taşıma `.meta` ile birlikte (`git mv`); `SaveableEntity.cs.meta` GUID'i (`b162209b0ca3654438bd14421ca01703`) ve `uniqueId` alan adı korunur. Silmeden önce `/unity-guid-refs`.
- Runtime koduna `UnityEditor`/NUnit yok; editor kodu `Assets/SharkSave/Editor/`.
- CLAUDE.md: commit/push yalnız kullanıcı isteyince. Task sonlarında commit yerine "Checkpoint" vardır.
- Editor doğrulaması bu worktree'de gitignore'lu PrimeTween ve Easy Save olmadan derlenmez. Uygulamaya başlamadan önce kullanıcıya sor: Editor bu worktree'de mi açılacak (iki klasör kopyalanarak) yoksa iş `NoError` checkout'unda mı yürütülecek. Easy Save Task 4 bitene kadar derleme için gerekir.
- Kontrol çalıştırma: `unity script run --file AgentScripts/<Dosya>.cs --entry <Sınıf.Metot>`; beklenen çıktı `PASS: …`, hata `Exception` mesajı.

## Review Focus

1. Yapıcıda dolu liste/sözlük alanı olan state DTO'su yüklenince elemanlar çoğalmamalı (`ObjectCreationHandling.Replace`) → Task 1 `ListsAreReplaced`.
2. Büyük harfli/GUID entity ID'leri ve bileşen anahtarları JSON'da camelCase'e çevrilmemeli → Task 1 `DictionaryKeysPreserved`.
3. Sahne başlangıcı ya da başka bir kayıt/yükleme sürerken gelen `Collect`/`SaveAsync`/`LoadAsync` reddedilmeli, oturum değişmemeli → Task 4 `BusyRejects`.
4. Kayıtta karşılığı olmayan yeni bileşen varsayılan değerle başlamalı; bileşeni kalmamış anahtar uyarıyla düşmeli, sahne başlangıcı başarısız olmamalı → Task 4 `MissingAndExtraKeys`.
5. Klasördeki bozuk JSON, yanlış sürüm veya artık `.tmp` dosyası listelemeyi bozmamalı; o slotun yüklenmesi `Fail` dönmeli → Task 2 `CorruptFilesSkipped`.

---

### Task 1: Veri modeli, Unity converter'ları, serializer

**Files:**
- Modify: `Packages/manifest.json` (`"com.unity.nuget.newtonsoft-json": "3.2.2"` ekle)
- Move: `Assets/Scripts/Systems/SaveSystem/Core/Result.cs` → `Assets/SharkSave/Runtime/Result.cs` (`git mv`, `.meta` dahil)
- Create: `Assets/SharkSave/Runtime/Data/SaveFile.cs`, `Assets/SharkSave/Runtime/Serialization/UnityJsonConverters.cs`, `Assets/SharkSave/Runtime/Serialization/SaveSerializer.cs`
- Modify: `Result` kullanan her oyun dosyasına `using SharkSave;` (`grep -rln "\bResult\b" Assets/Scripts --include=*.cs`)
- Test: `AgentScripts/SharkSaveChecks.cs`

**Interfaces:**
- Produces:
```csharp
namespace SharkSave {
  public class Result { bool Success; string ErrorMessage; static Result Ok(); static Result Fail(string); }   // mevcut gövde
  public sealed class Result<T> : Result { public T Value; public static Result<T> Ok(T value); public static new Result<T> Fail(string); }
  public sealed class SaveFile { public const int CurrentFormatVersion = 3; public int FormatVersion; public SaveMetadata Metadata; public SaveData Data; }
  public sealed class SaveMetadata { public string Slot, DisplayName, GameVersion; public DateTime SavedAtUtc; }
  public sealed class SaveData { public string ResumeScene; public Dictionary<string, EntityRecord> Objects = new(StringComparer.Ordinal); public SaveData ShallowCopy(); }
  public sealed class EntityRecord { public const string SceneMembershipKey = "SharkSaveScene";
    public bool Removed, Global; public string PrefabId; public Vector3 SpawnPosition; public Quaternion SpawnRotation = Quaternion.identity;
    public Dictionary<string, JToken> Components = new(StringComparer.Ordinal); }
  public static class SaveSerializer {
    public static JsonSerializer Serializer { get; }
    public static string Serialize(SaveFile file, bool pretty);
    public static Result<SaveFile> Deserialize(string json);   // sürüm != 3, null Metadata/Data/Objects, JsonException → Fail
    public static JToken ToToken(object state);
    public static object FromToken(JToken token, Type type);   // hata → exception (çağıran yakalar)
  }
}
```
- Serializer ayarları: `TypeNameHandling.None`, `MaxDepth = 64`, `ObjectCreationHandling.Replace`, `MissingMemberHandling.Ignore`, `ReferenceLoopHandling.Error`, `DateTimeZoneHandling.Utc`, `ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false } }`, converter'lar: `Vector2/3/4`, `Vector2Int/3Int`, `Quaternion`, `Color` (alan adları `x,y,z,w` / `r,g,b,a`).

- [ ] **Step 1: Kontrolleri yaz** — `AgentScripts/SharkSaveChecks.cs` (`public static class SharkSaveChecks`, `Check(bool,string)` yardımcı, her metot `"PASS: …"` döner):
```csharp
JsonRoundTrip():   // Vector3(1,2,3), Quaternion.Euler(0,0,90), Color(1,0,0,0.5), Vector2Int(4,5) alanlı DTO → ToToken → SaveFile → Serialize → Deserialize → FromToken; tüm değerler eşit; Removed/Global/PrefabId korunur
DictionaryKeysPreserved(): // Objects["Player-ABC"] ve Components["TransformSaver"] JSON metninde aynen geçer
ListsAreReplaced(): // class Dto { public List<int> Items = new() { 1 }; } kaydı [1,2] → yüklenen Items.Count == 2
RejectsTypeNames(): // Serialize çıktısında "$type" yok; "$type" içeren JSON yüklenince tip oluşturulmaz (ToObject sonucu Dto, başka tip değil)
RejectsBadFiles(): // formatVersion 2, "data" eksik, "{" → Deserialize(...).Success == false, ErrorMessage boş değil
Independence(): // Assets/SharkSave altındaki .cs dosyalarında Global Constraints'teki yasak kelimeler yok (büyük/küçük harf duyarsız "sharkadula")
```
- [ ] **Step 2: Çalıştır, FAIL gör** — `unity script run --file AgentScripts/SharkSaveChecks.cs --entry SharkSaveChecks.JsonRoundTrip` → tip bulunamadı hatası.
- [ ] **Step 3: Manifest + `Result` taşıma + yukarıdaki tipleri uygula.** `unity recompile` temiz.
- [ ] **Step 4: Altı kontrolü çalıştır** → hepsi `PASS`.
- [ ] **Step 5: Checkpoint** — `git status --short`; `.meta` dosyaları yeni/taşınan dosyalarla birlikte.

### Task 2: Depolama

**Files:**
- Move: `Assets/Scripts/Systems/SaveSystem/Storage/SaveDirectoryAccess.cs` → `Assets/SharkSave/Runtime/Storage/SaveDirectoryAccess.cs` (namespace `SharkSave`, `internal` kalır; eski `EasySaveStorage` ve `Legacy/SaveService` dosyalarına `using SharkSave;`)
- Create: `Assets/SharkSave/Runtime/Storage/ISaveStorage.cs`, `Assets/SharkSave/Runtime/Storage/FileSaveStorage.cs`
- Test: `AgentScripts/SharkSaveChecks.cs`

**Interfaces:**
- Produces:
```csharp
public interface ISaveStorage {          // namespace SharkSave (global ISaveStorage ile çakışmaz)
  UniTask<Result> WriteAsync(string slot, string json);
  UniTask<Result<string>> ReadAsync(string slot);
  UniTask<Result> DeleteAsync(string slot);
  UniTask<Result<IReadOnlyList<string>>> ListSlotsAsync();
}
public sealed class FileSaveStorage : ISaveStorage { public FileSaveStorage(string directory); public string Directory { get; } }
```
- Slot doğrulaması `EasySaveStorage.Settings` ile aynı kurallar. Yazım: `<slot>.json.tmp`'ye yaz → hedef varsa `File.Replace(tmp, target, null)`, yoksa `File.Move`. I/O senkron, `UniTask.FromResult` ile döner. Listeleme yalnız `*.json` (`.tmp` hariç); klasör yoksa boş liste (`SaveDirectoryAccess.Exists`).

- [ ] **Step 1: Kontrolleri yaz:**
```csharp
StorageRoundTrip(): // Temp klasörü; Write("a", "{\"x\":1}") → Read == aynı metin; ikinci Write içeriği değiştirir; dosya "a.json", "a.json.tmp" yok; List == ["a"]; Delete sonrası Read Fail
UnsafeSlots():      // "../escape", "..\\escape", "", ".", "..", mutlak yol → Write/Read/Delete Fail
CorruptFilesSkipped(): // klasöre "b.json.tmp" ve "c.txt" koy → List == ["a"] (yalnız .json)
```
- [ ] **Step 2: Çalıştır, FAIL gör.**
- [ ] **Step 3: Uygula.** `unity recompile` temiz.
- [ ] **Step 4: Kontroller + `Independence`** → `PASS`.
- [ ] **Step 5: Checkpoint.**

### Task 3: Oturum ve doğrulama (saf C#)

**Files:**
- Create: `Assets/SharkSave/Runtime/Session/ISaveValidator.cs`, `Assets/SharkSave/Runtime/Session/StructuralValidator.cs`, `Assets/SharkSave/Runtime/Session/SaveSession.cs`
- Test: `AgentScripts/SharkSaveChecks.cs`

**Interfaces:**
- Consumes: Task 1 `SaveData`, `EntityRecord`, `Result`.
- Produces:
```csharp
public interface ISaveValidator { Result Validate(SaveData data); }
public static class StructuralValidator { public static Result Validate(SaveData data, Func<string, bool> sceneExists); }
public sealed class SaveSession {
  public SaveData Current { get; }                 // null = oturum yok
  public EntityRecord Get(string id);
  public void Replace(SaveData data); public void Clear();
  // Aday = Current kopyası − removedIds + updates, ResumeScene = sceneName; validate → persist (null olabilir) → başarıda Current = aday.
  public Result Commit(string sceneName, IReadOnlyDictionary<string, EntityRecord> updates, IEnumerable<string> removedIds,
                       Func<SaveData, Result> validate, Func<SaveData, Result> persist);
}
```
- Yapısal kurallar (spec "Depolama ve doğrulama"): `ResumeScene` dolu ve `sceneExists` true; boş ID yok; `Removed` kayıtta `Components` boş, `PrefabId` boş, `Global` false; her `SceneMembershipKey` bileşeni `{"dynamicIds":[…]}` ve listedeki her ID var, silinmemiş, `PrefabId` dolu, tek sahibi var; sahibi olmayan `PrefabId`'li kayıt yok.

- [ ] **Step 1: Kontrolleri yaz:**
```csharp
StructuralValidation(): // geçerli veri Ok; her kural için bozulmuş bir kopya Fail (removed+components, removed+global, iki sahne aynı dinamik ID, sahipsiz dinamik, eksik sahne)
FailedCommitKeepsSession(): // Current dolu; validate Fail döner → Current referansı ve içeriği aynı; persist Fail döner → aynı; ikisi Ok → yeni veri, removedIds çıkarılmış
```
- [ ] **Step 2: FAIL gör. Step 3: Uygula. Step 4: PASS + `Independence`. Step 5: Checkpoint.**

### Task 4: Unity katmanına geçiş ve Sharkadula entegrasyonu

Bu task tek parçadır: `SaveableEntity`'nin GUID'i korunarak yeniden yazılması eski sistemi kırar; proje ancak task sonunda yeniden derlenir.

**Files (taşınabilir):**
- Create: `Assets/SharkSave/Runtime/ISavable.cs`, `SaveableBehaviour.cs`, `IPrefabProvider.cs`, `SavePrefabRegistry.cs`, `IObjectInstantiator.cs`, `RestoreReason.cs`, `SharkSaveScene.cs`, `SharkSaveManager.cs` (hepsi `Assets/SharkSave/Runtime/`)
- Move + rewrite: `Assets/Scripts/Systems/SaveSystem/Unity/SaveableEntity.cs` → `Assets/SharkSave/Runtime/SaveableEntity.cs`

**Files (Sharkadula):**
- Create: `Assets/Scripts/Systems/SaveSystem/SharkadulaSaveValidator.cs` (eski `WorldSaveValidator` kurallarını bileşen token'larını `FromToken` ile kendi tiplerine çevirerek uygular), `ItemCatalogPrefabProvider.cs`, `VContainerInstantiator.cs`, `SceneFlowBridge.cs`
- Modify: `Assets/Scripts/Systems/DependencyInjection/AppLifetimeScope.cs`, `SceneLifetimeScope.cs`, `Assets/Scripts/Systems/GameService.cs`, `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/Persistence/PlayerSaveAdapter.cs`, `Assets/Scripts/Enemy/EnemyController.cs`, `Assets/Scripts/Items/DropObject.cs`, `Assets/Scripts/Items/ItemCatalog.cs`, `Assets/Scripts/World/Trap.cs`, `Assets/Scripts/World/Interactables/Chest.cs`, `Door.cs`, `Assets/Scripts/UI/InGame/DeathMenuUI.cs`, `GameSaveTextUI.cs`, `Assets/Scripts/UI/MainMenu/UIManager.cs`
- Modify (asset): `Assets/Prefabs/AppLifetimeScope.prefab` (+`SharkSaveManager`), `Assets/Scenes/{MainMenu,Episode(01),EndGame}.unity` (`SceneLifetimeScope` objesine `SharkSaveScene`; Episode'da oyuncunun `SaveableEntity.isGlobal = true`). Bir defalık editor script'i: `AgentScripts/SharkSaveMigration.cs` (`Run()`), sahneleri açar, bileşeni ekler, kaydeder.
- Delete (`/unity-guid-refs` sonrası): `Assets/Scripts/Systems/SaveSystem/{Core,Game,Storage,Unity,Legacy}/**` (kalan dosyalar), `Assets/Scripts/Items/ItemDynamicObjectFactory.cs`
- Test: `AgentScripts/SharkSaveSceneChecks.cs` (Play Mode, geçici sahne)

**Interfaces:**
- Consumes: Task 1–3.
- Produces:
```csharp
public interface ISavable { string SaveKey { get; } Type StateType { get; } object CaptureState(); void RestoreState(object state); }
public abstract class SaveableBehaviour<TState> : MonoBehaviour, ISavable {
  [SerializeField] private string saveKey;                  // boşsa GetType().Name
  protected abstract TState Capture(); protected abstract void Restore(TState state);
}
public enum RestoreReason { None, LoadedGame, SceneTransition }
public interface IPrefabProvider { GameObject GetPrefab(string prefabId); }
[CreateAssetMenu(menuName = "SharkSave/Prefab Registry")] public sealed class SavePrefabRegistry : ScriptableObject, IPrefabProvider { /* [Serializable] Entry { string id; GameObject prefab; } listesi */ }
public interface IObjectInstantiator { GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene); }

[DefaultExecutionOrder(-4000), DisallowMultipleComponent, AddComponentMenu("SharkSave/Saveable Entity")]
public sealed class SaveableEntity : MonoBehaviour {
  // [SerializeField] string uniqueId; [SerializeField] bool isGlobal;
  string UniqueId; bool IsGlobal; string PrefabId; bool IsDynamic; bool IsRemoved; bool HasStarted; string StartupError;
  IReadOnlyList<ISavable> GetSavables();                    // aynı GameObject, sıra korunur; anahtar çakışması → InvalidOperationException
  void MarkRemoved(); void SetUniqueId(string id); void InitializeDynamic(string prefabId, string id); void GenerateNewId();
}

[DefaultExecutionOrder(-4500), DisallowMultipleComponent, AddComponentMenu("SharkSave/Save Scene")]
public sealed class SharkSaveScene : MonoBehaviour {
  // [SerializeField] string saveId (OnValidate boşsa GUID); [SerializeField] SavePrefabRegistry prefabRegistry
  public static SharkSaveScene For(Scene scene);
  public string SaveId { get; } public bool IsReady { get; }
  public IPrefabProvider PrefabProvider { get; set; }        // varsayılan prefabRegistry
  public IObjectInstantiator Instantiator { get; set; }      // varsayılan Object.Instantiate + MoveGameObjectToScene
  public SaveableEntity Spawn(string prefabId, Vector3 position, Quaternion rotation);
  public void ReportInitializationError(string message);
  // internal: Capture(), MarkRemoved(entity), Track(entity), CompleteCollect(), GetRecord(id)
}

[DefaultExecutionOrder(-6000), AddComponentMenu("SharkSave/Save Manager")]
public sealed class SharkSaveManager : MonoBehaviour {
  // [SerializeField] string folderName = "SaveData", defaultSlot = "quickSave", displayName = "Quick Save"; bool prettyPrint = true, dontDestroyOnLoad = true
  public static SharkSaveManager Instance { get; }           // yoksa varsayılan ayarlarla oluşturur ve uyarı loglar
  public ISaveStorage Storage { get; set; } public ISaveValidator Validator { get; set; }
  public RestoreReason RestoreReason { get; } public string ResumeScene { get; } public bool HasSession { get; } public bool IsBusy { get; }
  public event Action<Result> Saved, Loaded; public event Action<Scene, Result> SceneRestored;
  public Result Collect();
  public UniTask<Result> SaveAsync(string slot = null);
  public UniTask<Result> LoadAsync(string slot = null);
  public UniTask<Result> LoadAndOpenAsync(string slot = null);
  public Result CollectForSceneChange();                     // collect + RestoreReason = SceneTransition bir sonraki sahne için
  public UniTask<Result> ChangeSceneAsync(string sceneName);
  public void NewGame();
  public UniTask<Result> DeleteAsync(string slot);
  public UniTask<Result<IReadOnlyList<SaveMetadata>>> ListAsync();   // bozuk/yanlış sürümlü slotlar uyarıyla atlanır
}
```
- Sharkadula: `SceneFlowBridge : IInitializable, IDisposable` — `Initialize` → `GameService.BeginScene(scene)`, `SharkSaveManager.SceneRestored` (bu sahne) → `GameService.CompleteScene`. `SceneLifetimeScope`: `spawnerSaveId` alanı ve eski kayıtlar kalkar; `RegisterBuildCallback` içinde `saveScene.Instantiator = new VContainerInstantiator(container)` ve `saveScene.PrefabProvider = new ItemCatalogPrefabProvider(container.Resolve<ItemCatalog>())` (build callback `SharkSaveScene.Awake`'ten önce çalışır: scope -5000 < -4500). `AppLifetimeScope`: `[SerializeField] SharkSaveManager saveManager; builder.RegisterComponent(saveManager);` build callback'te `saveManager.Validator = new SharkadulaSaveValidator(catalog)`.
- `GameService`: `GameSaveService` yerine `SharkSaveManager`; `ContinueGame`/`RestartGame` → `UniTask<Result> ContinueGameAsync()` / `UniTask RestartGameAsync()` (UI çağıranları `.Forget()`); `ChangeScene(sceneName, collect)` imzası korunur, Sharkadula köprüsü `CollectForSceneChange` geçirir. `StartNewGame` → `NewGame()`.
- Oyun `ISavable` sınıfları: `public string SaveKey => nameof(<Sınıf>);`. `PlayerController`: `SetUniqueId("sharkadula.player")` korunur (sabit Sharkadula tarafında `PlayerController.SaveId`), F5 → `SaveAsync().Forget()`, `ReportInitializationError` → `SharkSaveScene.For(gameObject.scene)`. `PlayerSaveAdapter`: `RestoreReason == SceneTransition`.

- [ ] **Step 1: Play Mode kontrollerini yaz** — `SharkSaveSceneChecks` geçici sahne kurar (`SharkSaveManager` + `Storage = new FileSaveStorage(<Temp>)`, `SharkSaveScene` + test `SavePrefabRegistry`, iki `ISavable` taşıyan entity):
```csharp
MultiSavableRoundTrip():  // A.value=3, B.text="x" → SaveAsync → değerleri boz → LoadAsync + sahneyi yeniden aç → A.value==3, B.text=="x"
DuplicateKeyFailsStartup(): // aynı SaveKey'li iki bileşen → SceneRestored(Fail) mesajı entity adını içerir
MissingAndExtraKeys():    // kayıtta yalnız A var, nesnede A+C → C varsayılan, başlangıç Ok; kayıtta D fazladan → Ok, sonraki Collect sonrası Components'te D yok
DynamicRoundTrip():       // Spawn("cube", (1,2,0)) → SaveAsync → yeniden aç → aynı UniqueId, aynı PrefabId, konum (1,2,0); MarkRemoved → SaveAsync → yeniden aç → yok, kayıtta ID yok
StaticRemoval():          // sahne nesnesi MarkRemoved → Collect → kayıt Removed=true → yeniden açılınca kapalı
GlobalEntity():           // Global entity MarkRemoved → InvalidOperationException; iki sahnede aynı global ID kabul edilir
BusyRejects():            // SaveAsync tamamlanmadan / sahne IsReady değilken Collect, SaveAsync, LoadAsync → Fail, Current değişmez
TransitionReason():       // CollectForSceneChange → yeni sahnede bileşen RestoreReason == SceneTransition görür; LoadAsync sonrası LoadedGame
FailedValidationKeepsSession(): // Validator Fail dönerken SaveAsync → Fail, Current ve dosya değişmez
```
- [ ] **Step 2: Taşınabilir bileşenleri uygula** (eski sistem derlenmez hâle gelir; bu beklenen ara durum).
- [ ] **Step 3: Sharkadula entegrasyonunu uygula ve eski dosyaları sil** (`/unity-guid-refs` ile her silinen script'in sahne/prefab referansı olmadığını doğrula).
- [ ] **Step 4: `unity recompile`** → hata yok; `grep -rn "ES3\|EasySave\|GameSaveService\|SceneSaveContext\|DynamicObjectSpawner" Assets --include=*.cs` → boş.
- [ ] **Step 5: `unity script run --file AgentScripts/SharkSaveMigration.cs --entry SharkSaveMigration.Run`** → üç sahne ve prefab güncellendi; `git diff --stat Assets/Scenes Assets/Prefabs` yalnız beklenen dosyalar.
- [ ] **Step 6: Kontroller** → hepsi `PASS`; Task 1–3 kontrolleri + `Independence` tekrar `PASS`.
- [ ] **Step 7: `/unity-verify`** → Episode(01) Play Mode: F5 → ana menü → Devam (konum/can/envanter aynı); sandık aç/kapı → F5 → Restart (durum korunur); eşya topla (MarkRemoved) → F5 → Devam (geri gelmez). Console'da hata yok.
- [ ] **Step 8: Checkpoint.** Kullanıcıya: Easy Save asset klasörü artık yerelden kaldırılabilir.

### Task 5: Hazır Unity saver'ları

**Files:**
- Create: `Assets/SharkSave/Runtime/Savers/TransformSaver.cs`, `Rigidbody2DSaver.cs`, `RigidbodySaver.cs`, `AnimatorSaver.cs`
- Test: `AgentScripts/SharkSaveSceneChecks.cs`

**Interfaces:**
- Consumes: `SaveableBehaviour<TState>`.
- Produces (Inspector alanları; `AddComponentMenu("SharkSave/…")`, `[RequireComponent]` ilgili Unity bileşeni):
  - `TransformSaver`: `bool saveRotation = true, saveScale = false; Space space = Space.World` (Local'de `localPosition/localRotation`; scale her zaman `localScale`).
  - `Rigidbody2DSaver`: her zaman `linearVelocity, angularVelocity`; `bool savePose = false, saveBodyType = false, saveSimulated = false`. Pose `rb.position/rb.rotation` ile yazılır.
  - `RigidbodySaver`: her zaman `linearVelocity, angularVelocity`; `bool savePose = false, saveIsKinematic = false`.
  - `AnimatorSaver`: her katman `fullPathHash + normalizedTime`; `bool saveParameters = true, saveLayerWeights = false, saveSpeed = false`. Trigger parametreleri atlanır. Restore: parametreler → `Play(hash, layer, time)` → `Update(0)`. `runtimeAnimatorController == null` veya kapalıysa no-op.

- [ ] **Step 1: Kontrolleri yaz:**
```csharp
TransformSaverRoundTrip():  // pos (1,2,3), rot Euler(0,0,45), scale (2,2,2); saveScale=false → scale geri yüklenmez, saveScale=true → yüklenir; Local uzayda parent altında localPosition eşit
Rigidbody2DRoundTrip():     // velocity (3,-1), angular 90, savePose → position (5,5); bodyType Kinematic yalnız saveBodyType ile döner
RigidbodyRoundTrip():       // 3D eşdeğeri
AnimatorRoundTrip():        // Trap prefab'ının controller'ı; bir duruma Play + normalizedTime 0.5, bool/float parametre → restore sonrası GetCurrentAnimatorStateInfo(0).fullPathHash ve normalizedTime (±0.01) eşit, parametreler eşit; controller'sız animator hata vermez
```
- [ ] **Step 2: FAIL gör. Step 3: Uygula. Step 4: PASS + `Independence`. Step 5: Checkpoint.**

### Task 6: Editor araçları

**Files:**
- Move + rewrite: `Assets/Editor/SaveableEntityEditor.cs` → `Assets/SharkSave/Editor/SharkSaveEditorTools.cs` (`git mv`; menüler `Tools/SharkSave/Validate Build Scene IDs`, `Tools/SharkSave/Fix Duplicate Scene IDs`; build öncesi kontrol `SaveIdBuildCheck` aynı)
- Test: `AgentScripts/SharkSaveChecks.cs`

**Interfaces:**
- Kimlik kümesi: build sahnelerindeki tüm `SaveableEntity.UniqueId` + `SharkSaveScene.SaveId`. Global entity'ler tekrar edebilir; aynı ID hem global hem global olmayan olarak geçerse hata. `SceneLifetimeScope`/`sharkadula.player` referansı yok.
- Produces: `public static Result SharkSaveEditorTools.ValidateBuildScenes()` (menü bunu çağırır).

- [ ] **Step 1: Kontrol yaz** — `BuildSceneIds()`: `ValidateBuildScenes().Success == true` (mevcut üç sahne).
- [ ] **Step 2: Uygula. Step 3: PASS + `Independence`; menüden çalıştır, Console temiz. Step 4: Checkpoint.**

### Task 7: Eski kontroller ve belgeler

**Files:**
- Delete: `AgentScripts/SaveRegressionChecks.cs`, `IdSaveRegressionChecks.cs`, `IdSaveSceneFixture.cs`, `SaveArchitectureChecks.cs`, `SaveReviewRegressionChecks.cs` (kapsamları Task 1–6 kontrollerine geçti)
- Modify: `AgentScripts/DIRegressionChecks.cs`, `PlayerRegressionChecks.cs`, `PlayerServiceChecks.cs`, `UIRegressionChecks.cs`, `UIConsistencyChecks.cs` (eski kayıt tiplerine dokunan kısımları yeni API'ye uyarla; Legacy kısımlarını kaldır), `AgentScripts/README.md`
- Create: `Assets/SharkSave/README.md` (kurulum: Newtonsoft + UniTask; hızlı başlangıç; `ISavable`/`SaveableBehaviour<T>`; saver tablosu; dinamik nesneler ve `SavePrefabRegistry`; VContainer ile kullanım örneği; sınırlar: WebGL denenmedi, `Dictionary<string, object>` değerleri `long/double/JObject` döner, additive sahne yok)
- Modify: `Assets/Scripts/Systems/SaveSystem/README.md` (yalnız Sharkadula notları + SharkSave rehberine bağlantı), `.claude/rules/save-system.md` (paths'e `Assets/SharkSave/**`; Easy Save/Legacy kuralları yerine yeni format), `CLAUDE.md` (Kayıt satırı, depoda olmayan paketlerden Easy Save çıkar), `docs/architecture.md`, `docs/dependencies.md`, spec durum satırı.

- [ ] **Step 1: Uyarlanan kontrolleri çalıştır** → hepsi `PASS` (README'deki komut listesiyle).
- [ ] **Step 2: Belgeleri güncelle.** `git diff --check`; belgelerdeki yerel bağlantılar var olan dosyalara gidiyor; `grep -rn "EasySave\|SavesV3\|ES3" CLAUDE.md docs .claude Assets/Scripts Assets/SharkSave` yalnız "eski kayıtlar okunmaz" notları.
- [ ] **Step 3: Son `/unity-verify`** (Task 4 Step 7 senaryosu + mümkünse player build) ve tüm SharkSave kontrolleri.
- [ ] **Step 4: Checkpoint** — değişiklik özeti kullanıcıya; commit yalnız isterse.
