using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cysharp.Threading.Tasks;

namespace SharkSave {
    // Synchronous main-thread I/O: saves are small and WebGL has no thread pool.
    public sealed class FileSaveStorage : ISaveStorage {
        private const string Extension = ".json";
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        public FileSaveStorage(string directory) {
            Directory = Path.GetFullPath(directory);
        }

        public string Directory { get; }

        private string PathFor(string slot) {
            if (string.IsNullOrWhiteSpace(slot) || slot == "." || slot == ".."
                || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || slot.Contains('/') || slot.Contains('\\') || Path.IsPathRooted(slot))
                throw new ArgumentException($"Invalid save slot name '{slot}'.");
            return Path.Combine(Directory, slot + Extension);
        }

        public UniTask<Result> WriteAsync(string slot, string json) {
            string temp = null;
            try {
                if (json == null) throw new ArgumentNullException(nameof(json));
                var target = PathFor(slot);
                temp = target + ".tmp";
                System.IO.Directory.CreateDirectory(Directory);
                File.WriteAllText(temp, json, Utf8);
                // The old file stays intact until the new one is fully written.
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
                return UniTask.FromResult(Result.Ok());
            } catch (Exception error) {
                try {
                    if (temp != null && File.Exists(temp)) File.Delete(temp);
                } catch (Exception) {
                    // The listing ignores .tmp files, so a leftover is harmless.
                }
                return UniTask.FromResult(Result.Fail("Save write failed: " + error.Message));
            }
        }

        public UniTask<Result<string>> ReadAsync(string slot) {
            try {
                var path = PathFor(slot);
                if (!File.Exists(path)) return UniTask.FromResult(Result<string>.Fail($"Save slot '{slot}' was not found."));
                return UniTask.FromResult(Result<string>.Ok(File.ReadAllText(path, Utf8)));
            } catch (Exception error) {
                return UniTask.FromResult(Result<string>.Fail("Save read failed: " + error.Message));
            }
        }

        public UniTask<Result> DeleteAsync(string slot) {
            try {
                var path = PathFor(slot);
                if (!File.Exists(path)) return UniTask.FromResult(Result.Fail($"Save slot '{slot}' was not found."));
                File.Delete(path);
                return UniTask.FromResult(Result.Ok());
            } catch (Exception error) {
                return UniTask.FromResult(Result.Fail("Save delete failed: " + error.Message));
            }
        }

        public UniTask<Result<IReadOnlyList<string>>> ListSlotsAsync() {
            try {
                if (!System.IO.Directory.Exists(Directory))
                    return UniTask.FromResult(Result<IReadOnlyList<string>>.Ok(Array.Empty<string>()));
                IReadOnlyList<string> slots = System.IO.Directory.GetFiles(Directory, "*" + Extension)
                    .Where(path => string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFileNameWithoutExtension)
                    .OrderBy(slot => slot, StringComparer.Ordinal)
                    .ToList();
                return UniTask.FromResult(Result<IReadOnlyList<string>>.Ok(slots));
            } catch (Exception error) {
                return UniTask.FromResult(Result<IReadOnlyList<string>>.Fail("Could not list saves: " + error.Message));
            }
        }
    }
}
