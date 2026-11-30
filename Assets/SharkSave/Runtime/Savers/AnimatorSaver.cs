using System.Collections.Generic;
using UnityEngine;

namespace SharkSave {
    [RequireComponent(typeof(Animator)), AddComponentMenu("SharkSave/Animator Saver")]
    public sealed class AnimatorSaver : SaveableBehaviour<AnimatorSaver.State> {
        public sealed class State {
            public List<Layer> layers = new();
            public List<Parameter> parameters;
            public float? speed;
        }

        public sealed class Layer {
            public int stateHash;
            public float normalizedTime;
            public float? weight;
        }

        public sealed class Parameter {
            public string name;
            public AnimatorControllerParameterType type;
            public double value;
        }

        [SerializeField, Tooltip("Float, int and bool parameters; triggers are never saved.")] private bool saveParameters = true;
        [SerializeField] private bool saveLayerWeights;
        [SerializeField] private bool saveSpeed;
        private Animator _animator;

        private Animator Animator => _animator != null ? _animator : _animator = GetComponent<Animator>();
        private bool Usable => Animator.runtimeAnimatorController != null && Animator.isActiveAndEnabled;

        protected override State Capture() {
            var state = new State { speed = saveSpeed ? Animator.speed : null };
            if (!Usable) return state;
            for (int i = 0; i < Animator.layerCount; i++) {
                var info = Animator.GetCurrentAnimatorStateInfo(i);
                state.layers.Add(new Layer {
                    stateHash = info.fullPathHash,
                    normalizedTime = info.normalizedTime,
                    weight = saveLayerWeights ? Animator.GetLayerWeight(i) : null
                });
            }
            if (!saveParameters) return state;
            state.parameters = new List<Parameter>();
            foreach (var parameter in Animator.parameters) {
                double value = parameter.type switch {
                    AnimatorControllerParameterType.Float => Animator.GetFloat(parameter.nameHash),
                    AnimatorControllerParameterType.Int => Animator.GetInteger(parameter.nameHash),
                    AnimatorControllerParameterType.Bool => Animator.GetBool(parameter.nameHash) ? 1 : 0,
                    _ => double.NaN
                };
                if (!double.IsNaN(value)) state.parameters.Add(new Parameter { name = parameter.name, type = parameter.type, value = value });
            }
            return state;
        }

        protected override void Restore(State state) {
            if (saveSpeed && state.speed is { } speed) Animator.speed = speed;
            if (!Usable) return;
            if (saveParameters && state.parameters != null)
                foreach (var parameter in state.parameters) {
                    switch (parameter.type) {
                        case AnimatorControllerParameterType.Float: Animator.SetFloat(parameter.name, (float)parameter.value); break;
                        case AnimatorControllerParameterType.Int: Animator.SetInteger(parameter.name, (int)parameter.value); break;
                        case AnimatorControllerParameterType.Bool: Animator.SetBool(parameter.name, parameter.value != 0); break;
                    }
                }
            for (int i = 0; i < state.layers.Count && i < Animator.layerCount; i++) {
                var layer = state.layers[i];
                if (saveLayerWeights && layer.weight is { } weight && i > 0) Animator.SetLayerWeight(i, weight);
                if (Animator.HasState(i, layer.stateHash)) Animator.Play(layer.stateHash, i, layer.normalizedTime);
            }
            Animator.Update(0);
        }
    }
}
