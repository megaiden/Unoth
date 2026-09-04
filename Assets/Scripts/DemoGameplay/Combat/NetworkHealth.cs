using System;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Combat
{
    [RequireComponent(typeof(PhotonView))]
    public class NetworkHealth : MonoBehaviourPun, IPunObservable, ISwordDamageable
    {
        [Header("Health")]
        [Min(1)] [SerializeField] private int maxHealth = 3;
        [SerializeField] private int currentHealth;
        [Min(1)] [SerializeField] private int hitsPerHealthPoint = 1;
        [SerializeField] private bool damageable = true;

        [Header("Death State")]
        [SerializeField] private GameObject aliveVisualRoot;
        [SerializeField] private GameObject deadVisualRoot;
        [SerializeField] private Collider[] damageColliders;
        [SerializeField] private bool disableDamageCollidersOnDeath = true;

        [Header("Damage Audio")]
        [SerializeField] private AudioSource damageAudioSource;
        [SerializeField] private AudioClip damageTakenSound;

        public event Action<int, int> HealthChanged;
        public event Action<int> HitReceived;
        public event Action Died;
        private int accumulatedHitDamage;

        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;
        public bool IsDead => currentHealth <= 0;
        public bool IsDestroyed => IsDead;
        public int DamageTargetId =>
            photonView != null && photonView.ViewID != 0
                ? photonView.ViewID
                : GetInstanceID();
        public Transform DamageTransform => transform;
        public UnityEngine.Object DamageDebugContext => this;
        public string DamageDisplayName => gameObject.name;

        private void Awake()
        {
            if (damageAudioSource == null)
                damageAudioSource = GetComponent<AudioSource>();

            if (currentHealth <= 0)
                currentHealth = maxHealth;

            ApplyState();
        }

        public void MasterTakeDamage(int damage)
        {
            MasterApplyDamage(damage, false);
        }

        public void MasterTakeWeakPointDamage(int damage)
        {
            MasterApplyDamage(damage, true);
        }

        private void MasterApplyDamage(int damage, bool bypassDamageGate)
        {
            if (damage <= 0 || IsDead || (!damageable && !bypassDamageGate))
                return;

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            bool wasAlive = !IsDead;
            HitReceived?.Invoke(damage);
            accumulatedHitDamage += damage;
            int healthDamage = accumulatedHitDamage / Mathf.Max(1, hitsPerHealthPoint);
            accumulatedHitDamage %= Mathf.Max(1, hitsPerHealthPoint);
            if (healthDamage <= 0)
                return;

            currentHealth = Mathf.Max(0, currentHealth - healthDamage);
            ApplyState(wasAlive && IsDead);

            if (damageAudioSource != null && damageTakenSound != null)
            {
                if (PhotonNetwork.InRoom && photonView.ViewID != 0)
                    photonView.RPC(nameof(RPC_PlayDamageTakenSound), RpcTarget.All);
                else
                    PlayDamageTakenSound();
            }

            Debug.Log(
                $"[Sword] MasterTakeDamage executed on {gameObject.name}. " +
                $"Damage={damage}, Health={currentHealth}/{maxHealth}.",
                this
            );
        }

        [PunRPC]
        private void RPC_PlayDamageTakenSound()
        {
            PlayDamageTakenSound();
        }

        private void PlayDamageTakenSound()
        {
            if (damageAudioSource != null && damageTakenSound != null)
                damageAudioSource.PlayOneShot(damageTakenSound);
        }

        public void MasterRestoreFullHealth()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            currentHealth = maxHealth;
            ApplyState(false);
        }

        public int MasterHeal(int amount)
        {
            if (amount <= 0 || IsDead || currentHealth >= maxHealth)
                return 0;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return 0;

            int previous = currentHealth;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            ApplyState(false);
            return currentHealth - previous;
        }

        public void MasterSetDamageable(bool value)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            damageable = value;
        }

        public void ConfigureRuntime(int maximum, int requiredHitsPerPoint = 1)
        {
            maxHealth = Mathf.Max(1, maximum);
            hitsPerHealthPoint = Mathf.Max(1, requiredHitsPerPoint);
            currentHealth = maxHealth;
            accumulatedHitDamage = 0;
            ApplyState(false);
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(currentHealth);
            }
            else
            {
                currentHealth = (int)stream.ReceiveNext();
                ApplyState(false);
            }
        }

        private void ApplyState(bool diedNow = false)
        {
            bool alive = !IsDead;

            if (aliveVisualRoot != null)
                aliveVisualRoot.SetActive(alive);

            if (deadVisualRoot != null)
                deadVisualRoot.SetActive(!alive);

            if (disableDamageCollidersOnDeath && damageColliders != null)
            {
                foreach (Collider damageCollider in damageColliders)
                {
                    if (damageCollider != null)
                        damageCollider.enabled = alive;
                }
            }

            HealthChanged?.Invoke(currentHealth, maxHealth);
            if (diedNow)
                Died?.Invoke();
        }
    }
}
