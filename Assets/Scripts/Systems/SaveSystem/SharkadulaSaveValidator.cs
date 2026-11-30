using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using SharkSave;

// Sharkadula value checks on top of SharkSave's structural rules.
public sealed class SharkadulaSaveValidator : ISaveValidator {
    private readonly ItemCatalog _catalog;
    public SharkadulaSaveValidator(ItemCatalog catalog) { _catalog = catalog; }

    public Result Validate(SaveData data) {
        try {
            foreach (var (id, record) in data.Objects) {
                if (record.Removed) {
                    if (id == PlayerController.SaveId) return Result.Fail("The player cannot have a removal marker.");
                    continue;
                }
                foreach (var key in record.Components.Keys)
                    if (key is not (nameof(PlayerController) or nameof(DropObject) or nameof(Chest) or nameof(Door) or nameof(Trap)
                        or nameof(EnemyController) or EntityRecord.SceneMembershipKey))
                        return Result.Fail($"The save contains an unknown component '{key}'.");

                if (id == PlayerController.SaveId != record.Components.ContainsKey(nameof(PlayerController)))
                    return Result.Fail("Only the player record may hold player data.");
                if (Get<PlayerSaveData>(record, nameof(PlayerController)) is { } player) {
                    var result = ValidatePlayer(record, player);
                    if (!result.Success) return result;
                }

                var drop = Get<DropObjectSaveData>(record, nameof(DropObject));
                if (!string.IsNullOrEmpty(record.PrefabId)
                    && (_catalog.GetDropPrefab(record.PrefabId) == null || drop == null || drop.itemID != record.PrefabId))
                    return Result.Fail("The save contains invalid dynamic object data.");
                if (drop != null && (drop.quantity < 0 || _catalog.GetItem(drop.itemID) == null))
                    return Result.Fail("The save contains an unknown or invalid dropped item.");
                if (Get<TrapSaveData>(record, nameof(Trap)) is { } trap && !Finite(trap.animationTime))
                    return Result.Fail("The save contains invalid trap data.");
                if (Get<EnemySaveData>(record, nameof(EnemyController)) is { } enemy
                    && (!Finite(enemy.Position.x) || !Finite(enemy.Position.y) || !Finite(enemy.Position.z)))
                    return Result.Fail("The save contains invalid enemy data.");
            }
            return Result.Ok();
        } catch (Exception error) {
            return Result.Fail("The save contains unreadable game data: " + error.Message);
        }
    }

    private static T Get<T>(EntityRecord record, string key) where T : class =>
        record.Components.TryGetValue(key, out var token) ? (T)SaveSerializer.FromToken(token, typeof(T)) : null;

    private Result ValidatePlayer(EntityRecord record, PlayerSaveData player) {
        if (!record.Global || !string.IsNullOrEmpty(record.PrefabId)
            || !Finite(player.position.x) || !Finite(player.position.y) || !Finite(player.velocity.x) || !Finite(player.velocity.y)
            || player.maxHealth <= 0 || player.health < 0 || player.health > player.maxHealth || player.coin < 0
            || !Finite(player.MaxSpeed) || !Finite(player.acceleration) || !Finite(player.deceleration))
            return Result.Fail("The save contains invalid player data.");
        foreach (var item in player.items ?? new List<InventoryItem>())
            if (item == null || item.quantity <= 0 || _catalog.GetItem(item.item) == null)
                return Result.Fail("The save contains an unknown or invalid inventory item.");
        return ValidateState(player.StateData, true);
    }

    private static Result ValidateState(StateData state, bool root) {
        if (state == null) return Result.Ok();
        var type = Type.GetType(state.stateTypeName ?? "");
        bool valid = root
            ? type == typeof(LocomotionState) || type == typeof(TakingDamageState) || type == typeof(DeathState)
            : type == typeof(IdleState) || type == typeof(MoveState) || type == typeof(RunState);
        if (!valid || state.customData == null || (!root && state.nestedStateData != null)
            || (root && type != typeof(LocomotionState) && state.nestedStateData != null))
            return Result.Fail("The save contains an invalid player state.");
        return ValidateState(state.nestedStateData, false);
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
