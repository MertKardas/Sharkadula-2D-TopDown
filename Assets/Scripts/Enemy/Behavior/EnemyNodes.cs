using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;
using Action = Unity.Behavior.Action;

// These are Actions, not Conditions: Behavior Bridge cannot attach conditions to a node yet,
// so range checks return Success/Failure and the graph branches with Try In Order.

[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Is Target In Range", story: "[Target] is within [Range] of [Agent]", category: "Action/Enemy", id: "be2b70543b62437395faa58633f4e91b")]
public partial class IsTargetInRangeAction : Action {
    [SerializeReference] public BlackboardVariable<GameObject> Agent;
    [SerializeReference] public BlackboardVariable<GameObject> Target;
    [SerializeReference] public BlackboardVariable<float> Range;

    protected override Status OnStart() {
        if (Agent.Value == null || Target.Value == null) return Status.Failure;
        float distance = Vector2.Distance(Agent.Value.transform.position, Target.Value.transform.position);
        return distance <= Range.Value ? Status.Success : Status.Failure;
    }
}

[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Chase Target", story: "[Agent] chases [Target]", category: "Action/Enemy", id: "cb7a5e56fd3f44a597ebb1468b86e103")]
public partial class ChaseTargetAction : Action {
    [SerializeReference] public BlackboardVariable<GameObject> Agent;
    [SerializeReference] public BlackboardVariable<GameObject> Target;

    // Sets the destination and succeeds at once, so the graph re-checks ranges every frame.
    protected override Status OnStart() {
        if (Agent.Value == null || Target.Value == null) return Status.Failure;
        Agent.Value.GetComponent<EnemyMovement>().MoveToPosition(Target.Value.transform.position);
        return Status.Success;
    }
}

[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Attack Target", story: "[Agent] hits [Target] for [Damage]", category: "Action/Enemy", id: "2ce7f9e3b3a7463fa9dc9f004086ab83")]
public partial class AttackTargetAction : Action {
    [SerializeReference] public BlackboardVariable<GameObject> Agent;
    [SerializeReference] public BlackboardVariable<GameObject> Target;
    [SerializeReference] public BlackboardVariable<int> Damage;

    protected override Status OnStart() {
        if (Agent.Value == null || Target.Value == null) return Status.Failure;
        Agent.Value.GetComponent<EnemyMovement>().StopMovement();
        var damageable = Target.Value.GetComponentInChildren<IDamageable>();
        if (damageable == null) return Status.Failure;
        damageable.TakeDamage(Damage.Value);
        return Status.Success;
    }
}

[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Patrol Step", story: "[Agent] wanders within [Radius] of its start", category: "Action/Enemy", id: "5fcb4c455f0f447eb6004b5096d26c67")]
public partial class PatrolStepAction : Action {
    [SerializeReference] public BlackboardVariable<GameObject> Agent;
    [SerializeReference] public BlackboardVariable<float> Radius;

    Vector3 _home;
    bool _hasHome;

    // Picks a new random point once the last one is reached; succeeds at once either way.
    protected override Status OnStart() {
        if (Agent.Value == null) return Status.Failure;
        if (!_hasHome) {
            _home = Agent.Value.transform.position;
            _hasHome = true;
        }
        var movement = Agent.Value.GetComponent<EnemyMovement>();
        if (movement.HasReachedDestination())
            movement.MoveToPosition(_home + (Vector3)(UnityEngine.Random.insideUnitCircle * Radius.Value));
        return Status.Success;
    }
}
