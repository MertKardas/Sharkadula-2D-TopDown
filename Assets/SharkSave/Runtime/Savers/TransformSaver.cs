using UnityEngine;

namespace SharkSave {
    [AddComponentMenu("SharkSave/Transform Saver")]
    public sealed class TransformSaver : SaveableBehaviour<TransformSaver.State> {
        public sealed class State {
            public Vector3 position;
            public Quaternion? rotation;
            public Vector3? scale;
        }

        [SerializeField] private bool saveRotation = true;
        [SerializeField, Tooltip("Always the local scale.")] private bool saveScale;
        [SerializeField, Tooltip("Self saves localPosition/localRotation.")] private Space space = Space.World;

        protected override State Capture() {
            bool local = space == Space.Self;
            return new State {
                position = local ? transform.localPosition : transform.position,
                rotation = saveRotation ? local ? transform.localRotation : transform.rotation : null,
                scale = saveScale ? transform.localScale : null
            };
        }

        protected override void Restore(State state) {
            bool local = space == Space.Self;
            if (local) transform.localPosition = state.position;
            else transform.position = state.position;
            if (saveRotation && state.rotation is { } rotation) {
                if (local) transform.localRotation = rotation;
                else transform.rotation = rotation;
            }
            if (saveScale && state.scale is { } scale) transform.localScale = scale;
        }
    }
}
