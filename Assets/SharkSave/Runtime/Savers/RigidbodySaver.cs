using UnityEngine;

namespace SharkSave {
    [RequireComponent(typeof(Rigidbody)), AddComponentMenu("SharkSave/Rigidbody Saver")]
    public sealed class RigidbodySaver : SaveableBehaviour<RigidbodySaver.State> {
        public sealed class State {
            public Vector3 linearVelocity;
            public Vector3 angularVelocity;
            public Vector3? position;
            public Quaternion? rotation;
            public bool? isKinematic;
        }

        [SerializeField, Tooltip("Position and rotation through the body. Pick this or TransformSaver.")] private bool savePose;
        [SerializeField] private bool saveIsKinematic;
        private Rigidbody _body;

        private Rigidbody Body => _body != null ? _body : _body = GetComponent<Rigidbody>();

        protected override State Capture() => new() {
            linearVelocity = Body.linearVelocity,
            angularVelocity = Body.angularVelocity,
            position = savePose ? Body.position : null,
            rotation = savePose ? Body.rotation : null,
            isKinematic = saveIsKinematic ? Body.isKinematic : null
        };

        protected override void Restore(State state) {
            if (saveIsKinematic && state.isKinematic is { } kinematic) Body.isKinematic = kinematic;
            if (savePose && state.position is { } position) Body.position = position;
            if (savePose && state.rotation is { } rotation) Body.rotation = rotation;
            // Kinematic bodies do not accept velocities.
            if (Body.isKinematic) return;
            Body.linearVelocity = state.linearVelocity;
            Body.angularVelocity = state.angularVelocity;
        }
    }
}
