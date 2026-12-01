# UI regresyon kontrolleri

## SharkSave kayıt sistemi — 30 Kasım 2026

Kayıt sistemi [SharkSave](../Assets/SharkSave/README.md)'e taşındı. Eski Easy Save/ID
kayıt kontrolleri (`SaveRegressionChecks`, `IdSaveRegressionChecks`, `IdSaveSceneFixture`,
`SaveArchitectureChecks`, `SaveReviewRegressionChecks`) silindi; kapsamları aşağıdaki
kontrollere geçti. Bütün kayıt kontrolleri `<proje>/Temp/SharkSaveChecks/<kimlik>`
altına yazar ve kendi klasörünü siler; `Application.persistentDataPath` kullanılmaz.

`unity command script run --file AgentScripts/<Dosya>.cs --entry <Sınıf.Metot>`:

| Dosya / entry | Ön koşul / kontrol |
| --- | --- |
| `SharkSaveChecks.JsonRoundTrip` | Play Mode dışında; Unity vektör/renk tipleri, kayıt işaretleri ve bileşen token'ları |
| `SharkSaveChecks.DictionaryKeysPreserved` | Entity ID ve bileşen anahtarları camelCase'e çevrilmez |
| `SharkSaveChecks.ListsAreReplaced` | Yapıcıda dolu liste yüklemede çoğalmaz |
| `SharkSaveChecks.RejectsTypeNames` | JSON'da `$type` yazılmaz, okunursa tip seçmez |
| `SharkSaveChecks.RejectsBadFiles` | Yanlış sürüm, eksik metadata/data, bozuk JSON başarısız |
| `SharkSaveChecks.StorageRoundTrip` / `UnsafeSlots` / `CorruptFilesSkipped` | `FileSaveStorage` yazma/değiştirme/okuma/listeleme/silme, güvensiz slot adları, `.tmp` ve yabancı dosyalar |
| `SharkSaveChecks.StructuralValidation` / `FailedCommitKeepsSession` | Yapısal kurallar; başarısız doğrulama/yazımın oturumu değiştirmemesi |
| `SharkSaveChecks.BuildSceneIds` | Play Mode dışında; build sahnesi kimlikleri ve global/global olmayan kuralları |
| `SharkSaveChecks.Independence` | `Assets/SharkSave` altında oyun/VContainer/Easy Save adı yok |
| `SharkSaveSceneChecks.*` | Play Mode (herhangi bir sahne); runtime geçici sahneler: `MultiSavableRoundTrip`, `DuplicateKeyFailsStartup`, `MissingAndExtraKeys`, `DynamicRoundTrip`, `StaticRemoval`, `GlobalEntity`, `BusyRejects`, `TransitionReason`, `FailedValidationKeepsSession`, `ListSkipsCorruptSlots`, `TransformSaverRoundTrip`, `Rigidbody2DRoundTrip`, `RigidbodyRoundTrip`, `AnimatorRoundTrip`, `SaversInScene`, `AttributeRoundTrip` (`[Save]` alan/özellik/anahtar/taban sınıf/`Value` sarmalayıcı, Start'tan önce restore), `AttributeRules` (karışık `ISavable`+`[Save]`, Unity nesnesi, entity'siz bileşen), `NonAuthority` (yetkisiz taraf kaydedemez/yükleyemez/restore etmez, `Spawn`/`MarkRemoved` reddedilir) |
| `SharkSaveGameFlowCheck.Run` | Play Mode; yeni oyun → oyuncu/envanter değişimi, sandık, anahtar toplama → kayıt → ana menü → devam ve restart aynı durumu verir; Episode(01)'de bırakır |
| `SharkSaveMigration.Run` | Tek seferlik, Play Mode dışında; uygulandı. AppLifetimeScope prefab'ına `SharkSaveManager`, build sahnelerine `SharkSaveScene` (eski `spawnerSaveId` değeriyle) ekler, oyuncuyu global yapar |

`SharkSaveSceneChecks` çalışan oyunun `SharkSaveManager` ayarlarını geçici olarak değiştirir,
sonunda geri koyar ve bellekteki oturumu temizler. `DuplicateKeyFailsStartup` ve
`ListSkipsCorruptSlots`'un Console hata/uyarıları beklenen çıktıdır.

