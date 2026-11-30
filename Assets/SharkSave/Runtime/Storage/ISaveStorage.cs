using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace SharkSave {
    // Works on serialized text so wrappers (encryption, compression, cloud) can decorate any storage.
    public interface ISaveStorage {
        UniTask<Result> WriteAsync(string slot, string json);
        UniTask<Result<string>> ReadAsync(string slot);
        UniTask<Result> DeleteAsync(string slot);
        UniTask<Result<IReadOnlyList<string>>> ListSlotsAsync();
    }
}
