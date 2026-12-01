using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SharkSave;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Play Mode kontrolleri. Geçici sahneleri runtime'da kurar; kayıtlar <proje>/Temp/SharkSaveChecks altına yazılır.
// Çalışan oyunun SharkSaveManager ayarlarını geçici olarak değiştirir ve sonunda geri koyar; bellekteki oturum temizlenir.
public static class SharkSaveSceneChecks {
    public class ValueState { public int value; }

    public class ValueSaver : SaveableBehaviour<ValueState> {
        public int Value;
        protected override ValueState Capture() => new() { value = Value };
        protected override void Restore(ValueState state) => Value = state.value;
    }

    public class ExtraSaver : SaveableBehaviour<ValueState> {
        public int Value = 7;
        protected override ValueState Capture() => new() { value = Value };
        protected override void Restore(ValueState state) => Value = state.value;
    }

    public class TextSaver : MonoBehaviour, ISavable {
        public string Text = "";
        public string SaveKey => "TextSaver";
        public Type StateType => typeof(string);
        public object CaptureState() => Text;
        public void RestoreState(object state) => Text = (string)state;
    }

    public class ReasonSaver : MonoBehaviour, ISavable {
        public RestoreReason Seen = (RestoreReason)(-1);
        public string SaveKey => "ReasonSaver";
        public Type StateType => typeof(int);
        public object CaptureState() => 1;
        public void RestoreState(object state) => Seen = SharkSaveManager.Instance.RestoreReason;
    }

    // Stands in for NGO's NetworkVariable<T>: [Save] stores Value, not the wrapper.
    public class Box<T> { public T Value { get; set; } }

    public class AttrBase : MonoBehaviour {
        [Save("baseKey")] private int _hidden;
        public int Hidden { get => _hidden; set => _hidden = value; }
    }

    public class AttrSaver : AttrBase {
        [Save] public int Hp;
        [Save("renamed")] private string _label = "";
        [Save] public Vector3 Pos { get; set; }
        [Save] public Box<int> Boxed = new();
        public int HpAtStart = -1;
        public string Label { get => _label; set => _label = value; }
        private void Start() => HpAtStart = Hp;
    }

    public class BothSaver : MonoBehaviour, ISavable {
        [Save] public int X;
        public string SaveKey => "Both";
        public Type StateType => typeof(int);
        public object CaptureState() => X;
        public void RestoreState(object state) { }
    }

    public class ObjectRefSaver : MonoBehaviour { [Save] public GameObject Target; }
    public class LooseSaver : MonoBehaviour { [Save] public int X; }