Son çalıştırmada bütün SharkSave kontrolleri ile uyarlanan DI (`CheckScene`, `RunLifetimes`,
`RunDynamicItem`, `RunInvalidSaveRegression`), oyuncu (`Run`, `SceneReferences`,
`Architecture`, üç `PlayerServiceChecks`), UI tutarlılığı ve UI regresyon (`RunAssets`, `Run`,
`RunSceneFlow`, `RunStartupPause`, `RunPanels`, `RunRestartAndHud`) kontrolleri PASS verdi.
F5 tuşu otomasyonla basılmadı; `SaveAsync` çağrısı doğrudan sınandı. Player build alınmadı.


## Oyuncu servisleri ve SO — 16 Kasım 2026

`PlayerServiceChecks.Architecture` Play Mode gerektirmez; SO ve normal C# servis
sınıflarını, container factory bulunmamasını kontrol eder.
`PlayerServiceChecks.ConfigurationAndIsolation` Play Mode gerektirmez; geçici
SO ve ayrı servis gruplarıyla config etkisi, küçük analog giriş, can/para/eşya
izolasyonu, SO'nun değişmemesi, hatalı config/restore reddini kontrol eder.
`PlayerServiceChecks.InvalidConfigurationStartup` Play Mode gerektirir; izole
context ve geçici oyuncu ile bozuk SO'nun callback hataları üretmeden oyuncuyu
kapatıp sahne başlangıcını başarısız kılmasını kontrol eder. Sonuçlar PASS.
Son iki sınır önce FAIL, düzeltme sonrası PASS verdi.

Mevcut 11 oyuncu kontrolü, tüm build sahnelerinin referans kontrolü, ES3
StorageRoundTrip, legacy eşya/dinamik restore ve HUD/restart tekrar PASS verdi.
Envanter/can çağıranları yeni servis API'sine uyarlandı. Gerçek kayıt dosyalarına
yazılmadı. Player servisleri VContainer'a eklenmedi; controller kendi grubunu
oluşturur. Runtime verisi SO'ya yazılmaz. Sahne kaydının ilgisiz yeniden yazımları
ayıklanmış; eski component değerleri DefaultPlayerConfiguration'a aktarılmıştır.

Unity arka planda komut işlerken bir asset oluşturma komutu timeout verdi;
sonuç sonradan diske yazıldığı doğrulandı. Yeniden derleme/Play Mode sonrasındaki
bağlantı aralıkları beklendi; geçici auto-tick ayarı testlerden sonra kapatılır.
Klavye ve tam player build sınırları aşağıdaki önceki doğrulama notlarında sürer.

## Oyuncu düzenlemesi — 15 Kasım 2026

`PlayerRegressionChecks.cs`, diğer kontroller gibi `script run --file
AgentScripts/PlayerRegressionChecks.cs --entry PlayerRegressionChecks.Run`
ile bellekte derlenir; player'a NUnit/UnityEditor bağımlılığı eklemez.

`Run` Play Mode gerektirir, yeni Episode(01) oturumu başlatır ve on bir kontrolü
çalıştırır: mimari sorumluluklar, merkezi locomotion geçişleri, hasar sınırları/olay sayısı, hasar-ölüm durumları ve abonelikler,
envanter/para sınırları, hareket ve kaydedilen gerçek hız, kapalı restore,
kapalıyken ölüm, dört yön sunumu, collider bazında etkileşim, gerçek Animator
ölüm olayı ve Gameover. Sonunda oyun ölüm ekranındadır; Play Mode'dan çık.
`SceneReferences` ayrı olarak Play Mode dışında çalıştırılır: bütün build
sahnelerini gerektiğinde additive açar, eski serialize alanlarının yeni
property'lere doğru yüklendiğini kontrol eder ve açtığı sahneleri kaydetmeden
kapatır. Son çalıştırmada üç build sahnesi ve bulunan bir oyuncu PASS verdi.

