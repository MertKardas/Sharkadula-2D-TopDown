# SharkSave: taşınabilir kayıt sistemi (Newtonsoft JSON)

Tarih: 30 Kasım 2026. Durum: uygulandı ([plan](../plans/2026-11-30-sharksave.md)); kod `Assets/SharkSave/` ve `Assets/Scripts/Systems/SaveSystem/` altında.

Sistemin adı **SharkSave** (kullanıcı kararı); paket kimliği ileride `com.mertkardas.sharksave`. Bu belge [ID tabanlı kayıt tasarımının](2026-11-15-id-based-save-design.md) davranış garantilerini koruyarak sistemi oyundan bağımsız hâle getirir ve Easy Save'i Newtonsoft JSON ile değiştirir.

## Amaç ve neden

Kayıt sistemi şimdilik bu projede kalacak; sonra yayınlanıp başka projelerde kullanılacak. Bu yüzden:

- Sistemin taşınabilir kısmı Sharkadula tiplerine, VContainer'a ve Easy Save'e bağlı olmamalı.
- Kullanıcı sistemi tek merkezi script'ten (`SharkSaveManager`) yönetebilmeli.
- Sahnedeki bir parça (`SharkSaveScene`) dinamik (runtime oluşturulan) nesneleri yükleyip yeniden oluşturmalı.
- Bir nesne birden fazla `ISavable` taşıyabilmeli; nesnenin kaydı bileşen anahtarı → veri sözlüğü olmalı.
- Temel Unity bileşenleri (Transform, Rigidbody/Rigidbody2D, Animator) Inspector işaretleriyle seçilerek kaydedilebilmeli.
- İsteyen kullanıcı için türetilebilir bir base class olmalı.

Kullanıcı VContainer'ı kendi projelerinde kullanacak, ama sistem VContainer olmadan da çalışmalı. UniTask bağımlılığı kalır.

## Hedefler

1. Taşınabilir klasör yalnızca Unity, UniTask ve Newtonsoft'a bağlı.
2. Easy Save kodu projeden tamamen çıkar; proje Easy Save asset'i olmadan derlenir.
3. Mevcut oyun davranışı korunur: F5 hızlı kayıt, devam/restart, bölüm geçişinde belleğe toplama, `MarkRemoved` silme anlamı, dinamik eşya yeniden oluşturma, oyuncunun sahneler arası taşınması.
4. Yeni kullanıcı için kısa bir başlangıç rehberi (README) ile sahneye `SharkSaveManager` + `SharkSaveScene` koyup bir nesneye `SaveableEntity` + `TransformSaver` ekleyerek kayıt çalışır.

## Hedef dışı (bu sürümde yok)

- UPM paketi, `package.json`, asmdef, Asset Store yerleşimi. Paketleme sonra kullanıcıyla birlikte yapılacak.
- Şifreleme, sıkıştırma, bulut kaydı, kayıt slotu UI'ı (API slot destekler; oyun yine tek hızlı kayıt kullanır).
- Additive çok sahneli oynanış, yerinde rollback, yedek/otomatik kayıt döngüsü.
- Alan işaretleme (`[SaveField]` gibi reflection ile otomatik alan kaydı). Base class ve hazır bileşenler yeterli; ileride eklenebilir.
- Eski kayıtları dönüştürme. `SavesV3/*.es3`, `SavesV2`, `Saves` dosyaları okunmaz, silinmez, üzerine yazılmaz.

## Kaçınılacaklar (çalışsa bile başarısızlık sayılır)

- Taşınabilir klasörde `using VContainer`, Sharkadula oyun tipi (`ItemCatalog`, `GameService`, `PlayerSaveData`…) veya `sharkadula.player` sabiti.
- JSON'da tür adı saklamak (`TypeNameHandling` her zaman `None`). Tür adı güvenlik riski ve yeniden adlandırmada kırılma demek.
- Başarısız doğrulama/yazımın bellekteki oturumu değiştirmesi (mevcut garanti).
- Testlerin gerçek `Application.persistentDataPath` kayıtlarına yazması.

## Kısıtlar

