using System.Collections.Generic;
using UnityEngine;
using Behaviors;

namespace Unoth.DemoGameplay.World
{
    [DisallowMultipleComponent]
    public class FireLightSource : MonoBehaviour
    {
        private static readonly HashSet<FireLightSource> Sources =
            new HashSet<FireLightSource>();

        [Min(0.25f)] [SerializeField] private float gameplayRadius = 4.5f;
        [Range(1f, 360f)] [SerializeField] private float coneAngle = 360f;
        [SerializeField] private Transform coneForward;
        [SerializeField] private LayerMask sightObstructions = 18432;
        [SerializeField] private bool gameplayActive = true;
        private PlayerActionsBehaviour playerFacing;

        public static IEnumerable<FireLightSource> ActiveSources => Sources;
        public float Radius => gameplayRadius;
        public bool GameplayActive => gameplayActive && isActiveAndEnabled;

        private void Awake()
        {
            playerFacing = GetComponentInParent<PlayerActionsBehaviour>();
        }

        private void OnEnable() => Sources.Add(this);
        private void OnDisable() => Sources.Remove(this);
        private void OnDestroy() => Sources.Remove(this);

        public void SetGameplayActive(bool active)
        {
            gameplayActive = active;
        }

        public void Configure(float radius, float angle, Transform forwardReference = null)
        {
            gameplayRadius = Mathf.Max(0.25f, radius);
            coneAngle = Mathf.Clamp(angle, 1f, 360f);
            coneForward = forwardReference;
        }

        public bool Illuminates(Vector3 worldPosition, float exitMargin = 0f)
        {
            if (!GameplayActive)
                return false;

            Vector3 offset = worldPosition - transform.position;
            float distance = offset.magnitude;
            if (distance > gameplayRadius + exitMargin)
                return false;

            if (coneAngle < 359f)
            {
                Vector3 forward = playerFacing != null
                    ? playerFacing.LastFacingWorldDirection
                    : coneForward != null ? coneForward.forward : transform.forward;
                forward.y = 0f;
                Vector3 flatOffset = offset;
                flatOffset.y = 0f;
                if (flatOffset.sqrMagnitude > 0.001f &&
                    Vector3.Angle(forward, flatOffset) > coneAngle * 0.5f + (exitMargin > 0f ? 12f : 0f))
                {
                    return false;
                }
            }

            return !Physics.Linecast(
                transform.position + Vector3.up * 0.15f,
                worldPosition + Vector3.up * 0.25f,
                sightObstructions,
                QueryTriggerInteraction.Ignore
            );
        }

        public static FireLightSource FindThreat(Vector3 position)
        {
            FireLightSource nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (FireLightSource source in Sources)
            {
                if (source == null || !source.Illuminates(position))
                    continue;
                float distance = (source.transform.position - position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = source;
                }
            }
            return nearest;
        }
    }
}