Kullanıcı kayıt dosyalarına yazılmaz. Kontroller ayrı girişler olarak da çalışır;
oyuncu gerektiren girişlerden önce `OpenGame` çağrılır.

Ek `MovementInput` gerçek Input System tuş olaylarıyla yürüme/koşma/durma
geçişini dener. Arka plandaki Editor'ın sentetik klavye olayını almaması bu
kontrolü etkileyebilir; bu durumda hata mesajında key/input değerleri görülür.
F5 tuşu için otomatik kontrol kalmadı (eski `QuickSaveInput` silindi).
İkisi de fiziksel klavye ile Game View'da ayrıca doğrulanmalıdır.

Bu düzenlemenin son toplu çalıştırmasında on bir oyuncu kontrolü PASS verdi.
ES3 `StorageRoundTrip`, `DIRegressionChecks.RunLegacySaveAndDynamicItem` ve
`UIRegressionChecks.RunRestartAndHud` da geçti; gerçek kayıt dosyalarına
yazılmadı. Bağımsız incelemenin kapalı restore/kapalıyken ölüm bulguları önce
FAIL, düzeltme sonrası PASS verdi. Editor derlemesi başarılıdır.

`MovementInput` bir çalıştırmada geçti fakat sonraki denemelerde gönderilen
tuş input'a ulaşmadı; F5 testi sıfır yazım bildirdi. Input güncellemeleri
izlendiğinde F5 basışı input katmanında da görünmedi. Bu oturumda klavye/F5
otomasyonu başarılı sayılmaz. Denenen odak/sentetik cihaz fixture değişiklikleri
geri alındı; mevcut F5 testi ve oyun tuş davranışı değiştirilmedi.

Windows player C# derlemesi yeniden denendi; Input System paketindeki
`Unity.Scripting/PreserveAttribute` referans hataları nedeniyle
`Assembly-CSharp.dll` üretilemedi. Bu önceki kayıt çalışmasında da belgelenmiş
bir sınırdır. Tam executable build yapılmadı. Etkileşimde küçük kalan borç:
yok edilmiş collider girdileri sensör kapanana kadar tutulur, seçime katılmaz.

## UI tutarlılığı — 15 Kasım 2026

`AgentScripts/UIConsistencyChecks.cs`, aynı `script_run` yöntemiyle çalışır:

| Entry | Ön koşul / kontrol |
| --- | --- |
| `UIConsistencyChecks.StartupFocus` | MainMenu, Play Mode. İzole menü kopyasıyla EventSystem UIManager'dan sonra etkinleştiğinde ilk odağın Start aşamasında kurulması. |
| `UIConsistencyChecks.MainMenuRefresh` | MainMenu, Play Mode. Yeniden açılışta kayıt ekleme/silme sonrası Resume durumu, ilk odak ve kullanılamayan buton yerine seçim. İzole `Temp/UIConsistency/<kimlik>` kaydı kullanır; gerçek servis geri yüklenir. |
| `UIConsistencyChecks.Focus` | Play Mode. Ortak odak seçiminin kapalı/devre dışı öğeleri atlaması ve eski seçimi temizlemesi. |
| `UIConsistencyChecks.ButtonLabelsFit` | Play Mode, metinli butonu olan görünür menü. Render edilen metin butonun yatay sınırlarını aşmamalı. |
| `UIConsistencyChecks.ControlsFitScreen` | Play Mode, görünür menü. Button/Slider gibi Selectable öğeler ekran içinde kalmalı. |

Game View boyutunu değiştirerek son iki kontrolü farklı en-boy oranlarında
tekrarla; panel geçişi tamamlandıktan sonra çalıştır. Bu kontroller başlık,
etiket çakışması veya tüm olası ekran boyutları için görsel incelemenin yerini tutmaz.

- MainMenuRefresh, düzeltme öncesi FAIL, sonrası PASS. Ortak odak kontrolü PASS.
- Son incelemedeki başlangıç sırası bulgusu StartupFocus ile önce FAIL,
  Start/OnEnable ayrımı sonrası PASS. Tekrar incelemede engelleyici bulgu yok.
