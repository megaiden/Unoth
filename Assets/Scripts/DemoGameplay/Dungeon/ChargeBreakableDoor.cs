using Photon.Pun;
using UnityEngine;
using UnityEngine.AI;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Dungeon
{
    // Explicit opt-in adapter. A Damageable layer by itself grants no permission.
    // Existing ISwordDamageable owns all durability, destruction art and audio.
    [DisallowMultipleComponent]
    public sealed class ChargeBreakableDoor : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour durabilitySource;
        [SerializeField] private Collider blockingCollider;
        [SerializeField] private NavMeshObstacle navigationBlocker;
        private ISwordDamageable Durability => durabilitySource as ISwordDamageable;
        private void OnEnable() => Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.RegisterMechanism(this);
        public bool CanReceiveCharge(Collider contact) => isActiveAndEnabled &&
            contact != null && contact == blockingCollider && contact.enabled && !contact.isTrigger &&
            contact.gameObject.layer == LayerMask.NameToLayer("Damageable") &&
            Durability != null && !Durability.IsDestroyed;

        public bool MasterChargeImpact(Collider contact, int damage)
        {
            if ((PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient) || damage <= 0 || !CanReceiveCharge(contact)) return false;
            Durability.MasterTakeDamage(damage);
            ApplyBrokenState();
            return true;
        }
        private void LateUpdate() => ApplyBrokenState();
        private void ApplyBrokenState()
        {
            // Runs on replicas too after their existing durability packet arrives.
            if (Durability == null || !Durability.IsDestroyed) return;
            if (blockingCollider != null) blockingCollider.enabled = false;
            if (navigationBlocker != null) navigationBlocker.enabled = false;
        }
    }
}
