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
        public event Action<float, float> BowHitReceived;
        private float accumulatedHitDamage;
        public float PendingHitDamage => accumulatedHitDamage;
        public float EffectiveHealth => Mathf.Max(0,currentHealth-accumulatedHitDamage/Mathf.Max(1,hitsPerHealthPoint));

        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;
        private float carrierMaximum;
        public float EffectiveMaxHealth => carrierMaximum>0?carrierMaximum:maxHealth;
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
        // Preserve integer HP and existing hits-per-point mechanics. Sub-point
        // ranged damage accumulates on the authority instead of rounding per arrow.
        public void MasterTakeFractionalDamage(float damage) { MasterApplyDamage(damage,false); }

        public bool MasterTakeBowDamage(float damage, float hitstun, float protection)
        {
            if (!MasterApplyDamage(damage, false, false)) return false;
            if (!IsDead) BowHitReceived?.Invoke(hitstun, protection);
            return true;
        }

        public void MasterTakeWeakPointDamage(int damage)
        {
            MasterApplyDamage(damage, true);
        }

        public void MasterKillFromFall()
        {
            // Reuse authoritative death/loot events, including armored enemies.
            MasterApplyDamage((float)currentHealth * Mathf.Max(1, hitsPerHealthPoint), true, false);
        }

        private bool MasterApplyDamage(float damage, bool bypassDamageGate, bool normalReaction = true)
        {
            if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0 || IsDead || (!damageable && !bypassDamageGate))
                return false;

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            bool wasAlive = !IsDead;
            if (normalReaction) HitReceived?.Invoke(Mathf.CeilToInt(damage)); // Existing event is hit feedback, not HP mutation.
            accumulatedHitDamage += damage;
            int healthDamage = Mathf.FloorToInt((accumulatedHitDamage+.000001f) / Mathf.Max(1, hitsPerHealthPoint));
            accumulatedHitDamage = Mathf.Max(0,accumulatedHitDamage-healthDamage*Mathf.Max(1,hitsPerHealthPoint));

            currentHealth = Mathf.Max(0, currentHealth - healthDamage);
            if (IsDead) accumulatedHitDamage=0;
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
            return true;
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

            currentHealth = Mathf.CeilToInt(EffectiveMaxHealth);
            accumulatedHitDamage=(currentHealth-EffectiveMaxHealth)*Mathf.Max(1,hitsPerHealthPoint);
            ApplyState(false);
        }

        public int MasterHeal(int amount)
        {
            if (amount <= 0 || IsDead || EffectiveHealth>=EffectiveMaxHealth)
                return 0;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return 0;

            float previous = EffectiveHealth;
            float healed = Mathf.Min(EffectiveMaxHealth, previous + amount);
            currentHealth = Mathf.CeilToInt(healed);
            accumulatedHitDamage = (currentHealth-healed)*Mathf.Max(1,hitsPerHealthPoint);
            ApplyState(false);
            return Mathf.CeilToInt(healed - previous);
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
            carrierMaximum=0;
            hitsPerHealthPoint = Mathf.Max(1, requiredHitsPerPoint);
            currentHealth = maxHealth;
            accumulatedHitDamage = 0;
            ApplyState(false);
        }

        public void SetCarrierMaximum(float maximum)
        {
            maximum=Mathf.Max(1,maximum);if(Mathf.Approximately(maximum,EffectiveMaxHealth))return;
            float ratio=EffectiveHealth/Mathf.Max(1,EffectiveMaxHealth);carrierMaximum=maximum;maxHealth=Mathf.CeilToInt(maximum);
            if(!PhotonNetwork.InRoom||PhotonNetwork.IsMasterClient){
                float value=ratio*maximum;currentHealth=Mathf.CeilToInt(value);
                accumulatedHitDamage=(currentHealth-value)*Mathf.Max(1,hitsPerHealthPoint);
            }
            ApplyState(false);
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(currentHealth);
                stream.SendNext(accumulatedHitDamage);
            }
            else
            {
                currentHealth = (int)stream.ReceiveNext();
                accumulatedHitDamage = (float)stream.ReceiveNext();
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
