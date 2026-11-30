using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using SharkSave;
using UnityEngine;

// Play Mode gerektirmeyen SharkSave kontrolleri. Gerçek kayıtlara değil, <proje>/Temp/SharkSaveChecks altına yazar.
public static class SharkSaveChecks {
    private static void Check(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }

    private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

    public class UnityDto {
        public Vector3 Position;
        public Quaternion Rotation;
        public Color Tint;
        public Vector2Int Cell;
        public Vector2 Flat;
        public Vector4 Wide;
        public Vector3Int Block;
    }

    public class ListDto {
        public List<int> Items = new() { 1 };
    }

    private static SaveFile NewFile(SaveData data) => new() {
        FormatVersion = SaveFile.CurrentFormatVersion,
        Metadata = new SaveMetadata { Slot = "test", DisplayName = "Test", GameVersion = "0", SavedAtUtc = DateTime.UtcNow },
        Data = data
    };

    private static SaveFile RoundTrip(SaveFile file) {
        var loaded = SaveSerializer.Deserialize(SaveSerializer.Serialize(file, true));
        Check(loaded.Success, "Round trip failed: " + loaded.ErrorMessage);
        return loaded.Value;
    }

    public static string JsonRoundTrip() {
        var dto = new UnityDto {
            Position = new Vector3(1, 2, 3), Rotation = Quaternion.Euler(0, 0, 90), Tint = new Color(1, 0, 0, 0.5f),
            Cell = new Vector2Int(4, 5), Flat = new Vector2(6, 7), Wide = new Vector4(1, 2, 3, 4), Block = new Vector3Int(7, 8, 9)
        };
        var data = new SaveData { ResumeScene = "Scene" };
        var record = new EntityRecord { Removed = false, Global = true, PrefabId = "cube", SpawnPosition = new Vector3(9, 8, 7) };
        record.Components["UnityDto"] = SaveSerializer.ToToken(dto);
        data.Objects["e1"] = record;
        data.Objects["gone"] = new EntityRecord { Removed = true };

        var loaded = RoundTrip(NewFile(data)).Data;
        var back = (UnityDto)SaveSerializer.FromToken(loaded.Objects["e1"].Components["UnityDto"], typeof(UnityDto));
        Check(back.Position == dto.Position && back.Rotation == dto.Rotation && back.Tint == dto.Tint && back.Cell == dto.Cell
            && back.Flat == dto.Flat && back.Wide == dto.Wide && back.Block == dto.Block, "Unity values must survive the round trip.");
        Check(loaded.ResumeScene == "Scene", "Resume scene must survive.");
        Check(loaded.Objects["e1"].Global && loaded.Objects["e1"].PrefabId == "cube" && !loaded.Objects["e1"].Removed
            && loaded.Objects["e1"].SpawnPosition == new Vector3(9, 8, 7), "Record flags must survive.");
        Check(loaded.Objects["gone"].Removed, "Removed flag must survive.");
        return "PASS: Unity types, record flags and component tokens round-trip.";
    }

    public static string DictionaryKeysPreserved() {
        var data = new SaveData { ResumeScene = "Scene" };
        var record = new EntityRecord();
        record.Components["TransformSaver"] = SaveSerializer.ToToken(new UnityDto());
        data.Objects["Player-ABC"] = record;
        var json = SaveSerializer.Serialize(NewFile(data), false);
        Check(json.Contains("\"Player-ABC\"") && json.Contains("\"TransformSaver\""), "Dictionary keys must not be camelCased: " + json);
        Check(json.Contains("\"formatVersion\"") && json.Contains("\"resumeScene\""), "Member names must be camelCase: " + json);
        var loaded = RoundTrip(NewFile(data)).Data;
        Check(loaded.Objects.ContainsKey("Player-ABC") && loaded.Objects["Player-ABC"].Components.ContainsKey("TransformSaver"),
            "Keys must load unchanged.");
        return "PASS: entity IDs and component keys keep their case.";
    }

    public static string ListsAreReplaced() {
        var token = SaveSerializer.ToToken(new ListDto { Items = new List<int> { 1, 2 } });
        var data = new SaveData { ResumeScene = "Scene" };
        data.Objects["e"] = new EntityRecord();
        data.Objects["e"].Components["ListDto"] = token;
        var loadedToken = RoundTrip(NewFile(data)).Data.Objects["e"].Components["ListDto"];
        var back = (ListDto)SaveSerializer.FromToken(loadedToken, typeof(ListDto));
        Check(back.Items.Count == 2 && back.Items[0] == 1 && back.Items[1] == 2, "Constructor lists must be replaced, got " + back.Items.Count);
        return "PASS: collection fields are replaced, not appended.";
    }

