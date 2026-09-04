using System;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class PlayerHealth : MonoBehaviourPun
    {
        [Min(1)] [SerializeField] private int maxHealth = 5;
        [SerializeField] private int currentHealth = 5;
        [Min(0f)] [SerializeField] private float damageInvulnerability = 0.7f;

        public event Action<int, int> HealthChanged;
        public event Action Died;

        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;
        public bool IsDead => currentHealth <= 0;
        public bool IsFullHealth => currentHealth >= maxHealth;

        private double nextAllowedDamageTime;
        private PlayerHealthUI healthUI;

        private void Awake()
        {
            maxHealth = Mathf.Max(1, maxHealth);
            if (currentHealth <= 0 || currentHealth > maxHealth)
                currentHealth = maxHealth;

            healthUI = GetComponent<PlayerHealthUI>();
            if (healthUI == null)
                healthUI = gameObject.AddComponent<PlayerHealthUI>();

            ApplyState(false);
        }

        private void OnEnable()
        {
            PlayerTargetRegistry.Register(this);
        }

        private void OnDisable()
        {
            PlayerTargetRegistry.Unregister(this);
        }

        public bool MasterTakeDamage(int damage)
        {
            if (damage <= 0 || IsDead)
                return false;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (now < nextAllowedDamageTime)
                return false;

            nextAllowedDamageTime = now + damageInvulnerability;
            int previous = currentHealth;
            currentHealth = Mathf.Max(0, currentHealth - damage);
            ApplyState(previous > 0 && IsDead);
            BroadcastState();
            return currentHealth != previous;
        }

        public int MasterHeal(int amount)
        {
            if (amount <= 0 || IsDead || IsFullHealth)
                return 0;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return 0;

            int previous = currentHealth;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            ApplyState(false);
            BroadcastState();
            return currentHealth - previous;
        }

        public void MasterRespawnFull(float invulnerabilitySeconds)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            currentHealth = maxHealth;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            nextAllowedDamageTime = now + Mathf.Max(0f, invulnerabilitySeconds);
            ApplyState(false);
            BroadcastState();
        }

        [PunRPC]
        private void RPC_SetPlayerHealth(int synchronizedHealth)
        {
            bool wasAlive = currentHealth > 0;
            currentHealth = Mathf.Clamp(synchronizedHealth, 0, maxHealth);
            ApplyState(wasAlive && IsDead);
        }

        private void BroadcastState()
        {
            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_SetPlayerHealth),
                    RpcTarget.OthersBuffered,
                    currentHealth
                );
            }
        }

        private void ApplyState(bool diedNow)
        {
            if (healthUI != null)
                healthUI.SetHealth(currentHealth, maxHealth);

            HealthChanged?.Invoke(currentHealth, maxHealth);
            if (diedNow)
                Died?.Invoke();
        }
    }
}
