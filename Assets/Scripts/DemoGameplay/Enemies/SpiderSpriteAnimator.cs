using UnityEngine;

namespace Unoth.DemoGameplay.Enemies
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpiderSpriteAnimator : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] slowWalkFrames;
        [SerializeField] private Sprite[] fastWalkFrames;
        [SerializeField] private Sprite[] attackFrames;
        [SerializeField] private Sprite[] deathFrames;
        [Min(1f)] [SerializeField] private float slowFramesPerSecond = 5f;
        [Min(1f)] [SerializeField] private float fastFramesPerSecond = 9f;
        [Min(1f)] [SerializeField] private float attackFramesPerSecond = 11f;
        [Min(1f)] [SerializeField] private float deathFramesPerSecond = 7f;

        private EnemyAIState state;
        private Vector3 velocity;
        private float stateStartedAt;
        private int lastAttackSequence;
        private float locomotionFrame;

        private void Awake()
        {
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
        }

        private void Update()
        {
            Sprite[] frames = GetFrames();
            if (frames == null || frames.Length == 0 || spriteRenderer == null)
                return;

            float fps = GetFramesPerSecond();
            int frameIndex = Mathf.FloorToInt((Time.time - stateStartedAt) * fps);
            if (state != EnemyAIState.Attack && state != EnemyAIState.Hurt && state != EnemyAIState.Dead)
            {
                float referenceSpeed = state == EnemyAIState.Chase ? 2.1f : 0.85f;
                locomotionFrame += Time.deltaTime * fps * velocity.magnitude / referenceSpeed;
                frameIndex = Mathf.FloorToInt(locomotionFrame);
            }
            if (state == EnemyAIState.Dead)
                frameIndex = Mathf.Min(frameIndex, frames.Length - 1);
            else
                frameIndex %= frames.Length;

            spriteRenderer.sprite = frames[Mathf.Max(0, frameIndex)];
            if (Mathf.Abs(velocity.x) > 0.02f)
                spriteRenderer.flipX = velocity.x < 0f;
        }

        public void SetMovement(Vector3 currentVelocity, EnemyAIState nextState)
        {
            velocity = currentVelocity;
            if (state == nextState)
                return;
            state = nextState;
            stateStartedAt = Time.time;
        }

        public void PlayAttack(int sequence)
        {
            if (sequence <= lastAttackSequence)
                return;
            lastAttackSequence = sequence;
            state = EnemyAIState.Attack;
            stateStartedAt = Time.time;
        }

        public void PlayHurt()
        {
            state = EnemyAIState.Hurt;
            stateStartedAt = Time.time;
        }

        private Sprite[] GetFrames()
        {
            switch (state)
            {
                case EnemyAIState.Chase: return fastWalkFrames;
                case EnemyAIState.Attack: return attackFrames;
                case EnemyAIState.Hurt: return attackFrames;
                case EnemyAIState.Dead: return deathFrames;
                default: return slowWalkFrames;
            }
        }

        private float GetFramesPerSecond()
        {
            switch (state)
            {
                case EnemyAIState.Chase: return fastFramesPerSecond;
                case EnemyAIState.Attack: return attackFramesPerSecond;
                case EnemyAIState.Hurt: return attackFramesPerSecond;
                case EnemyAIState.Dead: return deathFramesPerSecond;
                default: return slowFramesPerSecond;
            }
        }
    }
}
