using System;
using System.Collections.Generic;

namespace SharkSave {
    // In-memory save: replaced only by a validated (and, when asked, persisted) candidate.
    public sealed class SaveSession {
        public SaveData Current { get; private set; }

        public EntityRecord Get(string id) =>
            id != null && Current != null && Current.Objects.TryGetValue(id, out var record) ? record : null;

        public void Replace(SaveData data) => Current = data;
        public void Clear() => Current = null;

        public SaveData Candidate(string sceneName, IReadOnlyDictionary<string, EntityRecord> updates, IEnumerable<string> removedIds) {
            var candidate = Current?.ShallowCopy() ?? new SaveData();
            candidate.ResumeScene = sceneName;
            foreach (var id in removedIds) candidate.Objects.Remove(id);
            foreach (var (id, record) in updates) candidate.Objects[id] = record;
            return candidate;
        }

        public Result Commit(string sceneName, IReadOnlyDictionary<string, EntityRecord> updates, IEnumerable<string> removedIds,
                             Func<SaveData, Result> validate, Func<SaveData, Result> persist) {
            try {
                var candidate = Candidate(sceneName, updates, removedIds);
                var result = validate(candidate);
                if (!result.Success) return result;
                if (persist != null) {
                    result = persist(candidate);
                    if (!result.Success) return result;
                }
                Current = candidate;
                return Result.Ok();
            } catch (Exception error) {
                return Result.Fail("Could not commit the save: " + error.Message);
            }
        }
    }
}