- 1024×768 pause menüsünde metin buton dışına taştığında ButtonLabelsFit FAIL;
  referans panel ölçüleri korunduktan sonra PASS. Ana menü sosyal butonlarında
  ekran dışı kalma yakalandı; Canvas'a bağlandıktan sonra sınır kontrolü PASS.
- 1024×768, 1280×720 ve 2560×1080 Game View boyutlarında görünüm incelendi.
  Ana menü, pause/ayarlar ve bitiş görüntüleri `Temp/UIConsistency` altındadır.
- RunAssets, Run, RunSceneFlow, RunStartupPause, RunPanels, RunRestartAndHud PASS.
- Editor derlemesi ve Windows player C# derlemesi başarılı; 66 assembly üretildi.
  Tam executable build yapılmadı.
- Oyun kaynaklı yeni Console hatası görülmedi. Geçici çözünürlük aracının
  temizleme aşamasındaki iki indeks hatası araçta giderildi; eklenen geçici
  çözünürlükler kaldırıldı ve önceki Game View seçimi geri yüklendi.
- Sahne kaydının ürettiği ilgisiz URP/biçim/sıralama değişiklikleri ayıklandı;
  önceki kullanıcı değişiklikleri ve asset GUID'leri korundu.

`UIRegressionChecks.cs`, Unity MCP `script_run` ile bellekte derlenip çalıştırılır.
`Assets` dışında olduğundan player'a test veya NUnit bağımlılığı eklemez.
Bu kontroller CI/Unity Test Runner testleri değildir.

Editor'da MainMenu sahnesini aç, Play Mode'a gir ve sırayla:

Play Mode'a geçişte domain reload tamamlanana kadar bekle; Editor hazır ve
`Application.isPlaying == true` olduktan sonra kontrolleri başlat.

| `file` | `entry` | Ön koşul / sonuç |
| --- | --- | --- |
| `AgentScripts/UIRegressionChecks.cs` | `UIRegressionChecks.Run` | Herhangi bir açık oyun sahnesi; unscaled fade/raycast, buton deselect/disable |
| Aynı | `UIRegressionChecks.RunSceneFlow` | MainMenu; yeni oyun, bildirimler, fade/highlight, EndGame ve ana menü dönüşü |
| Aynı | `UIRegressionChecks.RunStartupPause` | Play Mode; Episode(01) açar, BeginScene/CompleteScene arasında gerçek Esc girdisinin pause paneli açmamasını ve sonrasında normal pause/resume'u doğrular; MainMenu'ye döner |

Ardından ana menüde Yeni Oyun ile Episode(01)'i açıp sırayla:

| `entry` | Kontrol |
| --- | --- |
| `UIRegressionChecks.RunPanels` | Gerçek Esc inputu, pause/input, ayarlar/geri, tekrarlanan istekler, abonelikler ve geçişte ölüm; ölüm panelinde bırakır |
| `UIRegressionChecks.RunRestartAndHud` | Kayıttan restart, tekrarlı restart, HUD/envanter yenileme ve kayıtsız dönüş; MainMenu'de bırakır |

`script_run` için `timeout: 30` yeterlidir. Sonuç `PASS: ...` döner; aksi hâlde
anlamlı assertion mesajıyla exception oluşur. Play Mode'un arka planda kare
ilerlettiği kontrol edilir. Testler geçici oyun durumunu değiştirir; normal
oynanış kaydı açıkken değil, ayrı bir Play Mode oturumunda çalıştır.

Restart testi gerçek kayıt dizinine yazmaz. `SharkSaveManager.Storage`'ı geçici olarak
`Temp/UIRegressionSaves/<benzersiz kimlik>` altında bir `FileSaveStorage` ile değiştirir;
`finally` içinde eski storage'ı geri koyar ve kendi test dizinini temizler. Kayıtsız restart
testinin `Save slot 'quickSave' was not found` uyarısı beklenen çıktıdır. Fixture kaydı
almadan önce oyuncunun canını doldurur.

Sahne/prefab GUID'leri değişmedi. UI sahnelerindeki eski butona özel eksik
script bağlantıları ortak MenuButtonUI/controller UnityEvent bağlantılarına
çevrildi. Gizli kayıt adı/slot paneli hâlâ bir taslaktır; slot özelliği eklenmedi.

