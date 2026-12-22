using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public enum EnemyArchetype
    {
        BrownSpider,
        RedBlackSpider,
        GreenSpider,
        WhiteSpider,
        MotherSpider,
        GoblinSword,
        GoblinBow,
        GoblinStaff,
        Cyclops,
        SpikesDemon
    }

    [DisallowMultipleComponent]
    public class EnemyBehaviorProfile : MonoBehaviour
    {
        [SerializeField] private EnemyArchetype archetype = EnemyArchetype.BrownSpider;
        [Header("Reaction")]
        [SerializeField] private bool avoidFire = true;
        [SerializeField] private bool ignoreFire = false;
        [SerializeField] private bool fleeAtLowHealth = true;
        [Range(0.05f, 0.9f)] [SerializeField] private float fleeHealthFraction = 0.3f;
        [Min(0.1f)] [SerializeField] private float fleeDuration = 1.8f;
        [Min(0.1f)] [SerializeField] private float fleeSpeed = 2.6f;
        [Min(0.1f)] [SerializeField] private float fireAvoidSpeed = 1.25f;
        [Min(0.1f)] [SerializeField] private float fireCommitment = 0.7f;
        [Min(0f)] [SerializeField] private float fireExitMargin = 0.65f;
        [Min(0.5f)] [SerializeField] private float fleeDistance = 4f;
        [Min(0.05f)] [SerializeField] private float fleeRepathInterval = 0.35f;
        [Min(0.1f)] [SerializeField] private float hurtPause = 0.22f;
        [Header("Attack Effects")]
        [SerializeField] private PlayerStatusType appliedStatus;
        [Min(0f)] [SerializeField] private float appliedStatusDuration;
        [Min(1)] [SerializeField] private int statusHitsRequired = 1;
        [Min(0.1f)] [SerializeField] private float statusBuildupResetDelay = 5f;
        [Header("Temperament")]
        [SerializeField] private bool startsNeutral;

        public EnemyArchetype Archetype => archetype;
        public bool AvoidFire => avoidFire && !ignoreFire;
        public bool IgnoreFire => ignoreFire;
        public bool FleeAtLowHealth => fleeAtLowHealth;
        public float FleeHealthFraction => fleeHealthFraction;
        public float FleeDuration => fleeDuration;
        public float FleeSpeed => fleeSpeed;
        public float FireAvoidSpeed => fireAvoidSpeed;
        public float FireCommitment => fireCommitment;
        public float FireExitMargin => fireExitMargin;
        public float FleeDistance => fleeDistance;
        public float FleeRepathInterval => fleeRepathInterval;
        public float HurtPause => hurtPause;
        public bool StartsNeutral => startsNeutral;
        public PlayerStatusType AppliedStatus => appliedStatus;
        public float AppliedStatusDuration => appliedStatusDuration;
        public int StatusHitsRequired => statusHitsRequired;
        public float StatusBuildupResetDelay => statusBuildupResetDelay;
        public bool IsRegularSpider => archetype == EnemyArchetype.BrownSpider ||
                                       archetype == EnemyArchetype.RedBlackSpider ||
                                       archetype == EnemyArchetype.GreenSpider;

        public void ConfigureRuntime(EnemyArchetype value)
        {
            archetype = value;
            ignoreFire = value == EnemyArchetype.WhiteSpider ||
                         value == EnemyArchetype.MotherSpider ||
                         value == EnemyArchetype.SpikesDemon;
            avoidFire = !ignoreFire && value <= EnemyArchetype.GreenSpider;
            startsNeutral = value == EnemyArchetype.WhiteSpider;
            fleeAtLowHealth = value == EnemyArchetype.BrownSpider ||
                              value == EnemyArchetype.RedBlackSpider ||
                              value == EnemyArchetype.GreenSpider;
            switch (value)
            {
                case EnemyArchetype.BrownSpider:
                    fleeSpeed = 1.2f;
                    fireAvoidSpeed = 1.25f;
                    break;
                case EnemyArchetype.RedBlackSpider:
                    fleeSpeed = 1.3f;
                    fireAvoidSpeed = 1.45f;
                    break;
                case EnemyArchetype.GreenSpider:
                    fleeSpeed = 1.8f;
                    fireAvoidSpeed = 1.9f;
                    break;
            }
            if (value == EnemyArchetype.RedBlackSpider)
            {
                appliedStatus = PlayerStatusType.Poison;
                appliedStatusDuration = 4f;
                statusHitsRequired = 3;
                statusBuildupResetDelay = 5f;
            }
        }
    }
}
