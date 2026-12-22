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
        [Min(0f)] [SerializeField] private float damageInvulnerability = 1.1f;

        public event Action<int, int> HealthChanged;
        public event Action Died;
        public event Action<int> DamageReceived;

        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;
        public bool IsDead => currentHealth <= 0;
        public bool IsFullHealth => currentHealth >= maxHealth;
        public float DamageInvulnerabilityDuration => damageInvulnerability;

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

            if (GetComponent<PlayerDamageFeedback>() == null)
                gameObject.AddComponent<PlayerDamageFeedback>();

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

        public Unoth.DemoGameplay.Enemies.EnemyAIController LethalEnemy {get;private set;}
        public bool MasterTakeDamage(int damage, Unoth.DemoGameplay.Enemies.EnemyAIController source = null)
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
            int appliedDamage = previous - currentHealth;
            LethalEnemy=IsDead?source:null;
            ApplyState(previous > 0 && IsDead);
            BroadcastState();

            if (appliedDamage > 0)
            {
                if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                    photonView.RPC(nameof(RPC_PlayDamageReaction), RpcTarget.All, appliedDamage);
                else
                    DamageReceived?.Invoke(appliedDamage);
            }

            return appliedDamage > 0;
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
            LethalEnemy=null;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            nextAllowedDamageTime = now + Mathf.Max(0f, invulnerabilitySeconds);
            ApplyState(false);
            BroadcastState();
        }

        [PunRPC]
        private void RPC_PlayDamageReaction(int appliedDamage)
        {
            if (appliedDamage > 0)
                DamageReceived?.Invoke(appliedDamage);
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
