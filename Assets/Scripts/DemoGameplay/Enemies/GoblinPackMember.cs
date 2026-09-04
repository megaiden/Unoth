using System.Collections.Generic;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public class GoblinPackMember : MonoBehaviour
    {
        private static readonly HashSet<GoblinPackMember> Members =
            new HashSet<GoblinPackMember>();
        [Min(0.5f)] [SerializeField] private float alertRadius = 7f;
        private EnemyAIController ai;

        private void Awake() => ai = GetComponent<EnemyAIController>();
        private void OnEnable() => Members.Add(this);
        private void OnDisable() => Members.Remove(this);
        private void OnDestroy() => Members.Remove(this);

        public void MasterAlertNearby(PlayerHealth target)
        {
            if (target == null)
                return;
            foreach (GoblinPackMember member in Members)
            {
                if (member == null || member.ai == null ||
                    Vector3.Distance(transform.position, member.transform.position) > alertRadius)
                    continue;
                member.ai.MasterForceTarget(target);
            }
        }
    }
}
