using UnityEngine;

namespace Unoth.DemoGameplay.Enemies
{
    /// <summary>
    /// Presents authored placeholder artwork using small derived animation frames.
    /// The locomotion frames are pixel-preserving deformations of the existing art,
    /// NOT separately hand-drawn walk cycles. Never moves the physics root.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyProceduralAnimator : MonoBehaviour
    {
        [SerializeField] private Transform visualRoot;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [Min(0f)] [SerializeField] private float walkBob = 0.045f;
        [Min(0f)] [SerializeField] private float runBob = 0.075f;
        [Min(0f)] [SerializeField] private float movementLean = 7f;
        [Min(0.1f)] [SerializeField] private float attackPoseDuration = 0.48f;
        [Min(0.1f)] [SerializeField] private float hurtPoseDuration = 0.22f;

        private readonly Sprite[] walkFrames = new Sprite[4];
        private readonly Sprite[] attackFrames = new Sprite[4];
        private readonly Sprite[] hurtFrames = new Sprite[2];
        private readonly Sprite[] deathFrames = new Sprite[3];
        private Sprite idleSprite;
        private Vector3 basePosition;
        private Quaternion baseRotation;
        private Vector3 baseScale;
        private Color originalTint;
        private Vector3 velocity;
        private EnemyAIState state;
        private float stateStartedAt;
        private float locomotionPhase;
        private float specialActionUntil;
        private bool initialized;
        private bool hasFrames;
        private bool facingLeft;
        private bool rolling;
        private float rollStartedAt;

        private void Awake()
        {
            if (visualRoot == null)
            {
                Transform child = transform.Find("Visual");
                visualRoot = child != null ? child : transform;
            }
            if (spriteRenderer == null)
                spriteRenderer = visualRoot.GetComponentInChildren<SpriteRenderer>(true);
            basePosition = visualRoot.localPosition;
            baseRotation = visualRoot.localRotation;
            baseScale = visualRoot.localScale;
            originalTint = spriteRenderer != null ? spriteRenderer.color : Color.white;
            initialized = true;
        }

        public void ConfigureFrames(string resourceName)
        {
            if (spriteRenderer == null || string.IsNullOrEmpty(resourceName)) return;
            idleSprite = spriteRenderer.sprite;
            string prefix = "EnemyAnimations/" + resourceName + "/";
            for (int i = 0; i < walkFrames.Length; i++)
                walkFrames[i] = Resources.Load<Sprite>(prefix + "Walk_" + i);
            for (int i = 0; i < attackFrames.Length; i++)
                attackFrames[i] = Resources.Load<Sprite>(prefix + "Attack_" + i);
            for (int i = 0; i < hurtFrames.Length; i++)
                hurtFrames[i] = Resources.Load<Sprite>(prefix + "Hurt_" + i);
            for (int i = 0; i < deathFrames.Length; i++)
                deathFrames[i] = Resources.Load<Sprite>(prefix + "Death_" + i);
            hasFrames = walkFrames[0] != null && attackFrames[0] != null && deathFrames[0] != null;
        }

        private void LateUpdate()
        {
            if (!initialized || visualRoot == null) return;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (Mathf.Abs(velocity.x) > 0.05f)
                facingLeft = velocity.x < 0f;
            if (spriteRenderer != null)
                spriteRenderer.flipX = facingLeft;

            float bob = 0f;
            float lean = 0f;
            float sideways = 0f;
            Vector3 scale = baseScale;
            float elapsed = Time.time - stateStartedAt;
            Sprite frame = idleSprite;
            bool special = Time.time < specialActionUntil;

            if (state == EnemyAIState.Dead)
            {
                float t = Mathf.Clamp01(elapsed / 0.72f);
                lean = 10f * t;
                frame = deathFrames[Mathf.Min(deathFrames.Length - 1, Mathf.FloorToInt(t * deathFrames.Length))];
                // Death frames collapse to ground; do not squash again.
                if (!hasFrames) scale = Vector3.Scale(baseScale, new Vector3(1.1f, 1f - 0.3f * t, 1f));
            }
            else if (rolling)
            {
                // Spikes Demon: visible rolling during its authoritative charge.
                lean = -Mathf.Repeat((Time.time - rollStartedAt) * 780f, 360f);
                bob = 0.06f * Mathf.Abs(Mathf.Sin((Time.time - rollStartedAt) * 16f));
                frame = walkFrames[Mathf.FloorToInt((Time.time - rollStartedAt) * 12f) % walkFrames.Length];
            }
            else if (state == EnemyAIState.Hurt)
            {
                float t = Mathf.Clamp01(elapsed / hurtPoseDuration);
                frame = hurtFrames[Mathf.Min(hurtFrames.Length - 1, Mathf.FloorToInt(t * hurtFrames.Length))];
                lean = Mathf.Sin(t * Mathf.PI * 3f) * movementLean * 0.8f * (1f - t);
                if (spriteRenderer != null)
                    spriteRenderer.color = Color.Lerp(new Color(1f, 0.48f, 0.48f, originalTint.a), originalTint, t);
            }
            else if (state == EnemyAIState.Attack || special)
            {
                float duration = state == EnemyAIState.Attack ? attackPoseDuration : 0.55f;
                float t = state == EnemyAIState.Attack
                    ? Mathf.Clamp01(elapsed / duration)
                    : Mathf.Clamp01(1f - (specialActionUntil - Time.time) / duration);
                frame = attackFrames[Mathf.Min(attackFrames.Length - 1, Mathf.FloorToInt(t * attackFrames.Length))];
                float pulse = Mathf.Sin(t * Mathf.PI);
                lean = -movementLean * 1.45f * pulse;
                bob = -0.04f * pulse;
                scale = Vector3.Scale(baseScale, new Vector3(1f + 0.05f * pulse, 1f - 0.025f * pulse, 1f));
            }
            else if (speed > 0.055f)
            {
                float frequency = Mathf.Lerp(5.5f, 10.5f, Mathf.Clamp01(speed / 2.5f));
                locomotionPhase += Time.deltaTime * frequency;
                int index = Mathf.FloorToInt(locomotionPhase * (2f / Mathf.PI)) % walkFrames.Length;
                frame = walkFrames[index];
                float step = Mathf.Sin(locomotionPhase);
                float intensity = state == EnemyAIState.Chase ? 1f : 0.68f;
                bob = Mathf.Abs(step) * (state == EnemyAIState.Chase ? runBob : walkBob) * intensity;
                sideways = Mathf.Sin(locomotionPhase * 0.5f) * 0.024f * intensity;
                lean = step * movementLean * 0.48f * intensity;
                // No entire-body flip on forward/backwards movement, only subtle readable stride.
                scale = Vector3.Scale(baseScale, new Vector3(1f + Mathf.Abs(step) * 0.014f, 1f - Mathf.Abs(step) * 0.018f, 1f));
            }
            else
            {
                locomotionPhase = 0f;
            }

            if (spriteRenderer != null)
            {
                if (state != EnemyAIState.Hurt)
                    spriteRenderer.color = originalTint;
                if (hasFrames && frame != null)
                    spriteRenderer.sprite = frame;
                else if (idleSprite != null)
                    spriteRenderer.sprite = idleSprite;
            }
            visualRoot.localPosition = basePosition + new Vector3(sideways, bob, 0f);
            visualRoot.localRotation = baseRotation * Quaternion.Euler(0f, 0f, lean);
            visualRoot.localScale = scale;
        }

        public void SetMovement(Vector3 currentVelocity, EnemyAIState nextState)
        {
            velocity = currentVelocity;
            if (state == nextState) return;
            state = nextState;
            stateStartedAt = Time.time;
            if (nextState == EnemyAIState.Patrol || nextState == EnemyAIState.Chase ||
                nextState == EnemyAIState.Flee || nextState == EnemyAIState.AvoidFire)
                locomotionPhase = 0f;
        }

        public void SetRolling(bool active)
        {
            if (rolling == active) return;
            rolling = active;
            rollStartedAt = Time.time;
        }

        public void PlayActionPose(float duration = 0.55f)
        {
            specialActionUntil = Mathf.Max(specialActionUntil, Time.time + Mathf.Max(0.1f, duration));
        }

        public void RestoreVisual()
        {
            if (!initialized || visualRoot == null) return;
            rolling = false;
            visualRoot.localPosition = basePosition;
            visualRoot.localRotation = baseRotation;
            visualRoot.localScale = baseScale;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = originalTint;
                if (idleSprite != null) spriteRenderer.sprite = idleSprite;
            }
        }
    }
}