- Unity 6000.5.9f1, URP 2D. Newtonsoft şu an yalnız dolaylı bağımlılık (`com.unity.nuget.newtonsoft-json` 3.2.2); `Packages/manifest.json`'a açıkça eklenir.
- Projede asmdef yok; taşınabilir kod `Assembly-CSharp`'ta kalır. Bağımsızlık bir kontrol script'iyle korunur (aşağıda).
- `SaveableEntity` sahnelerde ve prefab'larda serileştirilmiş durumda. Script GUID'i ve `uniqueId` alan adı korunmalı ki mevcut sahne kimlikleri kaybolmasın.
- Fizik `FixedUpdate`'te; pause'da `Time.timeScale = 0` kullanılıyor.

## Yaklaşımlar

| Yaklaşım | Artı | Eksi |
| --- | --- | --- |
| Ayrı UPM paketi (`Packages/com.…`) + asmdef | Bağımsızlığı derleyici korur, yayına hazır | İlk kurulum işi; kullanıcı "şu an gerek yok" dedi |
| `Assets/SaveSystem` + asmdef | Asset Store yerleşimi | Git ile paylaşım zahmetli, aynı kurulum işi |
| **Proje içinde ayrı `Assets/SharkSave/` klasörü, asmdef'siz (seçilen)** | En az yapı değişikliği, paketleme sonra kolay | Bağımlılık sızıntısını derleyici yakalamaz → kontrol script'i |

Kullanıcı paketlemeyi sonraya bıraktı. Taşınabilir kod tek bir klasörde toplanır ki sonra klasör olarak taşınabilsin.

## Klasör yapısı

```
Assets/SharkSave/                      taşınabilir (ileride paket olarak taşınacak klasör)
  Runtime/        veri modeli, serializer, storage, SharkSaveManager, SharkSaveScene, SaveableEntity, ISavable, base class
  Runtime/Savers/ TransformSaver, Rigidbody2DSaver, RigidbodySaver, AnimatorSaver
  Editor/         SaveableEntity inspector'ı, kimlik doğrulama/düzeltme menüleri, build öncesi kontrol
  README.md       kullanıcı rehberi
Assets/Scripts/Systems/SaveSystem/     yalnız Sharkadula'ya özel: VContainer kaydı, GameService köprüsü, ItemCatalog prefab sağlayıcısı, oyun doğrulayıcısı
  README.md       Sharkadula notları (SharkSave rehberine bağlantı)
```

Adlandırma:
- Namespace `SharkSave` (oyun kodu `using SharkSave;` ekler).
- Kullanıcının sahneye koyduğu iki merkezi bileşen marka adını taşır: `SharkSaveManager`, `SharkSaveScene`. Böylece kullanıcının kendi `SaveManager`'ı ile karışmaz.
- Diğer tipler açıklayıcı adlarını korur (`SaveableEntity`, `ISavable`, `SaveableBehaviour<T>`, `TransformSaver`…); Add Component menüsünde `SharkSave/…` altında, araç menüsü `Tools > SharkSave > …`.
- Mevcut dosyalar taşınırken `.meta` birlikte gider (GUID korunur; `SaveableEntity` sahne referansları bozulmaz). `Assets/Editor/SaveableEntityEditor.cs` `Assets/SharkSave/Editor/` altına taşınır.

## Veri modeli ve dosya formatı

Format sürümü 3. Varsayılan konum `Application.persistentDataPath/SaveData/<slot>.json` (klasör adı `SharkSaveManager` ayarı). Tek dosya:

```json
{
  "formatVersion": 3,
  "metadata": { "slot": "quickSave", "displayName": "Quick Save", "savedAtUtc": "2026-11-30T12:00:00Z", "gameVersion": "0.1" },
  "data": {
    "resumeScene": "Episode01",
    "objects": {
      "sharkadula.player": { "global": true, "components": { "PlayerController": { "health": 80 } } },
      "chest-guid": { "removed": true },
      "drop-guid": { "prefabId": "potion", "spawnPosition": {"x":1,"y":2,"z":0}, "components": { "DropObject": {}, "TransformSaver": {} } },
      "scene-guid": { "components": { "SharkSaveScene": { "dynamicIds": ["drop-guid"] } } }
    }
  }
}
```

