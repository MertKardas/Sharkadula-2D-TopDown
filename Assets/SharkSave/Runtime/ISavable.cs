using System;

namespace SharkSave {
    // One saved component of a SaveableEntity. SaveKey must be unique on its GameObject and stable across versions.
    public interface ISavable {
        string SaveKey { get; }
        Type StateType { get; }
        object CaptureState();
        void RestoreState(object state);
    }
}
