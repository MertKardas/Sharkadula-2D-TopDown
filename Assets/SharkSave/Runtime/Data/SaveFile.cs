using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SharkSave {
    public sealed class SaveFile {
        public const int CurrentFormatVersion = 3;
        public int FormatVersion;
        public SaveMetadata Metadata;
        public SaveData Data;
    }

    public sealed class SaveMetadata {
        public string Slot;
        public string DisplayName;
        public string GameVersion;
        public DateTime SavedAtUtc;
    }

    public sealed class SaveData {
        public string ResumeScene;
        public Dictionary<string, EntityRecord> Objects = new(StringComparer.Ordinal);

        // Records are shared; callers replace records instead of mutating them.
        public SaveData ShallowCopy() => new() {
            ResumeScene = ResumeScene,
            Objects = new Dictionary<string, EntityRecord>(Objects, StringComparer.Ordinal)
        };
    }

    public sealed class EntityRecord {
        public const string SceneMembershipKey = "SharkSaveScene";
        public bool Removed;
        public bool Global;
        public string PrefabId;
        public Vector3 SpawnPosition;
        public Quaternion SpawnRotation = Quaternion.identity;
        public Dictionary<string, JToken> Components = new(StringComparer.Ordinal);
    }
}