- `objects` tek tablo kalır: `UniqueId → EntityRecord`.
- `EntityRecord`: `removed`, `global`, `prefabId`, `spawnPosition`, `spawnRotation`, `components: Dictionary<string, JToken>`.
- Bileşen verisi `JToken` olarak tutulur; yüklemede ilgili bileşenin `StateType`'ına `ToObject` ile çevrilir. Böylece kök tip listesine ve tür adına gerek kalmaz.
- `SharkSaveScene`'in dinamik üyelik listesi kendi ID'sinin kaydında `components["SharkSaveScene"]` olarak durur (ayrı sözlük yok).
- Serializer ayarları: `TypeNameHandling.None`, `MaxDepth` sınırı, Unity tipleri için converter'lar (`Vector2/3/4`, `Vector2Int/3Int`, `Quaternion`, `Color`). Newtonsoft'un Unity tiplerindeki döngüsel property sorununu converter'lar önler.
- Oyuncunun `StateData.customData` (`Dictionary<string, object>`) şu an hiç doldurulmuyor; tür adı olmadan da boş sözlük olarak dönüyor. Doldurulursa değerler `long/double/JObject` olarak döner. Bu sınır README'de yazılır.

## Taşınabilir API

### `ISavable` ve base class

```csharp
public interface ISavable {
    string SaveKey { get; }        // nesne içinde benzersiz, kalıcı anahtar
    Type StateType { get; }
    object CaptureState();
    void RestoreState(object state);
}

public abstract class SaveableBehaviour<TState> : MonoBehaviour, ISavable {
    [SerializeField] string saveKey;                     // boşsa GetType().Name
    protected abstract TState Capture();
    protected abstract void Restore(TState state);
}
```

- Bir `SaveableEntity`, kendi GameObject'indeki tüm `ISavable` bileşenlerini toplar (çocuklar kendi entity'sine aittir). Hiç `ISavable` olmaması geçerlidir (yalnızca silinme/varlık takibi).
- Aynı GameObject'te iki bileşen aynı anahtarı üretirse başlangıç hatası. Aynı tipten iki bileşen için kullanıcı `saveKey` doldurur.
- Restore sırası: bileşenlerin GameObject'teki sırası. Kayıtta anahtarı olmayan bileşen restore edilmez (prefab'a sonradan eklenen bileşen varsayılan değerle başlar). Kayıtta olup bileşeni olmayan anahtar bir sonraki capture'da düşer ve bir uyarı loglanır.
- Mevcut oyun sınıfları (`PlayerController`, `EnemyController`, `DropObject`, `Chest`, `Door`, `Trap`) `ISavable`'ı uygulamaya devam eder; yalnız `SaveKey` eklenir (anahtar = sınıf adı). Base class'a geçirmek zorunlu değil.

### `SaveableEntity`

- `uniqueId` (serileştirilmiş alan adı aynı), `IsGlobal` (Inspector işareti), `PrefabId`, `IsDynamic`, `IsRemoved`, `MarkRemoved()`, `SetUniqueId`, `InitializeDynamic`, `GenerateNewId`.
- Bağlamı enjeksiyonla değil, `SharkSaveScene.For(gameObject.scene)` ile bulur. VContainer `[Inject]` metodu kalkar.
- Başlangıç davranışı aynı: kayıt silinmişse kapanır; varsa her bileşenin verisi bir kez restore edilir; hata `StartupError` olur ve sahne başlangıcı başarısız sayılır.
- Global entity: aynı ID birden fazla sahnede bulunabilir, `MarkRemoved` reddedilir, dinamik olamaz. Oyuncu bunu kullanır; `sharkadula.player` ID'si oyuncu prefab'ında kalır.

### `SharkSaveScene` (sahne başına bir tane)

`SceneSaveContext` + `DynamicObjectSpawner`'ın yerine geçen MonoBehaviour.