    private sealed class ActivatingInstantiator : IObjectInstantiator {
        public GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene) {
            var clone = Object.Instantiate(prefab, position, rotation);
            SceneManager.MoveGameObjectToScene(clone, scene);
            clone.SetActive(true);
            return clone;
        }
    }

    private sealed class FailingValidator : ISaveValidator {
        public Result Validate(SaveData data) => Result.Fail("rejected by test");
    }

    // Holds writes until released, so a save stays in flight across frames.
    private sealed class GatedStorage : ISaveStorage {
        private readonly ISaveStorage _inner;
        public readonly UniTaskCompletionSource Gate = new();
        public GatedStorage(ISaveStorage inner) { _inner = inner; }
        public async UniTask<Result> WriteAsync(string slot, string json) { await Gate.Task; return await _inner.WriteAsync(slot, json); }
        public UniTask<Result<string>> ReadAsync(string slot) => _inner.ReadAsync(slot);
        public UniTask<Result> DeleteAsync(string slot) => _inner.DeleteAsync(slot);
        public UniTask<Result<IReadOnlyList<string>>> ListSlotsAsync() => _inner.ListSlotsAsync();
    }

    private static void Check(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }

    private static bool Throws(Action action) {
        try { action(); return false; } catch (InvalidOperationException) { return true; }
    }

    private static void SetField(object target, string name, object value) {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Check(field != null, $"Field '{name}' is missing on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    // Test fixture: temp storage, permissive scene check, cube prefab template, cleanup of everything it creates.
    private sealed class Fixture : IAsyncDisposable {
        public readonly SharkSaveManager Manager = SharkSaveManager.Instance;
        public readonly string Directory = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "SharkSaveChecks", Guid.NewGuid().ToString("N"));
        public readonly SavePrefabRegistry Registry = ScriptableObject.CreateInstance<SavePrefabRegistry>();
        public readonly string SceneId = Guid.NewGuid().ToString();
        public Scene Scene;
        public Result Restored;
        private readonly ISaveStorage _storage;
        private readonly ISaveValidator _validator;
        private readonly Func<string, bool> _sceneExists;
        private readonly Func<bool> _isAuthority;
        private readonly Scene _original = SceneManager.GetActiveScene();
        private readonly GameObject _templates = new("SharkSaveCheckTemplates");
        private int _sceneCount;

        public Fixture() {
            Check(Application.isPlaying, "Run in Play Mode.");
            _storage = Manager.Storage;
            _validator = Manager.Validator;
            _sceneExists = Manager.SceneExists;
            _isAuthority = Manager.IsAuthority;
            Manager.Storage = new FileSaveStorage(Directory);
            Manager.Validator = null;
            Manager.SceneExists = _ => true;
            Check(Manager.NewGame().Success, "Could not reset the session.");
            Object.DontDestroyOnLoad(_templates);
            _templates.SetActive(false);
            var cube = new GameObject("cube");
            cube.transform.SetParent(_templates.transform);
            cube.AddComponent<SaveableEntity>();
            cube.AddComponent<ValueSaver>();
            SetField(Registry, "entries", new List<SavePrefabRegistry.Entry> { new() { id = "cube", prefab = cube } });
            Manager.SceneRestored += OnRestored;
        }

        private void OnRestored(Scene scene, Result result) {
            if (scene == Scene) Restored = result;
        }

        public SaveableEntity Entity(string id, params Type[] savables) {
            var go = new GameObject(id);
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, Scene);
            var entity = go.AddComponent<SaveableEntity>();
            entity.SetUniqueId(id);
            foreach (var type in savables) go.AddComponent(type);
            return entity;
        }

        // Opens a fresh copy of the test scene; build adds inactive entities, which start together with the scene.
        public async Task<Result> Open(Action build, string sceneId = null) {
            await Close();
            Restored = null;
            Scene = SceneManager.CreateScene("SharkSaveCheck" + ++_sceneCount + "_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(Scene);
            var root = new GameObject("SharkSaveScene");
            root.SetActive(false);
            var saveScene = root.AddComponent<SharkSaveScene>();
            SetField(saveScene, "saveId", sceneId ?? SceneId);
            SetField(saveScene, "prefabRegistry", Registry);
            saveScene.Instantiator = new ActivatingInstantiator();
            build?.Invoke();
            root.SetActive(true);
            foreach (var go in Scene.GetRootGameObjects()) go.SetActive(true);
            await UniTask.WaitUntil(() => Restored != null).Timeout(TimeSpan.FromSeconds(10));
            return Restored;
        }

        public SharkSaveScene SaveScene => SharkSaveScene.For(Scene);
        public T Find<T>(string id) where T : Component =>
            Scene.GetRootGameObjects().Select(go => go.GetComponent<SaveableEntity>())
                .FirstOrDefault(e => e != null && e.UniqueId == id)?.GetComponent<T>();

        public async Task Close() {
            if (!Scene.IsValid() || !Scene.isLoaded) return;
            if (SceneManager.GetActiveScene() == Scene && _original.isLoaded) SceneManager.SetActiveScene(_original);
            await SceneManager.UnloadSceneAsync(Scene);
        }

        public async ValueTask DisposeAsync() {
            Manager.SceneRestored -= OnRestored;
            Manager.IsAuthority = _isAuthority;
            await Close();
            Manager.NewGame();
            Manager.Storage = _storage;
            Manager.Validator = _validator;
            Manager.SceneExists = _sceneExists;
            Object.Destroy(_templates);
            Object.Destroy(Registry);
            if (System.IO.Directory.Exists(Directory)) System.IO.Directory.Delete(Directory, true);
        }
    }

    public static async Task<string> MultiSavableRoundTrip() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("e1", typeof(ValueSaver), typeof(TextSaver)))).Success, "Startup failed: " + f.Restored.ErrorMessage);
        f.Find<ValueSaver>("e1").Value = 3;
        f.Find<TextSaver>("e1").Text = "x";
        var saved = await f.Manager.SaveAsync();
        Check(saved.Success, "Save failed: " + saved.ErrorMessage);
        f.Find<ValueSaver>("e1").Value = 0;
        f.Find<TextSaver>("e1").Text = "";
        await f.Close();
        var loaded = await f.Manager.LoadAsync();
        Check(loaded.Success, "Load failed: " + loaded.ErrorMessage);
        Check((await f.Open(() => f.Entity("e1", typeof(ValueSaver), typeof(TextSaver)))).Success, "Reopen failed: " + f.Restored.ErrorMessage);
        Check(f.Find<ValueSaver>("e1").Value == 3 && f.Find<TextSaver>("e1").Text == "x", "Both savables must restore.");
        var json = File.ReadAllText(Path.Combine(f.Directory, "quickSave.json"));
        Check(!json.Contains("$type") && json.Contains("\"ValueSaver\"") && json.Contains("\"TextSaver\""), "File must hold both component keys.");
        return "PASS: two ISavables on one entity save, load and restore.";
    }

    public static async Task<string> AttributeRoundTrip() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("a1", typeof(AttrSaver)))).Success, "Startup failed: " + f.Restored.ErrorMessage);
        var saver = f.Find<AttrSaver>("a1");
        saver.Hp = 5; saver.Label = "x"; saver.Pos = new Vector3(1, 2, 3); saver.Boxed.Value = 4; saver.Hidden = 6;
        var saved = await f.Manager.SaveAsync();
        Check(saved.Success, "Save failed: " + saved.ErrorMessage);
        var state = (JObject)f.Manager.Current.Objects["a1"].Components["AttrSaver"];
        Check(state["renamed"]?.Value<string>() == "x" && state["baseKey"]?.Value<int>() == 6 && state["Boxed"]?.Type == JTokenType.Integer
            && state["Hp"]?.Value<int>() == 5, "Keys must follow [Save] names; the wrapper must store its Value: " + state);
        await f.Close();
        Check((await f.Manager.LoadAsync()).Success, "Load failed.");
        Check((await f.Open(() => f.Entity("a1", typeof(AttrSaver)))).Success, "Reopen failed: " + f.Restored.ErrorMessage);
        saver = f.Find<AttrSaver>("a1");
        Check(saver.Hp == 5 && saver.Label == "x" && saver.Pos == new Vector3(1, 2, 3) && saver.Boxed.Value == 4 && saver.Hidden == 6,
            "Every [Save] member must restore.");
        Check(saver.HpAtStart == 5, "Members must be restored before the component's Start.");
        return "PASS: [Save] fields, properties, renamed keys, base-class privates and Value wrappers round-trip before Start.";
    }

    public static async Task<string> AttributeRules() {
        await using var f = new Fixture();
        var both = await f.Open(() => f.Entity("both", typeof(BothSaver)));
        Check(!both.Success && both.ErrorMessage.Contains("BothSaver"), "ISavable plus [Save] must fail: " + both.ErrorMessage);
        var reference = await f.Open(() => f.Entity("ref", typeof(ObjectRefSaver)));
        Check(!reference.Success && reference.ErrorMessage.Contains("Unity object"), "Unity object [Save] must fail: " + reference.ErrorMessage);
        var loose = await f.Open(() => {
            var go = new GameObject("loose");
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, f.Scene);
            go.AddComponent<LooseSaver>();
        });
        Check(!loose.Success && loose.ErrorMessage.Contains("no SaveableEntity"), "[Save] without an entity must fail: " + loose.ErrorMessage);
        return "PASS: mixed ISavable/[Save], Unity object members and missing entities fail startup with a clear message.";
    }

    public static async Task<string> NonAuthority() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("n1", typeof(ValueSaver)))).Success, "Startup failed.");
        f.Find<ValueSaver>("n1").Value = 4;
        Check((await f.Manager.SaveAsync()).Success, "Authority save failed.");
        await f.Close();
        Check((await f.Manager.LoadAsync()).Success, "Authority load failed.");
        var session = f.Manager.Current;
        f.Manager.IsAuthority = () => false;
        var save = await f.Manager.SaveAsync();
        Check(!save.Success && save.ErrorMessage.Contains("authority"), "Non-authority save must fail: " + save.ErrorMessage);
        Check(!(await f.Manager.LoadAsync()).Success, "Non-authority load must fail.");
        var opened = await f.Open(() => {
            f.Entity("n1", typeof(ValueSaver));
            f.Entity("copy", typeof(ValueSaver));
            f.Entity("copy", typeof(ValueSaver));
        });
        Check(opened.Success, "Non-authority startup must succeed even with shared IDs: " + opened.ErrorMessage);
        Check(f.Find<ValueSaver>("n1").Value == 0, "Non-authority must not restore from the save.");
        Check(ReferenceEquals(f.Manager.Current, session), "Non-authority must not change the session.");
        var saveScene = SharkSaveScene.For(f.Scene);
        Check(Throws(() => saveScene.Spawn("any", Vector3.zero, Quaternion.identity)), "Non-authority spawn must throw.");
        var n1 = f.Find<ValueSaver>("n1").GetComponent<SaveableEntity>();
        Check(Throws(n1.MarkRemoved) && !n1.IsRemoved && n1.gameObject.activeSelf, "Non-authority removal must throw and leave the object.");
        return "PASS: non-authority cannot save, load, spawn or remove, restores nothing and tolerates shared network IDs.";
    }

    public static async Task<string> DuplicateKeyFailsStartup() {
        await using var f = new Fixture();
        var result = await f.Open(() => f.Entity("dup-entity", typeof(ValueSaver), typeof(ValueSaver)));
        Check(!result.Success && result.ErrorMessage.Contains("dup-entity"), "Duplicate keys must fail startup naming the entity: " + result.ErrorMessage);
        return "PASS: duplicate SaveKey fails scene startup with the entity name.";
    }

    public static async Task<string> MissingAndExtraKeys() {
        await using var f = new Fixture();
        var data = new SaveData { ResumeScene = "Test" };
        var record = new EntityRecord();
        record.Components["ValueSaver"] = new JObject { ["value"] = 5 };
        record.Components["D"] = new JObject { ["x"] = 1 };
        data.Objects["e2"] = record;
        var file = new SaveFile {
            FormatVersion = SaveFile.CurrentFormatVersion, Data = data,
            Metadata = new SaveMetadata { Slot = "quickSave", DisplayName = "Quick Save", GameVersion = "0", SavedAtUtc = DateTime.UtcNow }
        };
        Check((await f.Manager.Storage.WriteAsync("quickSave", SaveSerializer.Serialize(file, true))).Success, "Fixture write failed.");
        Check((await f.Manager.LoadAsync()).Success, "Load failed.");
        Check((await f.Open(() => f.Entity("e2", typeof(ValueSaver), typeof(ExtraSaver)))).Success, "Startup must succeed: " + f.Restored.ErrorMessage);
        Check(f.Find<ValueSaver>("e2").Value == 5 && f.Find<ExtraSaver>("e2").Value == 7, "Saved key restores, new key keeps its default.");
        Check(f.Manager.Collect().Success, "Collect failed.");
        var keys = f.Manager.Current.Objects["e2"].Components.Keys.OrderBy(k => k).ToArray();
        Check(keys.SequenceEqual(new[] { "ExtraSaver", "ValueSaver" }), "Stale key must drop on collect: " + string.Join(",", keys));
        return "PASS: missing keys keep defaults, extra keys drop on the next collect.";
    }

    public static async Task<string> DynamicRoundTrip() {
        await using var f = new Fixture();
        Check((await f.Open(null)).Success, "Startup failed.");
        var spawned = f.SaveScene.Spawn("cube", new Vector3(1, 2, 0), Quaternion.identity);
        var id = spawned.UniqueId;
        Check(spawned.IsDynamic && spawned.PrefabId == "cube" && !string.IsNullOrEmpty(id), "Spawn must assign a dynamic identity.");
        await UniTask.NextFrame();
        spawned.GetComponent<ValueSaver>().Value = 9;
        Check((await f.Manager.SaveAsync()).Success, "Save failed.");
        await f.Close();
        Check((await f.Manager.LoadAsync()).Success, "Load failed.");
        Check((await f.Open(null)).Success, "Reopen failed: " + f.Restored.ErrorMessage);
        var again = f.Find<SaveableEntity>(id);
        Check(again != null && again.PrefabId == "cube" && again.transform.position == new Vector3(1, 2, 0)
            && again.GetComponent<ValueSaver>().Value == 9, "Dynamic object must come back with its ID, prefab, pose and state.");
        again.MarkRemoved();
        Check((await f.Manager.SaveAsync()).Success, "Second save failed.");
        await f.Close();
        Check((await f.Manager.LoadAsync()).Success, "Second load failed.");
        Check((await f.Open(null)).Success, "Second reopen failed.");
        Check(f.Find<SaveableEntity>(id) == null && !f.Manager.Current.Objects.ContainsKey(id), "Removed dynamic object must be gone.");
        return "PASS: spawned object round-trips; MarkRemoved drops it from scene and save.";
    }

    public static async Task<string> StaticRemoval() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("static1", typeof(ValueSaver)))).Success, "Startup failed.");
        f.Find<SaveableEntity>("static1").MarkRemoved();
        Check(f.Manager.Collect().Success, "Collect failed.");
        Check(f.Manager.Current.Objects["static1"].Removed, "Collect must record removal.");
        Check((await f.Open(() => f.Entity("static1", typeof(ValueSaver)))).Success, "Reopen failed.");
        var entity = f.Find<SaveableEntity>("static1");
        Check(entity.IsRemoved && !entity.gameObject.activeSelf, "Removed scene object must stay disabled.");
        return "PASS: removed scene object is recorded and disabled on reopen.";
    }

    public static async Task<string> GlobalEntity() {
        await using var f = new Fixture();
        SaveableEntity Global() {
            var e = f.Entity("g", typeof(ValueSaver));
            SetField(e, "isGlobal", true);
            return e;
        }
        Check((await f.Open(() => Global())).Success, "Startup failed.");
        var entity = f.Find<SaveableEntity>("g");
        Check(entity.IsGlobal, "Entity must be global.");
        try {
            entity.MarkRemoved();
            throw new Exception("Global MarkRemoved must throw.");
        } catch (InvalidOperationException) { }
        entity.GetComponent<ValueSaver>().Value = 4;
        Check(f.Manager.Collect().Success, "Collect failed.");
        Check(f.Manager.Current.Objects["g"].Global, "Record must be global.");
        var second = await f.Open(() => Global(), Guid.NewGuid().ToString());
        Check(second.Success && f.Find<ValueSaver>("g").Value == 4, "Same global ID must restore in another scene: " + second.ErrorMessage);
        Check(f.Manager.Collect().Success, "Second scene collect failed.");
        return "PASS: global entity cannot be removed and is shared across scenes.";
    }

    public static async Task<string> BusyRejects() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("b", typeof(ValueSaver)))).Success, "Startup failed.");
        Check(f.Manager.Collect().Success, "Initial collect failed.");
        var before = f.Manager.Current;

        // A scene that has not finished startup.
        var pendingScene = SceneManager.CreateScene("SharkSavePending" + Guid.NewGuid().ToString("N"));
        SceneManager.SetActiveScene(pendingScene);
        var root = new GameObject("pending");
        root.SetActive(false);
        SetField(root.AddComponent<SharkSaveScene>(), "saveId", Guid.NewGuid().ToString());
        root.SetActive(true);
        Check(!f.Manager.Collect().Success, "Collect must fail before startup.");
        Check(!(await f.Manager.SaveAsync()).Success, "Save must fail before startup.");
        Check(!(await f.Manager.LoadAsync()).Success, "Load must fail before startup.");
        Check(ReferenceEquals(f.Manager.Current, before), "Rejected calls must not change the session.");
        SceneManager.SetActiveScene(f.Scene);
        await SceneManager.UnloadSceneAsync(pendingScene);

        // A save in flight.
        var gated = new GatedStorage(f.Manager.Storage);
        f.Manager.Storage = gated;
        var inFlight = f.Manager.SaveAsync();
        Check(f.Manager.IsBusy, "Manager must be busy during a save.");
        Check(!f.Manager.Collect().Success, "Collect must fail while saving.");
        Check(!(await f.Manager.SaveAsync()).Success, "Second save must fail while saving.");
        Check(!(await f.Manager.LoadAsync()).Success, "Load must fail while saving.");
        Check(!f.Manager.NewGame().Success, "NewGame must fail while saving.");
        Check(ReferenceEquals(f.Manager.Current, before), "Rejected calls must not change the session.");
        gated.Gate.TrySetResult();
        Check((await inFlight).Success && !f.Manager.IsBusy, "The gated save must finish.");
        Check(!ReferenceEquals(f.Manager.Current, before), "Finished save must replace the session.");
        return "PASS: collect/save/load/new game rejected during startup and in-flight save.";
    }

    public static async Task<string> TransitionReason() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("t", typeof(ReasonSaver)))).Success, "Startup failed.");
        Check(f.Manager.CollectForSceneChange().Success, "Collect for scene change failed.");
        Check((await f.Open(() => f.Entity("t", typeof(ReasonSaver)))).Success, "Transition open failed.");
        Check(f.Find<ReasonSaver>("t").Seen == RestoreReason.SceneTransition, "Restore must see SceneTransition, saw " + f.Find<ReasonSaver>("t").Seen);
        Check(f.Manager.RestoreReason == RestoreReason.None, "Reason must reset after the scene restores.");
        Check((await f.Manager.SaveAsync()).Success, "Save failed.");
        Check((await f.Manager.LoadAsync()).Success, "Load failed.");
        Check((await f.Open(() => f.Entity("t", typeof(ReasonSaver)))).Success, "Load open failed.");
        Check(f.Find<ReasonSaver>("t").Seen == RestoreReason.LoadedGame, "Restore must see LoadedGame, saw " + f.Find<ReasonSaver>("t").Seen);
        return "PASS: restore sees SceneTransition after scene change and LoadedGame after load.";
    }

    public static async Task<string> FailedValidationKeepsSession() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("v", typeof(ValueSaver)))).Success, "Startup failed.");
        Check((await f.Manager.SaveAsync()).Success, "Initial save failed.");
        var path = Path.Combine(f.Directory, "quickSave.json");
        var fileBefore = File.ReadAllText(path);
        var before = f.Manager.Current;
        f.Find<ValueSaver>("v").Value = 11;
        f.Manager.Validator = new FailingValidator();
        Result reported = null;
        void OnSaved(Result r) => reported = r;
        f.Manager.Saved += OnSaved;
        var result = await f.Manager.SaveAsync();
        f.Manager.Saved -= OnSaved;
        Check(!result.Success && result.ErrorMessage.Contains("rejected by test"), "Save must fail with the validator message.");
        Check(reported != null && !reported.Success, "Saved event must report the failure.");
        Check(ReferenceEquals(f.Manager.Current, before) && File.ReadAllText(path) == fileBefore, "Session and file must not change.");
        Check(!(await f.Manager.LoadAsync()).Success && ReferenceEquals(f.Manager.Current, before), "Load must also run the validator.");
        Check(!f.Manager.Collect().Success && ReferenceEquals(f.Manager.Current, before), "Collect must not change the session on failure.");
        f.Manager.Validator = null;
        // An invalid slot name makes the write fail after validation passed.
        Check(!(await f.Manager.SaveAsync("bad/slot")).Success && ReferenceEquals(f.Manager.Current, before), "Write failure must not change the session.");
        Check(f.Manager.Collect().Success && !ReferenceEquals(f.Manager.Current, before), "Collect must replace the session on success.");
        return "PASS: failed validation or write leaves session and file unchanged.";
    }

    public static async Task<string> ListSkipsCorruptSlots() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("l", typeof(ValueSaver)))).Success, "Startup failed.");
        Check((await f.Manager.SaveAsync()).Success && (await f.Manager.SaveAsync("second")).Success, "Saves failed.");
        File.WriteAllText(Path.Combine(f.Directory, "bad.json"), "{");
        var old = JObject.Parse(File.ReadAllText(Path.Combine(f.Directory, "quickSave.json")));
        old["formatVersion"] = 2;
        File.WriteAllText(Path.Combine(f.Directory, "old.json"), old.ToString());
        File.WriteAllText(Path.Combine(f.Directory, "renamed.json"), File.ReadAllText(Path.Combine(f.Directory, "second.json")));
        File.WriteAllText(Path.Combine(f.Directory, "x.json.tmp"), "{");
        var list = await f.Manager.ListAsync();
        var slots = list.Value?.Select(m => m.Slot).OrderBy(s => s).ToArray() ?? Array.Empty<string>();
        Check(list.Success && slots.SequenceEqual(new[] { "quickSave", "second" }), "Only valid slots must be listed: " + string.Join(",", slots));
        Check(!(await f.Manager.LoadAsync("bad")).Success && !(await f.Manager.LoadAsync("old")).Success, "Corrupt slots must fail to load.");
        Check((await f.Manager.DeleteAsync("second")).Success && (await f.Manager.ListAsync()).Value.Count == 1, "Delete must remove the slot.");
        return "PASS: corrupt, old-version, renamed and .tmp files are skipped; their load fails.";
    }

    // --- Task 5: ready-made savers (no scene or manager needed) ---

    private static void SaverRoundTrip(Component from, Component to) {
        var source = (ISavable)from;
        var target = (ISavable)to;
        var json = SaveSerializer.ToToken(source.CaptureState()).ToString();
        Check(!json.Contains("$type") && !json.Contains("\"normalized\"") && !json.Contains("\"magnitude\""), "Saver JSON must be plain data: " + json);
        target.RestoreState(SaveSerializer.FromToken(JToken.Parse(json), target.StateType));
    }

    private static T NewSaver<T>(string name, params (string field, object value)[] fields) where T : Component {
        var go = new GameObject("SharkSaveSaverCheck_" + name);
        var saver = go.AddComponent<T>();
        foreach (var (field, value) in fields) SetField(saver, field, value);
        return saver;
    }

    private static void DestroySaverObjects() {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (go != null && go.name.StartsWith("SharkSaveSaverCheck_")) Object.DestroyImmediate(go);
    }

    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.001f;
    private static bool Near(Quaternion a, Quaternion b) => Quaternion.Angle(a, b) < 0.01f;

    public static string TransformSaverRoundTrip() {
        Check(Application.isPlaying, "Run in Play Mode.");
        try {
            var a = NewSaver<TransformSaver>("a");
            a.transform.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 0, 45));
            a.transform.localScale = new Vector3(2, 2, 2);
            var b = NewSaver<TransformSaver>("b");
            SaverRoundTrip(a, b);
            Check(Near(b.transform.position, a.transform.position) && Near(b.transform.rotation, a.transform.rotation),
                "Position and rotation must restore.");
            Check(b.transform.localScale == Vector3.one, "Scale must not restore unless saveScale is set.");

            var rotated = NewSaver<TransformSaver>("c", ("saveRotation", false));
            rotated.transform.rotation = Quaternion.Euler(0, 0, 30);
            var unrotated = NewSaver<TransformSaver>("c2", ("saveRotation", false));
            SaverRoundTrip(rotated, unrotated);
            Check(unrotated.transform.rotation == Quaternion.identity, "Rotation must not restore when saveRotation is off.");

            var scaledA = NewSaver<TransformSaver>("d", ("saveScale", true));
            scaledA.transform.localScale = new Vector3(2, 2, 2);
            var scaledB = NewSaver<TransformSaver>("e", ("saveScale", true));
            SaverRoundTrip(scaledA, scaledB);
            Check(scaledB.transform.localScale == new Vector3(2, 2, 2), "Scale must restore with saveScale.");

            var parentA = new GameObject("SharkSaveSaverCheck_pa").transform;
            parentA.SetPositionAndRotation(new Vector3(10, 0, 0), Quaternion.Euler(0, 0, 90));
            var parentB = new GameObject("SharkSaveSaverCheck_pb").transform;
            parentB.position = new Vector3(-5, 0, 0);
            var localA = NewSaver<TransformSaver>("f", ("space", Space.Self));
            localA.transform.SetParent(parentA, false);
            localA.transform.localPosition = new Vector3(1, 1, 0);
            localA.transform.localRotation = Quaternion.Euler(0, 0, 10);
            var localB = NewSaver<TransformSaver>("g", ("space", Space.Self));
            localB.transform.SetParent(parentB, false);
            SaverRoundTrip(localA, localB);
            Check(Near(localB.transform.localPosition, new Vector3(1, 1, 0)) && Near(localB.transform.localRotation, Quaternion.Euler(0, 0, 10)),
                "Local space must restore local values under another parent.");
            return "PASS: TransformSaver restores position/rotation, scale only when flagged, local space under a new parent.";
        } finally { DestroySaverObjects(); }
    }

    public static string Rigidbody2DRoundTrip() {
        Check(Application.isPlaying, "Run in Play Mode.");
        try {
            Rigidbody2D Body(Component c) {
                var rb = c.GetComponent<Rigidbody2D>();
                rb.gravityScale = 0;
                return rb;
            }
            var a = NewSaver<Rigidbody2DSaver>("a", ("savePose", true));
            var ra = Body(a);
            ra.position = new Vector2(5, 5);
            ra.rotation = 30;
            ra.linearVelocity = new Vector2(3, -1);
            ra.angularVelocity = 90;
            ra.bodyType = RigidbodyType2D.Kinematic;
            ra.simulated = false;
            var b = NewSaver<Rigidbody2DSaver>("b", ("savePose", true));
            var rb2 = Body(b);
            SaverRoundTrip(a, b);
            Check(rb2.linearVelocity == new Vector2(3, -1) && Mathf.Approximately(rb2.angularVelocity, 90), "Velocities must restore.");
            Check(rb2.position == new Vector2(5, 5) && Mathf.Approximately(rb2.rotation, 30), "Pose must restore through the body.");
            Check(rb2.bodyType == RigidbodyType2D.Dynamic && rb2.simulated, "Body type and simulated must not restore unless flagged.");

            var flagged = NewSaver<Rigidbody2DSaver>("a2", ("saveBodyType", true), ("saveSimulated", true));
            var rf = Body(flagged);
            rf.bodyType = RigidbodyType2D.Kinematic;
            rf.simulated = false;
            var c = NewSaver<Rigidbody2DSaver>("c", ("saveBodyType", true), ("saveSimulated", true));
            var rc = Body(c);
            SaverRoundTrip(flagged, c);
            Check(rc.bodyType == RigidbodyType2D.Kinematic && !rc.simulated, "Body type and simulated must restore when flagged.");
            Check(rc.position == Vector2.zero, "Pose must not restore without savePose.");
            return "PASS: Rigidbody2DSaver restores velocities always, pose/body type/simulated only when flagged.";
        } finally { DestroySaverObjects(); }
    }

    public static string RigidbodyRoundTrip() {
        Check(Application.isPlaying, "Run in Play Mode.");
        try {
            Rigidbody Body(Component c) {
                var rb = c.GetComponent<Rigidbody>();
                rb.useGravity = false;
                return rb;
            }
            var a = NewSaver<RigidbodySaver>("a", ("savePose", true));
            var ra = Body(a);
            ra.position = new Vector3(5, 5, 5);
            ra.rotation = Quaternion.Euler(0, 45, 0);
            ra.linearVelocity = new Vector3(3, -1, 2);
            ra.angularVelocity = new Vector3(0, 0, 1);
            var b = NewSaver<RigidbodySaver>("b", ("savePose", true));
            var rb3 = Body(b);
            SaverRoundTrip(a, b);
            Check(Near(rb3.linearVelocity, new Vector3(3, -1, 2)) && Near(rb3.angularVelocity, new Vector3(0, 0, 1)), "Velocities must restore.");
            Check(Near(rb3.position, new Vector3(5, 5, 5)) && Near(rb3.rotation, Quaternion.Euler(0, 45, 0)), "Pose must restore through the body.");

            ra.isKinematic = true;
            var c = NewSaver<RigidbodySaver>("c");
            var rc = Body(c);
            SaverRoundTrip(a, c);
            Check(!rc.isKinematic, "isKinematic must not restore unless flagged.");
            var flagged = NewSaver<RigidbodySaver>("a2", ("saveIsKinematic", true));
            Body(flagged).isKinematic = true;
            var d = NewSaver<RigidbodySaver>("d", ("saveIsKinematic", true));
            var rd = Body(d);
            SaverRoundTrip(flagged, d);
            Check(rd.isKinematic && rd.position == Vector3.zero, "isKinematic must restore when flagged; pose only with savePose.");
            return "PASS: RigidbodySaver restores velocities always, pose/isKinematic only when flagged.";
        } finally { DestroySaverObjects(); }
    }

    public static string AnimatorRoundTrip() {
        Check(Application.isPlaying, "Run in Play Mode.");
        var paramController = new UnityEditor.Animations.AnimatorController { name = "SharkSaveCheckParams" };
        try {
            var trap = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Peaks_Animator.controller");
            Check(trap != null, "Trap controller is missing.");
            Animator Make(Component c, RuntimeAnimatorController controller) {
                var animator = c.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                return animator;
            }
            var a = NewSaver<AnimatorSaver>("a", ("saveSpeed", true));
            var aa = Make(a, trap);
            aa.Play("Trap_Activate", 0, 0.5f);
            aa.speed = 0.5f;
            aa.Update(0);
            var before = aa.GetCurrentAnimatorStateInfo(0);
            var b = NewSaver<AnimatorSaver>("b", ("saveSpeed", true));
            var ab = Make(b, trap);
            ab.Update(0);
            SaverRoundTrip(a, b);
            var after = ab.GetCurrentAnimatorStateInfo(0);
            Check(after.fullPathHash == before.fullPathHash, "Animator state must restore.");
            Check(Mathf.Abs(after.normalizedTime - before.normalizedTime) < 0.01f, $"Normalized time {after.normalizedTime} != {before.normalizedTime}.");
            Check(Mathf.Approximately(ab.speed, 0.5f), "Speed must restore when flagged.");

            paramController.AddLayer("Base");
            paramController.AddParameter("flag", AnimatorControllerParameterType.Bool);
            paramController.AddParameter("amount", AnimatorControllerParameterType.Float);
            paramController.AddParameter("count", AnimatorControllerParameterType.Int);
            paramController.AddParameter("fire", AnimatorControllerParameterType.Trigger);
            paramController.layers[0].stateMachine.AddState("Idle");
            var p = NewSaver<AnimatorSaver>("p");
            var ap = Make(p, paramController);
            ap.SetBool("flag", true);
            ap.SetFloat("amount", 0.75f);
            ap.SetInteger("count", 3);
            ap.SetTrigger("fire");
            var q = NewSaver<AnimatorSaver>("q");
            var aq = Make(q, paramController);
            SaverRoundTrip(p, q);
            Check(aq.GetBool("flag") && Mathf.Approximately(aq.GetFloat("amount"), 0.75f) && aq.GetInteger("count") == 3,
                "Bool, float and int parameters must restore.");
            Check(!aq.GetBool("fire"), "Triggers must not be saved.");

            var empty = NewSaver<AnimatorSaver>("empty");
            SaverRoundTrip(empty, empty);
            SaverRoundTrip(p, empty);
            return "PASS: AnimatorSaver restores state hash/time, speed and parameters; skips triggers and controller-less animators.";
        } finally {
            DestroySaverObjects();
            Object.DestroyImmediate(paramController);
        }
    }

    public static async Task<string> SaversInScene() {
        await using var f = new Fixture();
        Check((await f.Open(() => f.Entity("moved", typeof(TransformSaver)))).Success, "Startup failed: " + f.Restored.ErrorMessage);
        f.Find<TransformSaver>("moved").transform.position = new Vector3(4, 5, 0);
        Check((await f.Manager.SaveAsync()).Success, "Save failed.");
        Check((await f.Manager.LoadAsync()).Success, "Load failed.");
        Check((await f.Open(() => f.Entity("moved", typeof(TransformSaver)))).Success, "Reopen failed.");
        Check(f.Find<TransformSaver>("moved").transform.position == new Vector3(4, 5, 0), "TransformSaver must work through SaveableEntity.");
        return "PASS: SaveableEntity + TransformSaver quick start round-trips.";
    }
}
