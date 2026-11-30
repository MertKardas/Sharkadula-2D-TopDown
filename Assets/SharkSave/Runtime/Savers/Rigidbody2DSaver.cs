using UnityEngine;

namespace SharkSave {
    [RequireComponent(typeof(Rigidbody2D)), AddComponentMenu("SharkSave/Rigidbody 2D Saver")]
    public sealed class Rigidbody2DSaver : SaveableBehaviour<Rigidbody2DSaver.State> {
        public sealed class State {
            public Vector2 linearVelocity;
            public float angularVelocity;
            public Vector2? position;
            public float? rotation;
            public RigidbodyType2D? bodyType;
            public bool? simulated;
        }

        [SerializeField, Tooltip("Position and rotation through the body. Pick this or TransformSaver.")] private bool savePose;
        [SerializeField] private bool saveBodyType;
        [SerializeField] private bool saveSimulated;
        private Rigidbody2D _body;

        private Rigidbody2D Body => _body != null ? _body : _body = GetComponent<Rigidbody2D>();

        protected override State Capture() => new() {
            linearVelocity = Body.linearVelocity,
            angularVelocity = Body.angularVelocity,
            position = savePose ? Body.position : null,
            rotation = savePose ? Body.rotation : null,
            bodyType = saveBodyType ? Body.bodyType : null,
            simulated = saveSimulated ? Body.simulated : null
        };

        protected override void Restore(State state) {
            if (saveBodyType && state.bodyType is { } bodyType) Body.bodyType = bodyType;
            if (saveSimulated && state.simulated is { } simulated) Body.simulated = simulated;
            if (savePose && state.position is { } position) Body.position = position;
            if (savePose && state.rotation is { } rotation) Body.rotation = rotation;
            Body.linearVelocity = state.linearVelocity;
            Body.angularVelocity = state.angularVelocity;
        }
    }
}