- Serileştirilmiş `saveId` (mevcut `SceneLifetimeScope.spawnerSaveId` değeri buraya taşınır; mevcut kayıt zaten okunmayacağı için yalnız benzersizlik önemli).
- Prefab kaynağı: `IPrefabProvider { GameObject GetPrefab(string prefabId); }`. Varsayılan: `SavePrefabRegistry` ScriptableObject (prefabId → prefab listesi), Inspector'dan atanır. Kod ile `SharkSaveScene.PrefabProvider` değiştirilebilir.
- Oluşturma kancası: `IObjectInstantiator { GameObject Instantiate(GameObject prefab, Vector3 pos, Quaternion rot, Scene scene); }`. Varsayılan `Object.Instantiate` + sahneye taşıma. VContainer kullanan bunu kendi resolver'ıyla değiştirir.
- `Spawn(prefabId, position, rotation)`: runtime üretim girişi, yeni GUID verir, takibe alır, entity'yi döner.
- Kayıttan yükleme: `Awake`'te (erken execution order) üyelik listesindeki dinamik nesneleri, entity'lerin `Start`'ından önce oluşturur.
- Toplama, silinme defteri, takip, üyelik ve başlangıç doğrulaması mevcut `SceneSaveContext`/`DynamicObjectSpawner` kurallarıyla aynı.
- İlk karenin sonunda (UniTask `LastPostLateUpdate`) başlangıcı doğrular ve `SharkSaveManager.SceneRestored(scene, Result)` olayını tetikler.

### `SharkSaveManager` (merkezi script)

MonoBehaviour; sahnede ya da kalıcı bir objede durur. `SharkSaveManager.Instance` statik erişimi vardır (ilk kaydolan; ikinci örnek kendini yok eder, "DontDestroyOnLoad" Inspector işareti). VContainer kullanan bunu container'a component olarak kaydeder.

- Ayarlar: klasör adı, varsayılan slot, okunabilir JSON (pretty print), oyun sürümü kaynağı (`Application.version`).
- Değiştirilebilir parçalar (kodla atanır, varsayılanı vardır): `ISaveStorage` (varsayılan dosya), `ISaveValidator` (varsayılan yok).
- API:
  - `Result Collect()`: açık `SharkSaveScene`'i belleğe toplar, diske yazmaz.
  - `UniTask<Result> SaveAsync(string slot = null)`: toplar, aday veriyi doğrular, yazar; başarıda oturumu değiştirir. `Saved` olayı.
  - `UniTask<Result> LoadAsync(string slot = null)`: okur, doğrular, oturumu değiştirir; sahneyi açmaz. `ResumeScene` döner.
  - `UniTask<Result> LoadAndOpenAsync(string slot = null)`: `LoadAsync` + `SceneManager.LoadSceneAsync(ResumeScene)`. Kolay kullanım için.
  - `Result CollectForSceneChange()` / `BeginSceneChange()`: geçiş amacını işaretler (oyuncu girişte başlar). `ChangeSceneAsync(sceneName)` kolay yol olarak bunu ve sahne yüklemeyi birleştirir.
  - `NewGame()` (oturumu temizler), `UniTask<Result> DeleteAsync(slot)`, `UniTask<Result<IReadOnlyList<SaveMetadata>>> ListAsync()`.
  - `RestoreReason` (`None`, `LoadedGame`, `SceneTransition`): bileşenler restore sırasında okur. Oyuncu adaptörü `RestorePlayerAtEntrance` yerine bunu kullanır.
  - `ResumeScene`, `HasSession`, olaylar: `Saved(Result)`, `Loaded(Result)`, `SceneRestored(Scene, Result)`.
- Yükleme/kaydetme sürerken ikinci istek reddedilir (mevcut kilit).

### Depolama ve doğrulama

