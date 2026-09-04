using UnityEngine;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Enemies
{
    public class SpikesWeakPointDamageable : MonoBehaviour, ISwordDamageable
    {
        [SerializeField] private NetworkHealth health;
        [SerializeField] private bool vulnerable;

        private void Awake()
        {
            if (health == null)
                health = GetComponentInParent<NetworkHealth>();
        }

        public void SetVulnerable(bool value) => vulnerable = value;
        public bool IsDestroyed => health == null || health.IsDead;
        public int DamageTargetId => health != null ? health.DamageTargetId : GetInstanceID();
        public Transform DamageTransform => transform;
        public Object DamageDebugContext => this;
        public string DamageDisplayName => "Spikes Demon Weak Point";

        public void MasterTakeDamage(int damage)
        {
            if (vulnerable && health != null)
                health.MasterTakeWeakPointDamage(damage);
        }
    }
}
