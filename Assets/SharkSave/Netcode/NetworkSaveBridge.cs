#if SHARKSAVE_NETCODE
using Unity.Netcode;
using UnityEngine;

namespace SharkSave.Netcode {
    // Connects a SaveableEntity to Netcode for GameObjects. The host saves and restores; clients get state from the network.
    [RequireComponent(typeof(SaveableEntity), typeof(NetworkObject))]
    [DisallowMultipleComponent, AddComponentMenu("SharkSave/Network Save Bridge")]
    public sealed class NetworkSaveBridge : NetworkBehaviour {
        private SaveableEntity _entity;

        // Call once at startup: offline play and the host are the save authority, clients are not.
        public static void UseServerAuthority(SharkSaveManager manager) {
            manager.IsAuthority = () => {
                var network = NetworkManager.Singleton;
                return network == null || !network.IsListening || network.IsServer;
            };
        }

        private void Awake() => _entity = GetComponent<SaveableEntity>();

        // SaveableEntity restores earlier in Start (order -4000), so restored NetworkVariable values ship with the spawn.
        private void Start() {
            var network = NetworkManager.Singleton;
            if (_entity.IsDynamic && !IsSpawned && network != null && network.IsServer) NetworkObject.Spawn();
        }

        // MarkRemoved deactivates the object; mirror that removal to clients. Scene objects stay as disabled copies.
        private void OnDisable() {
            if (_entity != null && _entity.IsRemoved && IsServer && IsSpawned) NetworkObject.Despawn(_entity.IsDynamic);
        }
    }
}
#endif
