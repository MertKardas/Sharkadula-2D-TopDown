# SharkSave

Unity için oyundan bağımsız, JSON tabanlı kayıt sistemi. Sahnedeki nesneleri kalıcı kimlikle kaydeder, runtime oluşturulan nesneleri yeniden kurar, kayıt dosyasında tür adı saklamaz.

Bu klasör (`Assets/SharkSave/`) tek başına başka bir projeye kopyalanabilir. Henüz UPM paketi veya asmdef yoktur.

## Kurulum

Gerekli paketler:

- `com.unity.nuget.newtonsoft-json` (3.2.2 ile denendi)
- UniTask (`com.cysharp.unitask`, 2.5.11 ile denendi)

VContainer gerekmez; VContainer ile kullanım aşağıda.

## Hızlı başlangıç

1. Kalıcı bir objeye `SharkSave/Save Manager` (`SharkSaveManager`) ekle. Yoksa ilk erişimde varsayılan ayarlarla oluşturulur ve uyarı loglanır.
2. Her sahneye bir `SharkSave/Save Scene` (`SharkSaveScene`) ekle. `saveId` otomatik dolar; oyundaki bütün sahnelerde benzersiz olmalıdır.
3. Kaydedilecek nesneye `SharkSave/Saveable Entity` (`SaveableEntity`) ve örneğin `SharkSave/Transform Saver` ekle.
4. Kaydet ve yükle:

```csharp
using SharkSave;

var saves = SharkSaveManager.Instance;
Result saved = await saves.SaveAsync();          // aktif sahneyi toplar, doğrular, dosyaya yazar
Result loaded = await saves.LoadAndOpenAsync();  // dosyayı okur, oturumu değiştirir, kayıtlı sahneyi açar
```

Sahne yeniden açılınca her `SaveableEntity` kendi kaydını `Start`'ta geri yükler. `SharkSaveManager.SceneRestored(scene, result)` ilk karenin sonunda sahnenin başlangıcının başarılı olup olmadığını bildirir.

## Kendi bileşenin

En kolay yol alanları `[Save]` ile işaretlemektir. Bileşenin bir arayüz uygulaması gerekmez; aynı GameObject'teki `SaveableEntity` onu bulur:

```csharp
using SharkSave;

public sealed class Chest : MonoBehaviour {
    [Save] private int gold = 100;
    [Save("isOpen")] private bool _opened;      // anahtar verilirse alan adı değişse de eski kayıt okunur
    [Save] public Vector3 LastSeen { get; set; } // get + set olan özellikler de olur

    private void Start() {
        // Kayıtlı değerler Awake'ten sonra, Start'tan önce yazılır. Görsel tepki burada verilir.
        if (_opened) GetComponent<Animator>().Play("Open", -1, 1f);
    }
}
```

- Bileşenin anahtarı sınıf adıdır; her alanın anahtarı alan adı ya da `[Save("ad")]` ile verilen addır.
- Taban sınıflardaki `private` `[Save]` alanlar da toplanır.
- Kayıtta olmayan alan mevcut değerini korur, yani Inspector'daki ya da başlangıçtaki değeri.
- `UnityEngine.Object` referansları (`GameObject`, `Sprite`…) kaydedilemez; kimlik ya da ad sakla.
- Aynı bileşen hem `ISavable` uygulayıp hem `[Save]` kullanamaz. Aynı GameObject'te aynı tipten iki `[Save]` bileşeni de olamaz (ikisinin anahtarı aynı olur); o durumda `SaveableBehaviour` kullan.
- `NetworkVariable<T>` gibi sarmalayıcılarda sarmalayıcının kendisi değil `.Value` değeri kaydedilir. Bu kural `Value` adında okunur/yazılır, `T` tipinde özelliği olan tek parametreli generic sınıflar için geçerlidir; alan `null` olmamalıdır.

Kayıt/yükleme mantığı gerekiyorsa `SaveableBehaviour<TState>`'ten türet:

```csharp
using SharkSave;

public sealed class Chest : SaveableBehaviour<Chest.State> {
    public sealed class State { public bool isOpen; }
    private bool _isOpen;

    protected override State Capture() => new() { isOpen = _isOpen };
    protected override void Restore(State state) => _isOpen = state.isOpen;
}
```

Başka bir taban sınıfın varsa `ISavable`'ı doğrudan uygula:

```csharp
public interface ISavable {
    string SaveKey { get; }   // GameObject içinde benzersiz ve kalıcı; genelde sınıf adı
    Type StateType { get; }
    object CaptureState();
    void RestoreState(object state);
}
```