Play Mode dışında `UIRegressionChecks.RunAssets` üç build sahnesindeki eksik
scriptleri, 18 ortak butonu, click hedeflerini, AudioData/easing referanslarını
ve EndGame başlangıç odağını kontrol eder. Açık sahnede kaydedilmemiş değişiklik
varken bu kontrolü çalıştırma; sahneleri açıp önceki sahneye döner.

## Son doğrulama — 14 Kasım 2026

- Unity 6000.5.9f1 Editor derlemesi başarılı.
- Beş kontrol grubu çalıştırıldı: RunAssets, Run, RunSceneFlow, RunPanels,
  RunRestartAndHud. Tamamı PASS; son Play Mode oturumunda yeni hata yok.
- Pause ve ayarlar ekranları 1280×720 Game View görüntülerinde incelendi.
- Bağımsız kod incelemesinde önemli açık bulgu kalmadı.
- Windows x64 IL2CPP build'i player C# ve üç sahnenin derlemesini geçti;
  C++ toolchain aşamasında Windows SDK 10.0.19041.0+ eksikliği nedeniyle
  başarısız oldu. Player build ve çalıştırılabilir oyun doğrulanmış sayılmaz.
- Gerçek kayıt dosyaları değiştirilmedi. Test çıktıları ve görseller
  ignore edilen Temp/UIVerification altında; kalıcı test verisi oluşturulmadı.

## VContainer servis kontrolleri

UI kontrolleri artık servisleri test tarafındaki sahne resolver'ından alır;
oyun kodunda `.Instance` veya service locator kullanılmaz. Testte oluşturulan
servis tüketen UI nesneleri etkinleştirilmeden önce inject edilir.

`AgentScripts/DIRegressionChecks.cs` için `script_run` entry noktaları:

| Entry | Ön koşul / kontrol |
| --- | --- |
| `DIRegressionChecks.JsonConstructorIsDataOnly` | Play Mode gerekmez; InventoryItem constructor'ı ID/miktar saklar, global servis çağırmaz |
| `DIRegressionChecks.CheckScene` | Herhangi bir build sahnesinde Play Mode; tek root, child scene scope, saf C# servisler, paylaşılan `SharkSaveManager`, scope objesinde `SharkSaveScene` ve kapalı nesnelerde injection |
| `DIRegressionChecks.RunLifetimes` | MainMenu'de Play Mode; üç sahne boyunca aynı global servisler, her sahnede yeni `SharkSaveScene`, eski child scope'un kapanması, AudioService.Tick havuz temizliği; MainMenu'ye döner |
| `DIRegressionChecks.RunDynamicItem` | MainMenu'de Play Mode; envanter JSON'unun katalog bağlaması, `SharkSaveScene.Spawn` ile injection'lı dinamik eşya, Episode(01)'i yeniden açan sahne geçişinde geri oluşturma ve sahne sahipliği; MainMenu'ye döner |
| `DIRegressionChecks.RunInvalidSaveRegression` | Play Mode; bilinmeyen item ve olmayan sahne kaydı `LoadAsync`'te başarısız olur ve mevcut oturumu değiştirmez; yalnız Temp altında dosya kullanır |

DI kontrolleri için `timeout: 30` kullan. `CheckScene` ayrıca Episode(01) ve
EndGame doğrudan açılıp ayrı Play Mode oturumlarında çalıştırıldı; giriş ve
kapanışta yeni Console hatası görülmedi. VContainer 1.19.0'ın yeni scope script
şablonuyla mevcut Configure gövdeleri değiştirilmesin diye projeye ait
VContainerSettings assetinde DisableScriptModifier açık tutulur.

Windows hedefi için PlayerBuildInterface.CompilePlayerScripts ile 66 assembly,
Assembly-CSharp dahil, üretildi. Bu yalnız player C# derlemesidir; eksik Windows
SDK nedeniyle tam IL2CPP executable build'i hâlâ doğrulanmış değildir.
DI sırasında üretilen geçici dosyalar ve başlangıç yedekleri Temp/DIWork altındadır.
