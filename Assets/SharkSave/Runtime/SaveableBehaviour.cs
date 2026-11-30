using System;
using UnityEngine;

namespace SharkSave {
    public abstract class SaveableBehaviour<TState> : MonoBehaviour, ISavable {
        [SerializeField, Tooltip("Empty uses the class name. Set it when one GameObject has two components of this type.")]
        private string saveKey;

        public string SaveKey => string.IsNullOrEmpty(saveKey) ? GetType().Name : saveKey;
        public Type StateType => typeof(TState);

        object ISavable.CaptureState() => Capture();
        void ISavable.RestoreState(object state) => Restore((TState)state);

        protected abstract TState Capture();
        protected abstract void Restore(TState state);
    }
}