Kurallar:

- Bir `SaveableEntity` kendi GameObject'indeki bütün `ISavable` bileşenlerini toplar; çocuk objeler kendi entity'lerine aittir. Hiç bileşen olmaması geçerlidir (yalnız silinme/varlık takibi).
- Aynı GameObject'te iki bileşen aynı `SaveKey`'i üretirse sahne başlangıcı başarısız olur. Aynı tipten iki bileşen için `saveKey` alanını doldur.
- Kayıtta anahtarı olmayan bileşen restore edilmez ve varsayılan değeriyle başlar. Kayıtta olup bileşeni kalmamış anahtar bir uyarıyla bir sonraki kayıtta düşer.
- Durum sınıfları sade veri olmalıdır: alanlar/özellikler, listeler, sözlükler, enum'lar ve Unity vektör/renk tipleri. Canlı nesnelerle liste veya eleman paylaşma.
- `SaveKey`'i veya durum sınıfının alan adlarını değiştirmek eski kayıtlardaki o veriyi okunmaz hâle getirir.

## Hazır bileşenler

| Bileşen | Her zaman | Inspector işaretiyle |
| --- | --- | --- |
| `TransformSaver` | position | rotation (varsayılan açık), scale (her zaman `localScale`), uzay (`World`/`Self`) |
| `Rigidbody2DSaver` | linearVelocity, angularVelocity | pose (`rb.position/rotation`), bodyType, simulated |
| `RigidbodySaver` | linearVelocity, angularVelocity | pose (`rb.position/rotation`), isKinematic |
| `AnimatorSaver` | her katmanın durum hash'i ve normalizedTime | parametreler (float/int/bool; varsayılan açık, trigger kaydedilmez), katman ağırlıkları, speed |

- İşaretli alanlar yalnız işaret açıkken yazılır ve okunur; sonradan kapatılan bir işaret eski kayıttaki değeri yok sayar.
- Rigidbody saver'larının pose seçeneği ile `TransformSaver` aynı nesnede birlikte kullanılırsa ikisi de konumu yazar. Birini seç.
- `RigidbodySaver` kinematik gövdeye hız yazmaz.
- `AnimatorSaver` restore'da parametreleri kurar, her katman için `Play(hash, layer, normalizedTime)` ve ardından `Update(0)` çağırır. Kapalı veya controller'sız animator'da sessizce atlar.

## Dinamik nesneler

Runtime oluşturulan ve kayıttan geri gelmesi gereken nesneler `SharkSaveScene.Spawn` ile oluşturulur:

```csharp
var scene = SharkSaveScene.For(gameObject.scene);
SaveableEntity coin = scene.Spawn("coin", position, Quaternion.identity);
```

- Prefab'lar `SavePrefabRegistry` (`Create > SharkSave > Prefab Registry`) asset'inde `id → prefab` olarak tutulur ve `SharkSaveScene.prefabRegistry` alanına atanır. Kodla `scene.PrefabProvider` ile değiştirilebilir.
- Oluşturma `IObjectInstantiator` üzerinden yapılır; varsayılanı `Object.Instantiate` + sahneye taşıma. Havuz veya DI için `scene.Instantiator`'ı değiştir.
- Kayıttan yüklemede `SharkSaveScene` kendi listesindeki nesneleri `Awake`'te, entity'lerin `Start`'ından önce oluşturur.

## Silme

Kalıcı silme yalnız `entity.MarkRemoved()` ile bildirilir. `SetActive(false)`, `OnDisable` ve `OnDestroy` silme sayılmaz.

- Sahne nesnesi: kaydında `removed` işareti kalır; sahne yeniden açılınca kapalı başlar.
- Dinamik nesne: bir sonraki başarılı kayıtta kaydı ve sahne listesindeki yeri tamamen çıkar.
- `MarkRemoved` çağrılmadan yok edilen dinamik nesne bir sonraki kaydı başarısız kılar.

## Global entity

`SaveableEntity.isGlobal` işaretli nesne (ör. oyuncu) aynı kimlikle birden fazla sahnede bulunabilir ve kaydı sahneler arasında paylaşılır. Global nesne silinemez ve dinamik olamaz. Bir kimlik hem global hem global olmayan olarak kullanılamaz.

## Multiplayer (host kaydı)

Dünyayı yalnızca **yetkili** taraf kaydeder ve yükler: tek oyunculuda oyunun kendisi, multiplayer'da host. Varsayılan `IsAuthority` her zaman `true` döner.