    public static string RejectsTypeNames() {
        var data = new SaveData { ResumeScene = "Scene" };
        data.Objects["e"] = new EntityRecord();
        data.Objects["e"].Components["ListDto"] = SaveSerializer.ToToken(new ListDto());
        var json = SaveSerializer.Serialize(NewFile(data), true);
        Check(!json.Contains("$type"), "Serialized JSON must not contain type names.");

        var hostile = JToken.Parse("{\"$type\":\"System.IO.FileInfo, mscorlib\",\"items\":[3]}");
        var back = SaveSerializer.FromToken(hostile, typeof(ListDto));
        Check(back != null && back.GetType() == typeof(ListDto), "Type names in JSON must not choose the created type.");
        var asObject = SaveSerializer.FromToken(hostile, typeof(object));
        Check(asObject is JObject, "An object target must stay a JObject, got " + asObject?.GetType());
        return "PASS: no type names written or honored.";
    }

    public static string RejectsBadFiles() {
        var good = JObject.Parse(SaveSerializer.Serialize(NewFile(new SaveData { ResumeScene = "Scene" }), false));
        var wrongVersion = (JObject)good.DeepClone();
        wrongVersion["formatVersion"] = 2;
        var missingData = (JObject)good.DeepClone();
        missingData.Remove("data");
        var missingMeta = (JObject)good.DeepClone();
        missingMeta.Remove("metadata");
        var nullObjects = (JObject)good.DeepClone();
        nullObjects["data"]["objects"] = null;
        JObject WithSpawn(JToken x) {
            var copy = (JObject)good.DeepClone();
            copy["data"]["objects"] = new JObject { ["e"] = new JObject { ["prefabId"] = "p", ["spawnPosition"] = new JObject { ["x"] = x } } };
            return copy;
        }

        foreach (var (name, json) in new[] {
                     ("version 2", wrongVersion.ToString()), ("missing data", missingData.ToString()),
                     ("missing metadata", missingMeta.ToString()), ("null objects", nullObjects.ToString()),
                     ("truncated", "{"), ("empty", ""), ("array", "[]"),
                     ("string vector field", WithSpawn("oops").ToString()), ("object vector field", WithSpawn(new JObject()).ToString()) }) {
            Result<SaveFile> result;
            try {
                result = SaveSerializer.Deserialize(json);
            } catch (Exception error) {
                throw new Exception($"Deserialize must not throw for '{name}': {error.GetType().Name}: {error.Message}");
            }
            Check(!result.Success && !string.IsNullOrEmpty(result.ErrorMessage), "Bad file must fail with a message: " + name);
        }
        Check(SaveSerializer.Deserialize(good.ToString()).Success, "Good file must load.");
        return "PASS: wrong version, missing parts and broken JSON fail.";
    }

    private static string NewTempDirectory() =>
        Path.Combine(ProjectRoot, "Temp", "SharkSaveChecks", Guid.NewGuid().ToString("N"));

    private static T Wait<T>(Cysharp.Threading.Tasks.UniTask<T> task) => task.GetAwaiter().GetResult();

    public static string StorageRoundTrip() {
        var dir = NewTempDirectory();
        var storage = new FileSaveStorage(dir);
        Check(storage.Directory == Path.GetFullPath(dir), "Directory must be the full path.");
        Check(Wait(storage.ListSlotsAsync()).Value.Count == 0, "Missing directory must list nothing.");
        Check(Wait(storage.WriteAsync("a", "{\"x\":1}")).Success, "First write failed.");
        var read = Wait(storage.ReadAsync("a"));
        Check(read.Success && read.Value == "{\"x\":1}", "Read must return the written text.");
        Check(Wait(storage.WriteAsync("a", "{\"x\":2}")).Success, "Second write failed.");
        Check(Wait(storage.ReadAsync("a")).Value == "{\"x\":2}", "Second write must replace the content.");
        Check(File.Exists(Path.Combine(dir, "a.json")) && !File.Exists(Path.Combine(dir, "a.json.tmp")),
            "Only a.json must remain after writing.");
        var slots = Wait(storage.ListSlotsAsync());
        Check(slots.Success && slots.Value.SequenceEqual(new[] { "a" }), "List must return [a].");
        Check(Wait(storage.DeleteAsync("a")).Success, "Delete failed.");
        var missing = Wait(storage.ReadAsync("a"));
        Check(!missing.Success && !string.IsNullOrEmpty(missing.ErrorMessage), "Read after delete must fail.");
        Check(!Wait(storage.DeleteAsync("a")).Success, "Deleting a missing slot must fail.");
        Directory.Delete(dir, true);
        return "PASS: write/replace/read/list/delete in a temp directory.";
    }

