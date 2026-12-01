---
paths:
  - "Assets/SharkSave/**"
  - "Assets/Scripts/Systems/SaveSystem/**"
  - "Assets/Scripts/Models/**"
  - "Assets/Scripts/**/*Save*.cs"
  - "Assets/Scripts/**/Persistence/**"
---

# Kayıt sistemi kuralları

Ayrıntı: [SharkSave rehberi](../../Assets/SharkSave/README.md), [Sharkadula notları](../../Assets/Scripts/Systems/SaveSystem/README.md).

- `Assets/SharkSave/**` oyundan bağımsızdır: `VContainer`, `ES3`, `PrimeTween`, Sharkadula tipleri (`ItemCatalog`, `GameService`, `PlayerSaveData`…) veya `sharkadula` geçmez; `SharkSaveChecks.Independence` bunu denetler. Oyuna özel kod `Assets/Scripts/Systems/SaveSystem/` altında kalır.
- Kayıt tek tablodur: `SaveData.Objects[UniqueId] -> EntityRecord`; bileşen verisi `Components[SaveKey]` altında JSON token'dır. Format sürümü 3, `SaveData/<slot>.json`. Format veya durum DTO'su değişikliğinde sürüm ve eski kayıt davranışını bilinçli ele al ve kullanıcıya söyle.
- JSON'da tür adı saklanmaz (`TypeNameHandling.None`). `SaveKey` ve durum sınıflarının alan adları kayıt sözleşmesidir; yeniden adlandırma eski kayıtlardaki veriyi düşürür.
- Eski `Saves`, `SavesV2` ve `SavesV3` dosyaları okunmaz, dönüştürülmez, üzerine yazılmaz.
- `SaveableEntity.UniqueId` ve `SharkSaveScene.SaveId` bütün build sahnelerinde benzersiz olmalıdır; `isGlobal` entity'ler (oyuncu, `sharkadula.player`) sahneler arasında tekrar edebilir. Prefab asset'leri kimlik taşımaz; sahneye eklenen/çoğaltılan nesneye editör yeni kimlik verir. Sahneler arası kopyalamadan sonra `Tools > SharkSave > Validate Build Scene IDs` çalıştır; kimlikleri topluca yeniden üretme. `SaveableEntity.cs.meta` GUID'i ve `uniqueId` alan adı sahne bağlantısıdır.
- Kalıcı silme yalnızca `entity.MarkRemoved()` ile bildirilir; `SetActive(false)`, `OnDisable` veya `OnDestroy` silme sayılmaz.
- Runtime nesne üretimi `SharkSaveScene.Spawn(prefabId, position, rotation)` üzerinden yapılır.
- Yeni DTO'lar canlı modelle mutable liste/eleman paylaşmaz.
- Gerçek kullanıcı kayıtlarına (`Application.persistentDataPath`) test sırasında yazma; `SharkSaveManager.Storage`'a `Temp/` altında bir `FileSaveStorage` ver.
- Kayıt mantığı değişikliğinde en az bir round-trip regresyon kontrolü ekle (kaydet → yükle → durum eşit).
