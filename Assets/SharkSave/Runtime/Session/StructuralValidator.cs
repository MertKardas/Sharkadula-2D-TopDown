using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SharkSave {
    public static class StructuralValidator {
        public static Result Validate(SaveData data, Func<string, bool> sceneExists) {
            if (data?.Objects == null) return Result.Fail("The save has no object table.");
            if (string.IsNullOrWhiteSpace(data.ResumeScene) || !sceneExists(data.ResumeScene))
                return Result.Fail($"The saved scene '{data.ResumeScene}' is not available.");

            var owned = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (id, record) in data.Objects) {
                if (string.IsNullOrWhiteSpace(id) || record?.Components == null)
                    return Result.Fail("The save contains an invalid object record.");
                if (record.Removed) {
                    if (record.Components.Count > 0 || !string.IsNullOrEmpty(record.PrefabId) || record.Global)
                        return Result.Fail($"Removed record '{id}' must not carry state, a prefab or the global flag.");
                    continue;
                }
                if (!string.IsNullOrEmpty(record.PrefabId)) {
                    if (record.Global) return Result.Fail($"Global record '{id}' cannot be dynamic.");
                    if (!Finite(record.SpawnPosition) || !Finite(record.SpawnRotation))
                        return Result.Fail($"Dynamic record '{id}' has an invalid spawn pose.");
                }
                if (!record.Components.TryGetValue(EntityRecord.SceneMembershipKey, out var membership)) continue;
                if (membership is not JObject { } scene || scene["dynamicIds"] is not JArray ids)
                    return Result.Fail($"Scene record '{id}' has an invalid dynamic object list.");
                foreach (var token in ids) {
                    var dynamicId = token.Type == JTokenType.String ? (string)token : null;
                    if (string.IsNullOrWhiteSpace(dynamicId) || !owned.Add(dynamicId)
                        || !data.Objects.TryGetValue(dynamicId, out var item) || item == null || item.Removed
                        || string.IsNullOrEmpty(item.PrefabId))
                        return Result.Fail($"Scene record '{id}' lists a missing, removed or already owned dynamic object.");
                }
            }
            foreach (var (id, record) in data.Objects)
                if (!record.Removed && !string.IsNullOrEmpty(record.PrefabId) && !owned.Contains(id))
                    return Result.Fail($"Dynamic record '{id}' is not owned by any scene.");
            return Result.Ok();
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        private static bool Finite(Quaternion q) => Finite(q.x) && Finite(q.y) && Finite(q.z) && Finite(q.w);
    }
}
