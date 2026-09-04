using UnityEngine;

namespace Unoth.DemoGameplay.Combat
{
    /// <summary>
    /// Target that can receive the authoritative damage produced by a sword impact.
    /// </summary>
    public interface ISwordDamageable
    {
        bool IsDestroyed { get; }
        int DamageTargetId { get; }
        Transform DamageTransform { get; }
        Object DamageDebugContext { get; }
        string DamageDisplayName { get; }

        void MasterTakeDamage(int damage);
    }
}
