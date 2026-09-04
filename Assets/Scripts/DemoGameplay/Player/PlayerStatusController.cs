using Behaviors;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    public enum PlayerStatusType
    {
        Poison,
        Webbed,
        Stun
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class PlayerStatusController : MonoBehaviourPun
    {
        [Min(0.1f)] [SerializeField] private float poisonTickInterval = 1f;
        [Min(1)] [SerializeField] private int poisonDamage = 1;

        private PlayerHealth health;
        private PlayerActionsBehaviour movement;
        private double poisonUntil;
        private double webbedUntil;
        private double stunnedUntil;
        private double nextPoisonTick;
        private int poisonBuildup;
        private double poisonBuildupResetAt;

        public bool IsPoisoned => NetworkNow < poisonUntil;
        public bool IsWebbed => NetworkNow < webbedUntil;
        public bool IsStunned => NetworkNow < stunnedUntil;
        public bool BlocksActions => IsStunned || (health != null && health.IsDead);
        public float AggroMultiplier => IsWebbed ? 1.75f : 1f;
        private static double NetworkNow =>
            PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            movement = GetComponent<PlayerActionsBehaviour>();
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
                health.MasterTakeDamage(poisonDamage);
            }
        }

        public void MasterApply(PlayerStatusType status, float duration)
        {
            if (duration <= 0f || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient))
                return;

            double until = NetworkNow + duration;
            switch (status)
            {
                case PlayerStatusType.Poison:
                    poisonUntil = System.Math.Max(poisonUntil, until);
                    nextPoisonTick = NetworkNow + poisonTickInterval;
                    break;
                case PlayerStatusType.Webbed:
                    webbedUntil = System.Math.Max(webbedUntil, until);
                    break;
                case PlayerStatusType.Stun:
                    stunnedUntil = System.Math.Max(stunnedUntil, until);
                    break;
            }
            Broadcast();
            ApplyLocks();
        }

        public void MasterClearAll()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            poisonUntil = webbedUntil = stunnedUntil = 0d;
            poisonBuildup = 0;
            poisonBuildupResetAt = 0d;
            Broadcast();
            ApplyLocks();
        }

        public void MasterAddPoisonBuildup(int hits, int threshold,
            float resetDelay, float poisonDuration)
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
            MasterApply(PlayerStatusType.Poison, poisonDuration);
        }

        private void Broadcast()
        {
            if (!PhotonNetwork.InRoom || photonView.ViewID == 0)
                return;
            photonView.RPC(nameof(RPC_SetStatuses), RpcTarget.OthersBuffered,
                poisonUntil, webbedUntil, stunnedUntil);
        }

        [PunRPC]
        private void RPC_SetStatuses(double poison, double webbed, double stunned)
        {
            poisonUntil = poison;
            webbedUntil = webbed;
            stunnedUntil = stunned;
            ApplyLocks();
        }

        private void ApplyLocks()
        {
            if (movement == null)
                return;
            movement.SetMovementLock(PlayerMovementLockReason.Webbed, IsWebbed);
            movement.SetMovementLock(PlayerMovementLockReason.Stunned, IsStunned);
        }
    }
}