- `ISaveStorage` string ile çalışır: `WriteAsync(slot, json)`, `ReadAsync(slot)`, `DeleteAsync(slot)`, `ListSlotsAsync()`. Serileştirme `SharkSaveManager`/serializer'da; böylece şifreleme gibi kancalar storage'ı sarmalayarak eklenebilir.
- Varsayılan `FileSaveStorage`: slot adı doğrulaması (mevcut kurallar), `SaveDirectoryAccess` kontrolü, `<slot>.json.tmp`'ye yazıp eski dosyanın yerine koyma (`File.Replace`, dosya yoksa `File.Move`). Dosya I/O'su ana thread'de senkron yapılır, API yine `UniTask` döner (benim kararım: kayıtlar küçük, thread pool WebGL'de yok ve eşzamanlılık riski doğurur; gerekirse ileride storage değiştirilerek eklenir).
- Platform: masaüstü ve mobil desteklenir. WebGL'de dosya yazımı denenmemiştir; README'de sınır olarak yazılır, gerekirse ayrı bir `ISaveStorage` (ör. `PlayerPrefs`) takılır.
- Kilit: kaydetme/yükleme/sahne geçişi sürerken `Collect`, `SaveAsync`, `LoadAsync`, `NewGame` ve geçiş istekleri `Result.Fail` ile reddedilir (benim kararım; senkron I/O ile pencere zaten çok kısa).
- Çekirdek yapısal doğrulama (her zaman): format sürümü, metadata, boş/tekrarlı ID, silinmiş kayıtta bileşen/prefab olmaması, global kaydın silinmemesi, dinamik kaydın tek sahne tarafından sahiplenilmesi, prefab ID'lerinin dolu olması, `resumeScene`'in build'de yüklenebilir olması.
- `ISaveValidator.Validate(SaveData)`: oyunun ek kontrolleri. Sharkadula'da mevcut `WorldSaveValidator`'ın değer kontrolleri (oyuncu canı/eşya katalogu/sonlu sayılar, durum makinesi tipleri, dinamik prefab'ın katalogda olması) bileşen `JToken`'larını kendi tiplerine çevirerek burada kalır.

## Sharkadula entegrasyonu (`Assets/Scripts/Systems/SaveSystem/`)

- `AppLifetimeScope`: `EasySaveStorage`, `GameSaveService`, `WorldSaveValidator` kayıtları kalkar. `SharkSaveManager` aynı GameObject'te component olur, `RegisterComponent` ile kaydedilir, `SharkadulaSaveValidator` atanır. Klasör `SaveData`.
- `SceneLifetimeScope`: `SharkSaveScene` aynı GameObject'te. `VContainerInstantiator` (`IObjectResolver.Instantiate`, mevcut "Awake öncesi enjeksiyon" davranışı) ve `ItemCatalogPrefabProvider` atanır. `spawnerSaveId` alanı `SharkSaveScene`'e taşınır.
- `GameService`: `GameSaveService` yerine `SharkSaveManager` kullanır. `BeginScene`/`CompleteScene` çağrıları sahne scope'undaki küçük bir köprü entry point'ten gelir (`BeginScene` başlangıçta, `CompleteScene` `SceneRestored` olayında). F5 (`SaveAsync`), devam/restart (`LoadAsync` + sahne), bölüm geçişi (`CollectForSceneChange`) aynı akışta kalır.
- `ItemDynamicObjectFactory` kalkar; `DropObject.Initialize` runtime oluşturmada çağıran tarafta (`SharkSaveScene.Spawn` sonrası) yapılır, yüklemede `DropObject` kendi restore'u ile kurulur.
- `PlayerSaveAdapter`: `SceneSaveContext.RestorePlayerAtEntrance` yerine `SharkSaveManager.RestoreReason == SceneTransition`.
- UI (`GameSaveTextUI`, `DeathMenuUI`, `UIManager`) yeni olaylara/metotlara bağlanır.
- Silinecek: `EasySaveStorage`, `ES3UserType_StateData`, `GameSaveService`, `SceneSaveContext`, `DynamicObjectSpawner`, `IDynamicObjectFactory`, `SpawnerSaveData`, eski `Core/*` modelleri, `WorldSaveValidator` (Sharkadula doğrulayıcısına taşınır), `Legacy/` klasörünün tamamı (`SaveService`, `SaveSystemSettings`; kullanıcı onayıyla) ve `DIRegressionChecks`/`SaveReviewRegressionChecks` içindeki Legacy'ye bağlı kontroller. Her silmeden önce GUID/sahne/prefab referansları `/unity-guid-refs` ile kontrol edilir. Easy Save asset klasörünü kullanıcı kendi makinesinden kaldırır (depoda değil).

## Hazır Unity bileşenleri (`Runtime/Savers/`)

Hepsi `SaveableBehaviour<T>`'dan türer; Inspector işaretleriyle neyin kaydedileceği seçilir.

| Bileşen | Her zaman | İşaretle |
| --- | --- | --- |
| `TransformSaver` | position | rotation, scale, uzay (Local/World) |
| `Rigidbody2DSaver` | linearVelocity, angularVelocity | position/rotation (rb üzerinden), bodyType, simulated |
| `RigidbodySaver` | linearVelocity, angularVelocity | position/rotation, isKinematic |
| `AnimatorSaver` | her katman için durum hash'i + normalizedTime | parametreler (float/int/bool; trigger kaydedilmez), katman ağırlıkları, `speed` |

- Rigidbody saver'ları position/rotation'ı rigidbody üzerinden yazar; `TransformSaver` ile birlikte kullanılırsa sırayla ikisi de aynı değeri yazar (çakışma yok, README'de "birini seçin" önerisi).
- `AnimatorSaver` restore'da `Animator.Play(hash, layer, normalizedTime)` ve ardından `Update(0)` kullanır; kapalı/controller'sız animator'da sessizce atlar.
- Mevcut `Trap`'in kendi animasyon zamanı kaydı olduğu gibi kalır; oyun bileşenlerini hazır saver'lara geçirmek bu işin kapsamında değil.

## Editor araçları

`Assets/SharkSave/Editor/` altında, oyuna bağımsız: `SaveableEntity` inspector'ı, `Tools > SharkSave > Validate Build Scene IDs` (global entity'ler tekrar edebilir), `Fix Duplicate Scene IDs`, build öncesi kontrol. Mevcut davranış korunur; yalnız `sharkadula.player` istisnası "global" işaretine döner.

## Doğrulama

- `AgentScripts/` altında yeni/uyarlanmış kontroller (geçici dizin, gerçek kayıtlar değil):
  - JSON round-trip: Unity tipleri, sözlük, eksik/fazla bileşen anahtarı, bozuk JSON, yanlış format sürümü.
  - Çoklu `ISavable`, anahtar çakışması, base class.
  - `TransformSaver`, `Rigidbody2DSaver`, `AnimatorSaver` capture → restore eşitliği.
  - Dinamik nesne: spawn → kaydet → sahneyi yeniden aç → aynı ID/durum; `MarkRemoved` dinamik/sahne nesnesi.
  - Başarısız doğrulama/yazımın oturumu değiştirmemesi; atomik yazımda eski dosyanın korunması.
  - Bağımsızlık kontrolü: `Assets/SharkSave/` altında `VContainer`, `ES3` ve Sharkadula oyun tipi adları geçmiyor.
- Eski kontrollerden Easy Save'e bağlı olanlar yeni API'ye uyarlanır ya da kaldırılır; hangilerinin kaldırıldığı README'de yazılır.
- `/unity-verify`: derleme, Console, Episode01 Play Mode: F5 → ana menü → devam; bölüm geçişi; eşya düşürme/toplama; sandık/kapı.

## Belgeler

`Assets/SharkSave/README.md`: kullanım rehberi (kurulum, hızlı başlangıç, `ISavable`/base class, hazır saver'lar, dinamik nesneler, VContainer ile kullanım, sınırlar). `Assets/Scripts/Systems/SaveSystem/README.md`: Sharkadula notları. Ayrıca `.claude/rules/save-system.md`, `CLAUDE.md` (Kayıt satırı), `docs/architecture.md`, `docs/dependencies.md` (Easy Save çıktı, Newtonsoft açık bağımlılık) güncellenir.

## Builder'a kalanlar

- Execution order değerleri, converter ayrıntıları, `ListAsync` sonuç tipinin tam şekli.
- `SharkSaveManager`'ın hangi sahnede/prefab'da durduğu (Sharkadula'da `AppLifetimeScope` objesi).
- AgentScripts kontrollerinin dosya bölünmesi.