- Yetkili olmayan tarafta `Collect`, `SaveAsync` ve `LoadAsync` `Result.Fail` döner; `SharkSaveScene.Spawn` ve `MarkRemoved` `InvalidOperationException` fırlatır. Entity'ler kayıttan değer almaz, `SharkSaveScene` kayıtlı dinamik nesneleri oluşturmaz, sahne başlangıcı kimlik denetimi yapmaz (ağdan gelen aynı prefab kopyaları aynı kimliği taşıyabilir).
- Host kayıtlı değerleri nesnelere yazar; client'ların görmesi gereken durum `NetworkVariable` olmalıdır (`[Save] NetworkVariable<int> health` `.Value` üzerinden kaydedilir). Sıradan `[Save]` alanı yalnızca host'ta doğru olur.
- Oyuncu başına kayıt (her oyuncunun envanteri ayrı) yoktur; global entity tek kimliktir.

### Netcode for GameObjects köprüsü

`Netcode/NetworkSaveBridge.cs` SharkSave'i NGO'ya bağlar. NGO'suz projelerde derlenmez; kullanmak için NGO paketini kurup **Project Settings > Player > Scripting Define Symbols**'a `SHARKSAVE_NETCODE` ekle (her hedef platform için).

```csharp
NetworkSaveBridge.UseServerAuthority(SharkSaveManager.Instance); // çevrimdışı ve host yetkili, client değil
```

Kayıtlı her ağ nesnesinde `NetworkObject` + `SaveableEntity` + `NetworkSaveBridge` birlikte durur. Kimlik `SaveableEntity.UniqueId`'dir; `NetworkObjectId` oturumlar arasında değiştiği için kullanılmaz. Köprü:

- Host'ta SharkSave'in oluşturduğu dinamik nesneyi (`Spawn` veya kayıttan geri gelen) `Start`'ta `NetworkObject.Spawn()` ile ağa açar. Restore daha önce çalıştığı için `NetworkVariable` değerleri spawn verisiyle gider. Client'larda nesneyi NGO oluşturur.
- Host'ta `MarkRemoved` çağrılınca nesneyi despawn eder: dinamik nesne client'larda yok edilir, sahne nesnesi kapalı kalır.

Koşullar ve sınırlar:

- Host'u oyun sahnesi açılmadan başlat ve sahneyi `NetworkManager.SceneManager.LoadScene` ile aç. Sahne açıldıktan sonra başlatılan host, kayıttan silinmiş sahne nesnelerini ve önceden oluşmuş dinamik nesneleri client'lara doğru yansıtmayabilir.
- Dinamik prefab'lar hem `SavePrefabRegistry`'de hem NGO `NetworkPrefabs` listesinde olmalı.
- Köprü NGO 2.14.0 ile derlendi; host/client oturumunda denenmedi.

## SharkSaveManager API

| Üye | Davranış |
| --- | --- |
| `Collect()` | Aktif sahneyi bellekteki oturuma toplar; diske yazmaz |
| `SaveAsync(slot = null)` | Toplar, doğrular, yazar; yalnız başarıda oturumu değiştirir. `Saved` olayı |
| `LoadAsync(slot = null)` | Okur, doğrular, oturumu değiştirir; sahne açmaz. `Loaded` olayı |
| `LoadAndOpenAsync(slot = null)` | `LoadAsync` + `ResumeScene`'i açar |
| `CollectForSceneChange()` / `ChangeSceneAsync(scene)` | Sahne geçişi öncesi toplama; yeni sahnede `RestoreReason == SceneTransition` |
| `NewGame()` | Oturumu temizler |
| `DeleteAsync(slot)` / `ListAsync()` | Slot silme; okunabilir slotların metadata listesi (yeniden eskiye) |
| `RestoreReason` | `None`, `LoadedGame`, `SceneTransition`; restore sırasında okunur, sahne başlayınca `None` olur |
| `Storage` / `Validator` / `SceneExists` | Değiştirilebilir depolama, ek doğrulayıcı ve sahne varlık kontrolü |
| `IsAuthority` | Kaydetme/yükleme/geri yükleme yetkisi; varsayılan `() => true` (bkz. Multiplayer) |
| `IsBusy`, `HasSession`, `ResumeScene`, `Current` | Durum bilgisi |

Kaydetme, yükleme veya bu yöneticinin başlattığı sahne geçişi sürerken; ya da aktif sahne başlangıcını tamamlamamışken `Collect`, `SaveAsync`, `LoadAsync` ve `NewGame` `Result.Fail` döner ve oturumu değiştirmez.

## Dosya formatı

