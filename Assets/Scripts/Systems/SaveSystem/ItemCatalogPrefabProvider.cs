using SharkSave;
using UnityEngine;

// Dynamic objects are dropped items; their prefab ID is the item ID.
public sealed class ItemCatalogPrefabProvider : IPrefabProvider {
    private readonly ItemCatalog _catalog;
    public ItemCatalogPrefabProvider(ItemCatalog catalog) { _catalog = catalog; }
    public GameObject GetPrefab(string prefabId) => _catalog.GetDropPrefab(prefabId);
}
