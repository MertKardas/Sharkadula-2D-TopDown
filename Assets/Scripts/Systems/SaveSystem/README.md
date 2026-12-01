# Sharkadula kayıt bağlantısı

Kayıt sistemi oyundan bağımsız [SharkSave](../../../SharkSave/README.md) klasöründedir. Bu klasör yalnız Sharkadula'ya özel bağlantıyı tutar.

| Parça | Görevi |
| --- | --- |
| `SharkadulaSaveValidator` | `ISaveValidator`: oyuncu kaydı (yalnız `sharkadula.player`, global), can/para/sonlu sayılar, envanter ve düşen eşyaların katalogda olması, oyuncu durum makinesi tipleri, dinamik prefab'ın katalogdaki eşya olması |
| `ItemCatalogPrefabProvider` | `IPrefabProvider`: dinamik nesne prefab kimliği = eşya kimliği (`ItemCatalog.GetDropPrefab`) |
| `VContainerInstantiator` | `IObjectInstantiator`: sahne container'ı ile oluşturur, Awake öncesi injection yapar ve nesneyi sahneye taşır |
| `SceneFlowBridge` | Sahne scope entry point'i: başlangıçta `GameService.BeginScene`, `SharkSaveManager.SceneRestored` ile `CompleteScene` |

## Bağlantılar

- `AppLifetimeScope` prefab'ında `SharkSaveManager` bileşeni durur; `RegisterComponent` ile kaydedilir ve build callback'te `SharkadulaSaveValidator` atanır. Klasör `SaveData`, slot `quickSave`.
- Her build sahnesinde `SceneLifetimeScope` objesinde `SharkSaveScene` vardır. Scope (-5000) `SharkSaveScene`'den (-4500) önce kurulur ve `VContainerInstantiator` ile `ItemCatalogPrefabProvider`'ı atar. `saveId` değerleri eski `spawnerSaveId` alanlarından taşındı.
- `GameService`: F5 `PlayerController` içinde `SaveAsync().Forget()`; devam `ContinueGameAsync` (`LoadAsync` + kayıtlı sahne); ölüm ekranından `RestartGameAsync`, kayıt yoksa ana menü; yeni oyun ve ana menü açılışı `NewGame()`; bölüm geçişi `ChangeScene(scene, saves.CollectForSceneChange)`.
- Oyun `ISavable` sınıfları (`PlayerController`, `EnemyController`, `DropObject`, `Trap`) `SaveKey => nameof(<Sınıf>)` kullanır. `Chest` (`[Save("isOpen")]`) ve `Door` (`[Save("isLocked")]`) `[Save]` alanlarıyla kaydedilir; anahtar = sınıf adı, alan anahtarları eski DTO'larla aynıdır. Sınıf adını ya da anahtarı değiştirmek eski kayıtlardaki o veriyi düşürür.
- Doğrulayıcı bilinmeyen bileşen anahtarlarını reddetmez; yeni kaydedilebilir bileşen eklemek için doğrulayıcıyı değiştirmek gerekmez.
- Oyuncu durum makinesi kayda durum sınıfının tam adını (`StateData.stateTypeName`, `Type.FullName`) yazar. `LocomotionState`, `IdleState` gibi sınıfları yeniden adlandırmak ya da namespace'e taşımak eski kayıtların yüklenmesini başarısız kılar.
- Oyuncu: `PlayerController.SaveId = "sharkadula.player"` Awake'te atanır; Episode sahnesindeki oyuncu entity'si `isGlobal` işaretlidir. `PlayerSaveAdapter`, `RestoreReason == SceneTransition` iken hedef sahnenin giriş konumunu, sıfır hızı ve başlangıç durumunu kullanır; dosyadan devam/restart tam konum/hız/durum yükler.
- UI: `GameSaveTextUI` `Saved` olayını, `UIManager` ve `DeathMenuUI` `ListAsync` sonucunu kullanır.

## Eski kayıtlar

Easy Save sağlayıcısı kaldırıldı. Eski `SavesV3/*.es3`, `SavesV2` ve `Saves` dosyaları okunmaz, silinmez, üzerine yazılmaz. Yeni kayıt `Application.persistentDataPath/SaveData/quickSave.json` dosyasıdır (format sürümü 3).

Easy Save asset klasörü (`Assets/Plugins/Easy Save 3`) artık derleme için gerekmez; yerelde kaldırılabilir.
