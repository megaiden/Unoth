using System.Collections.Generic;
using UnityEngine;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Enemies
{
    [DisallowMultipleComponent]
    public class MotherSpiderAura : MonoBehaviour
    {
        private static readonly HashSet<MotherSpiderAura> Active =
            new HashSet<MotherSpiderAura>();
        [Min(0.5f)] [SerializeField] private float courageRadius = 7f;
        private NetworkHealth health;

        private void Awake() => health = GetComponent<NetworkHealth>();
        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);
        private void OnDestroy() => Active.Remove(this);

        public static bool Protects(Vector3 position)
        {
            foreach (MotherSpiderAura aura in Active)
            {
                if (aura == null || (aura.health != null && aura.health.IsDead))
                    continue;
                if ((aura.transform.position - position).sqrMagnitude <=
                    aura.courageRadius * aura.courageRadius)
                    return true;
            }
            return false;
        }

        public static bool TryFindProtector(Vector3 position, out MotherSpiderAura protector)
        {
            protector = null;
            float nearest = float.MaxValue;
            foreach (MotherSpiderAura aura in Active)
            {
                if (aura == null || (aura.health != null && aura.health.IsDead))
                    continue;
                float distance = (aura.transform.position - position).sqrMagnitude;
                if (distance <= aura.courageRadius * aura.courageRadius && distance < nearest)
                {
                    nearest = distance;
                    protector = aura;
                }
            }
            return protector != null;
        }
    }
}