    public static string UnsafeSlots() {
        var dir = NewTempDirectory();
        var storage = new FileSaveStorage(dir);
        var absolute = Path.Combine(dir, "abs");
        foreach (var slot in new[] { "../escape", "..\\escape", "", " ", ".", "..", null, absolute, "/rooted", "a:b" }) {
            Check(!Wait(storage.WriteAsync(slot, "{}")).Success, $"Write must reject '{slot}'.");
            Check(!Wait(storage.ReadAsync(slot)).Success, $"Read must reject '{slot}'.");
            Check(!Wait(storage.DeleteAsync(slot)).Success, $"Delete must reject '{slot}'.");
        }
        Check(!File.Exists(Path.Combine(Path.GetDirectoryName(dir), "escape.json")) && !File.Exists(absolute + ".json"),
            "Nothing may be written outside the directory.");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        return "PASS: traversal, empty, dot and rooted slot names are rejected.";
    }

    public static string CorruptFilesSkipped() {
        var dir = NewTempDirectory();
        var storage = new FileSaveStorage(dir);
        Check(Wait(storage.WriteAsync("a", "{}")).Success, "Write failed.");
        File.WriteAllText(Path.Combine(dir, "b.json.tmp"), "{");
        File.WriteAllText(Path.Combine(dir, "c.txt"), "x");
        var slots = Wait(storage.ListSlotsAsync());
        Check(slots.Success && slots.Value.SequenceEqual(new[] { "a" }), "List must return only .json slots: "
            + string.Join(",", slots.Value ?? Array.Empty<string>()));
        Directory.Delete(dir, true);
        return "PASS: leftover .tmp and foreign files are not listed.";
    }

    private static EntityRecord SceneRecord(params string[] dynamicIds) {
        var record = new EntityRecord();
        record.Components[EntityRecord.SceneMembershipKey] = JObject.FromObject(new { dynamicIds });
        return record;
    }

    private static SaveData ValidWorld() {
        var data = new SaveData { ResumeScene = "Level" };
        data.Objects["scene-1"] = SceneRecord("drop-1");
        data.Objects["scene-2"] = SceneRecord();
        data.Objects["drop-1"] = new EntityRecord { PrefabId = "cube", SpawnPosition = new Vector3(1, 2, 0) };
        data.Objects["chest"] = new EntityRecord { Removed = true };
        data.Objects["player"] = new EntityRecord { Global = true };
        data.Objects["player"].Components["Player"] = new JObject { ["health"] = 3 };
        return data;
    }

    public static string StructuralValidation() {
        static bool LevelExists(string scene) => scene == "Level";
        Check(StructuralValidator.Validate(ValidWorld(), LevelExists).Success, "Valid world must pass: "
            + StructuralValidator.Validate(ValidWorld(), LevelExists).ErrorMessage);

        var broken = new (string name, Action<SaveData> corrupt)[] {
            ("removed with components", d => d.Objects["chest"].Components["Chest"] = new JObject()),
            ("removed and global", d => d.Objects["chest"].Global = true),
            ("removed dynamic", d => d.Objects["chest"].PrefabId = "cube"),
            ("global dynamic", d => d.Objects["player"].PrefabId = "cube"),
            ("two owners", d => d.Objects["scene-2"] = SceneRecord("drop-1")),
            ("duplicate in one owner", d => d.Objects["scene-1"] = SceneRecord("drop-1", "drop-1")),
            ("unowned dynamic", d => d.Objects["drop-2"] = new EntityRecord { PrefabId = "cube" }),
            ("owned id missing", d => d.Objects["scene-2"] = SceneRecord("ghost")),
            ("owned id removed", d => { d.Objects["scene-2"] = SceneRecord("chest"); }),
            ("owned id not dynamic", d => d.Objects["scene-2"] = SceneRecord("player")),
            ("membership not a list", d => d.Objects["scene-2"].Components[EntityRecord.SceneMembershipKey] = new JObject { ["dynamicIds"] = 5 }),
            ("membership missing list", d => d.Objects["scene-2"].Components[EntityRecord.SceneMembershipKey] = new JObject()),
            ("missing scene", d => d.ResumeScene = "Nowhere"),
            ("empty scene", d => d.ResumeScene = ""),
            ("empty id", d => d.Objects[" "] = new EntityRecord()),
            ("null record", d => d.Objects["null"] = null),
            ("non-finite spawn", d => d.Objects["drop-1"].SpawnPosition = new Vector3(float.NaN, 0, 0)),
        };
        foreach (var (name, corrupt) in broken) {
            var data = ValidWorld();
            corrupt(data);
            var result = StructuralValidator.Validate(data, LevelExists);
            Check(!result.Success && !string.IsNullOrEmpty(result.ErrorMessage), "Corrupted world must fail: " + name);
        }
        Check(!StructuralValidator.Validate(null, LevelExists).Success, "Null data must fail.");
        return $"PASS: valid world accepted, {broken.Length} corruptions rejected.";
    }

