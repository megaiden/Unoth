using System;
using UnityEngine;
using Photon.Pun;

namespace Unoth.DemoGameplay.Enemies
{
    public enum EnemySpriteAction { Idle, Walk, Run, Attack, Hurt, Death, Anticipation, Charge, WallImpact, Vulnerable, Recovery }
    public enum EnemyFacing { Down, Left, Right, Up }

    /// <summary>Drives authored sprite-only Animator clips. Never animates the physics root.</summary>
    [DisallowMultipleComponent]
    public sealed class EnemySpriteAnimator : MonoBehaviour
    {
        [Serializable]
        public sealed class Sequence
        {
            public EnemySpriteAction action;
            public EnemyFacing facing;
            public AnimationClip clip;
        }

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Animator animator;
        [SerializeField] private Sequence[] sequences = Array.Empty<Sequence>();
        [Min(0.1f)] [SerializeField] private float runSpeedThreshold = 1.3f;
        [Min(1f)] [SerializeField] private float runPlaybackSpeed = 1.5f;
        private EnemySpriteAction action;
        private EnemyFacing facing;
        private double startedAt;
        private int actionSequence = -1;
        private bool initialized;
        private AnimationClip clip;
        private float reactionDuration;

        public SpriteRenderer Renderer => spriteRenderer;
        public EnemySpriteAction Action => action;
        public EnemyFacing Facing => facing;
        public AnimationClip CurrentClip => clip;
        public bool IsConfigured => spriteRenderer != null && animator != null && animator.runtimeAnimatorController != null && sequences != null && sequences.Length >= 15;
        public static double Clock => PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

        public static EnemyFacing ResolveFacing(Vector2 direction)
        {
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
                return direction.x < 0f ? EnemyFacing.Left : EnemyFacing.Right;
            return direction.y > 0f ? EnemyFacing.Up : EnemyFacing.Down;
        }

        public void Present(Vector3 velocity, EnemyAIState state, Vector2 direction,
            double stateStartedAt, int attackSequence)
        {
            reactionDuration = 0;
            var next = state == EnemyAIState.Dead ? EnemySpriteAction.Death :
                state == EnemyAIState.Hurt ? EnemySpriteAction.Hurt :
                state == EnemyAIState.Attack ? EnemySpriteAction.Attack :
                new Vector2(velocity.x, velocity.z).sqrMagnitude < 0.003f ? EnemySpriteAction.Idle :
                new Vector2(velocity.x, velocity.z).magnitude >= runSpeedThreshold ? EnemySpriteAction.Run : EnemySpriteAction.Walk;
            var nextFacing = ResolveFacing(direction);
            bool timed = next >= EnemySpriteAction.Attack;
            bool changed = !initialized || next != action || nextFacing != facing ||
                (next == EnemySpriteAction.Attack && actionSequence != attackSequence);
            if (changed)
            {
                // Locomotion keeps its phase while changing direction; one-shots
                // use the authoritative start time, including on late join.
                if (!initialized || next != action || timed)
                    startedAt = timed ? stateStartedAt : Clock;
                action = next;
                facing = nextFacing;
                actionSequence = attackSequence;
                clip = FindClip(action, facing);
                initialized = true;
            }
            if (timed) startedAt = stateStartedAt;
            Sample(Clock);
        }

        public AnimationClip FindClip(EnemySpriteAction wanted, EnemyFacing direction)
        {
            // The approved production scope reuses left artwork for right.
            if (direction == EnemyFacing.Right) direction = EnemyFacing.Left;
            if (wanted == EnemySpriteAction.Run) wanted = EnemySpriteAction.Walk;
            foreach (var sequence in sequences)
                if (sequence != null && sequence.action == wanted && sequence.facing == direction)
                    return sequence.clip;
            // The demon's authored stride also serves locomotion; no redundant sheets.
            if (wanted == EnemySpriteAction.Walk) return FindClip(EnemySpriteAction.Charge,direction);
            return null;
        }

        public void PresentAction(EnemySpriteAction next,Vector2 direction,double time,float shortenedDuration = 0)
        {
            reactionDuration=shortenedDuration;
            action=next;facing=ResolveFacing(direction);startedAt=time;
            clip=FindClip(action,facing);initialized=true;Sample(Clock);
        }

        private void LateUpdate() => Sample(Clock);

        public void Sample(double now)
        {
            if (!initialized || clip == null || spriteRenderer == null || animator == null) return;
            float elapsed = Mathf.Max(0f, (float)(now - startedAt));
            if ((action == EnemySpriteAction.Walk || action == EnemySpriteAction.Run) && clip.name.Contains("_Charge_")) elapsed *= .65f;
            if (action == EnemySpriteAction.Run) elapsed *= runPlaybackSpeed;
            float duration = Mathf.Max(0.001f, clip.length);
            if(action==EnemySpriteAction.Hurt && reactionDuration>0) elapsed*=duration/reactionDuration;
            bool loop=action<EnemySpriteAction.Attack||action==EnemySpriteAction.Charge||action==EnemySpriteAction.Vulnerable;
            float time = loop ? Mathf.Repeat(elapsed, duration) : Mathf.Min(elapsed, duration);
            spriteRenderer.flipX = facing == EnemyFacing.Right;
            spriteRenderer.flipY = false;
            // Object-reference curves need an Animator binding in this Unity version.
            // Set an explicit phase so local and remote playback share the same clock.
            animator.speed = 0f;
            animator.Play(clip.name, 0, Mathf.Min(time / duration, 0.99999f));
            animator.Update(0f);
        }
    }
}