Varsayılan konum `Application.persistentDataPath/SaveData/<slot>.json`; slot `quickSave`. Klasör adı, varsayılan slot, görünen ad ve okunabilir JSON `SharkSaveManager` Inspector ayarlarıdır.

```json
{
  "formatVersion": 3,
  "metadata": { "slot": "quickSave", "displayName": "Quick Save", "gameVersion": "0.1", "savedAtUtc": "2026-11-30T12:00:00Z" },
  "data": {
    "resumeScene": "Level01",
    "objects": {
      "player": { "global": true, "components": { "PlayerController": { "health": 80 } } },
      "chest-guid": { "removed": true },
      "coin-guid": { "prefabId": "coin", "spawnPosition": { "x": 1, "y": 2, "z": 0 }, "components": { "TransformSaver": { "position": { "x": 1, "y": 2, "z": 0 } } } },
      "scene-guid": { "components": { "SharkSaveScene": { "dynamicIds": ["coin-guid"] } } }
    }
  }
}
```

- Yazım önce `<slot>.json.tmp`'ye yapılır, sonra eski dosyanın yerine konur; yarım kalan yazım eski kaydı bozmaz. Listeleme `.tmp` ve başka uzantıları yok sayar.
- Bozuk JSON, farklı format sürümü veya adı dosya adıyla uyuşmayan slot listelemede uyarıyla atlanır; o slotun yüklenmesi başarısız olur.
- JSON'da tür adı yoktur (`TypeNameHandling.None`). Bileşen verisi yüklemede bileşenin `StateType`'ına çevrilir.

## Doğrulama

Her kayıt ve yüklemede yapısal kurallar çalışır: kayıtlı sahne yüklenebilir olmalı; boş kimlik olmaz; silinmiş kayıtta bileşen, prefab veya global işareti olmaz; global kayıt dinamik olmaz; her dinamik nesne tam olarak bir sahneye aittir ve kaydı vardır. Oyuna özgü kurallar için `ISaveValidator` uygula ve `SharkSaveManager.Validator`'a ata.

Editor'de `Tools > SharkSave > Validate Build Scene IDs` build sahnelerindeki kimlikleri denetler; aynı kontrol build öncesinde de çalışır. Prefab asset'leri kimlik taşımaz; sahneye sürüklenen, çoğaltılan (Ctrl+D) veya yapıştırılan nesne, kimliği boşsa ya da açık sahnelerde kullanılıyorsa editörde kendiliğinden yeni kimlik alır (global entity hariç). Başka sahneden kopyalama gibi açık olmayan sahnelerle çakışmaları build kontrolü yakalar; `Tools > SharkSave > Fix Duplicate Scene IDs` açık sahnelerdeki kalan çakışmaları düzeltir.

## VContainer ile kullanım

```csharp
public sealed class AppScope : LifetimeScope {
    [SerializeField] private SharkSaveManager saveManager;
    protected override void Configure(IContainerBuilder builder) {
        builder.RegisterComponent(saveManager);
        builder.RegisterBuildCallback(c => saveManager.Validator = new MyGameValidator());
    }
}

[DefaultExecutionOrder(-5000)]   // SharkSaveScene'den (-4500) önce
public sealed class SceneScope : LifetimeScope {
    protected override void Configure(IContainerBuilder builder) {
        builder.RegisterBuildCallback(c => GetComponent<SharkSaveScene>().Instantiator = new ResolverInstantiator(c));
    }
}

sealed class ResolverInstantiator : IObjectInstantiator {
    private readonly IObjectResolver _resolver;
    public ResolverInstantiator(IObjectResolver resolver) { _resolver = resolver; }
    public GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene) {
        var obj = _resolver.Instantiate(prefab, position, rotation, null);
        if (obj.scene != scene) SceneManager.MoveGameObjectToScene(obj, scene);
        return obj;
    }
}
```

## Sınırlar

- Masaüstünde denendi; mobil desteklenmesi beklenir. WebGL'de dosya yazımı denenmedi; gerekirse `PlayerPrefs` gibi ayrı bir `ISaveStorage` tak.
- Dosya işlemleri ana thread'de senkron yapılır; API `UniTask` döner.
- `Dictionary<string, object>` gibi tipsiz alanlar tür adı olmadan saklandığı için `long`, `double`, `string` veya `JObject` olarak geri gelir.
- Tek aktif oynanış sahnesi desteklenir; additive çok sahneli oynanış, yerinde geri sarma, şifreleme, sıkıştırma ve bulut kaydı yoktur.
- Eski sürüm kayıtları dönüştürülmez; format sürümü farklı dosya okunmaz.
