using Behaviors;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    public enum PlayerStatusType
    {
        Poison,
        Webbed,
        Stun,
        Frozen
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class PlayerStatusController : MonoBehaviourPun
    {
        [Min(0.1f)] [SerializeField] private float poisonTickInterval = 1f;
        [Min(1)] [SerializeField] private int poisonDamage = 1;

        private PlayerHealth health;
        private PlayerActionsBehaviour movement;
        private DizzyStarsPresentation dizzyStars;
        private FrozenPresentation frost;
        private double poisonUntil;
        private double webbedUntil;
        private double stunnedUntil;
        private double frozenUntil;
        private double nextPoisonTick;
        private int poisonBuildup;
        private Unoth.DemoGameplay.Enemies.EnemyAIController poisonSource;
        private double poisonBuildupResetAt;

        public bool IsPoisoned => NetworkNow < poisonUntil;
        public bool IsWebbed => NetworkNow < webbedUntil;
        public bool IsStunned => NetworkNow < stunnedUntil;
        public bool IsFrozen => NetworkNow < frozenUntil && (health == null || !health.IsDead);
        public float MovementMultiplier => IsFrozen ? .45f : 1f;
        public bool BlocksActions => IsStunned || (health != null && health.IsDead);
        public float AggroMultiplier => IsWebbed ? 1.75f : 1f;
        private static double NetworkNow =>
            PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            movement = GetComponent<PlayerActionsBehaviour>();
            dizzyStars = GetComponent<DizzyStarsPresentation>();
            frost = GetComponent<FrozenPresentation>();
            if (frost == null) frost = gameObject.AddComponent<FrozenPresentation>();
            if (dizzyStars == null) dizzyStars = gameObject.AddComponent<DizzyStarsPresentation>();
            if (health != null) health.Died += ClearLocalOnDeath;
        }

        private void ClearLocalOnDeath()
        {
            poisonUntil = webbedUntil = stunnedUntil = frozenUntil = 0d;
            poisonBuildup = 0;
            ApplyLocks();
        }
        private void OnDestroy(){if(health!=null)health.Died-=ClearLocalOnDeath;}
        private void OnDisable()
        {
            if(dizzyStars!=null)dizzyStars.SetVisible(false);
            if(frost!=null)frost.SetVisible(false);
            if(movement!=null)movement.SetStatusMovementMultiplier(1f);
        }

        private void Update()
        {
            ApplyLocks();
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            double now = NetworkNow;
            if (poisonBuildup > 0 && now >= poisonBuildupResetAt)
                poisonBuildup = 0;
            if (now < poisonUntil && now >= nextPoisonTick && health != null && !health.IsDead)
            {
                nextPoisonTick = now + poisonTickInterval;
                health.MasterTakeDamage(poisonDamage,poisonSource);
            }
        }

        public void MasterApply(PlayerStatusType status, float duration, Unoth.DemoGameplay.Enemies.EnemyAIController source = null)
        {
            if (duration <= 0f || (health != null && health.IsDead) || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient))
                return;

            double until = NetworkNow + duration;
            switch (status)
            {
                case PlayerStatusType.Poison:
                    poisonSource=source;
                    poisonUntil = System.Math.Max(poisonUntil, until);
                    nextPoisonTick = NetworkNow + poisonTickInterval;
                    break;
                case PlayerStatusType.Webbed:
                    webbedUntil = System.Math.Max(webbedUntil, until);
                    break;
                case PlayerStatusType.Stun:
                    stunnedUntil = System.Math.Max(stunnedUntil, until);
                    break;
                case PlayerStatusType.Frozen:
                    frozenUntil = System.Math.Max(frozenUntil, until);
                    break;
            }
            Broadcast();
            ApplyLocks();
        }

        public void MasterClearAll()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            poisonUntil = webbedUntil = stunnedUntil = frozenUntil = 0d;
            poisonBuildup = 0;
            poisonBuildupResetAt = 0d;
            Broadcast();
            ApplyLocks();
        }

        public void MasterAddPoisonBuildup(int hits, int threshold,
            float resetDelay, float poisonDuration, Unoth.DemoGameplay.Enemies.EnemyAIController source = null)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            double now = NetworkNow;
            if (now >= poisonBuildupResetAt)
                poisonBuildup = 0;
            poisonBuildup += Mathf.Max(1, hits);
            poisonBuildupResetAt = now + Mathf.Max(0.1f, resetDelay);
            if (poisonBuildup < Mathf.Max(1, threshold))
                return;
            poisonBuildup = 0;
            MasterApply(PlayerStatusType.Poison, poisonDuration,source);
        }

        private void Broadcast()
        {
            if (!PhotonNetwork.InRoom || photonView.ViewID == 0)
                return;
            photonView.RPC(nameof(RPC_SetStatuses), RpcTarget.OthersBuffered,
                poisonUntil, webbedUntil, stunnedUntil, frozenUntil);
        }

        [PunRPC]
        private void RPC_SetStatuses(double poison, double webbed, double stunned, double frozen)
        {
            poisonUntil = poison;
            webbedUntil = webbed;
            stunnedUntil = stunned;
            frozenUntil = frozen;
            ApplyLocks();
        }

        private void ApplyLocks()
        {
            if (dizzyStars != null) dizzyStars.SetVisible(IsStunned && (health == null || !health.IsDead));
            if (frost != null) frost.SetVisible(IsFrozen);
            if (movement == null)
                return;
            movement.SetMovementLock(PlayerMovementLockReason.Webbed, IsWebbed);
            movement.SetMovementLock(PlayerMovementLockReason.Stunned, IsStunned);
            movement.SetStatusMovementMultiplier(MovementMultiplier);
        }
    }
}