    public static string FailedCommitKeepsSession() {
        static Result Ok(SaveData _) => Result.Ok();
        var session = new SaveSession();
        Check(session.Current == null && session.Get("x") == null, "New session must be empty.");
        var initial = ValidWorld();
        session.Replace(initial);
        var before = SaveSerializer.ToToken(initial).ToString();

        var updates = new Dictionary<string, EntityRecord> { ["new"] = new EntityRecord() };
        var failed = session.Commit("Level", updates, new[] { "drop-1" }, _ => Result.Fail("nope"), Ok);
        Check(!failed.Success && failed.ErrorMessage == "nope", "Validation failure must be returned.");
        Check(ReferenceEquals(session.Current, initial) && SaveSerializer.ToToken(session.Current).ToString() == before,
            "Validation failure must not change the session.");

        var persisted = false;
        failed = session.Commit("Level", updates, new[] { "drop-1" }, Ok, _ => Result.Fail("disk"));
        Check(!failed.Success && failed.ErrorMessage == "disk", "Persist failure must be returned.");
        Check(ReferenceEquals(session.Current, initial) && SaveSerializer.ToToken(session.Current).ToString() == before,
            "Persist failure must not change the session.");

        var thrown = session.Commit("Level", updates, Array.Empty<string>(), _ => throw new InvalidOperationException("boom"), Ok);
        Check(!thrown.Success && ReferenceEquals(session.Current, initial), "A throwing validator must fail without changes.");

        var ok = session.Commit("Other", updates, new[] { "chest" }, Ok, _ => { persisted = true; return Result.Ok(); });
        Check(ok.Success && persisted, "Successful commit must persist.");
        Check(!ReferenceEquals(session.Current, initial) && session.Current.ResumeScene == "Other"
            && session.Get("new") != null && session.Get("chest") == null && session.Get("player") != null,
            "Successful commit must apply updates, removals and the scene.");
        Check(initial.Objects.ContainsKey("chest") && !initial.Objects.ContainsKey("new"), "The previous data must not be mutated.");

        var fresh = new SaveSession();
        Check(fresh.Commit("Level", updates, Array.Empty<string>(), Ok, null).Success && fresh.Get("new") != null,
            "Commit without a session and persist must start one.");
        fresh.Clear();
        Check(fresh.Current == null, "Clear must end the session.");
        return "PASS: failed validate/persist keep the session; success applies updates and removals.";
    }

    public static string BuildSceneIds() {
        Check(!Application.isPlaying, "Run outside Play Mode.");
        var result = SharkSaveEditorTools.ValidateBuildScenes();
        Check(result.Success, "Build scene IDs must be valid: " + result.ErrorMessage);

        Result Ids(params (string id, bool global, string scene)[] ids) => SharkSaveEditorTools.CheckIds(ids);
        Check(Ids(("p", true, "A"), ("p", true, "B"), ("x", false, "A"), ("y", false, "B")).Success, "Globals may repeat across scenes.");
        Check(!Ids(("x", false, "A"), ("x", false, "B")).Success, "Non-global IDs must be unique across scenes.");
        Check(!Ids(("p", true, "A"), ("p", false, "B")).Success, "An ID cannot be both global and non-global.");
        Check(!Ids(("p", true, "A"), ("p", true, "A")).Success, "A global ID cannot repeat inside one scene.");
        Check(!Ids(("", false, "A")).Success && !Ids((" ", true, "A")).Success, "Empty IDs are rejected.");
        return "PASS: build scenes valid; global/non-global ID rules enforced.";
    }

    public static string Independence() {
        var root = Path.Combine(Application.dataPath, "SharkSave");
        Check(Directory.Exists(root), "Assets/SharkSave is missing.");
        var forbidden = new Regex(@"VContainer|ES3|PrimeTween|ItemCatalog|GameService|PlayerSaveData|(?i:sharkadula)");
        var hits = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadAllLines(file).Select((line, i) => (file, line, i)))
            .Where(x => forbidden.IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(ProjectRoot, x.file)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();
        Check(hits.Count == 0, "Game dependencies leaked into Assets/SharkSave:\n" + string.Join("\n", hits));
        return "PASS: Assets/SharkSave has no game or Easy Save/VContainer references.";
    }
}
