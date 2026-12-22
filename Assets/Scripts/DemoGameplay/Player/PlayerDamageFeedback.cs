using System.Collections;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Visual/audio reaction to an accepted authoritative health hit.
    /// All clients blink the affected character; only the owning client plays
    /// the close-up hurt sound to avoid duplicate audio on every listener.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class PlayerDamageFeedback : MonoBehaviour
    {
        [Header("Hit reaction")]
        [Min(0.02f)] [SerializeField] private float blinkInterval = 0.1f;
        [SerializeField] private bool blinkImmediately = true;

        [Header("Audio")]
        [SerializeField] private AudioSource hitAudioSource;
        [SerializeField] private AudioClip hitSound;
        [Range(0f, 1f)] [SerializeField] private float hitVolume = 0.72f;

        private PlayerHealth health;
        private PhotonView ownerView;
        private SpriteRenderer[] characterRenderers;
        private bool[] originalForceRenderingOff;
        private Coroutine blinkRoutine;

        private bool IsLocalOwner =>
            !PhotonNetwork.InRoom || (ownerView != null && ownerView.IsMine);

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            ownerView = GetComponent<PhotonView>();

            if (hitAudioSource == null)
                hitAudioSource = GetComponent<AudioSource>();
            if (hitSound == null)
                hitSound = Resources.Load<AudioClip>("Audio/FX/Player_Hurt_Impact_01");

            characterRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            originalForceRenderingOff = new bool[characterRenderers.Length];
            for (int i = 0; i < characterRenderers.Length; i++)
            {
                SpriteRenderer renderer = characterRenderers[i];
                originalForceRenderingOff[i] = renderer != null && renderer.forceRenderingOff;
            }
        }

        private void OnEnable()
        {
            if (health == null)
                health = GetComponent<PlayerHealth>();
            if (health != null)
            {
                health.DamageReceived += OnDamageReceived;
                health.Died += OnDied;
            }
        }

        private void OnDisable()
        {
            if (health != null)
            {
                health.DamageReceived -= OnDamageReceived;
                health.Died -= OnDied;
            }
            StopBlinkAndRestore();
        }

        private void OnDamageReceived(int damage)
        {
            if (damage <= 0)
                return;

            if (IsLocalOwner && hitSound != null)
            {
                if (hitAudioSource != null)
                    hitAudioSource.PlayOneShot(hitSound, hitVolume);
                else
                    AudioSource.PlayClipAtPoint(hitSound, transform.position, hitVolume);
            }

            if (health == null || health.IsDead)
            {
                StopBlinkAndRestore();
                return;
            }

            if (blinkRoutine != null)
                StopCoroutine(blinkRoutine);
            blinkRoutine = StartCoroutine(BlinkRoutine(
                Mathf.Max(0.2f, health.DamageInvulnerabilityDuration)
            ));
        }

        private IEnumerator BlinkRoutine(float duration)
        {
            float elapsed = 0f;
            bool visible = !blinkImmediately;
            SetCharacterVisible(visible);

            while (elapsed < duration && health != null && !health.IsDead)
            {
                yield return new WaitForSecondsRealtime(blinkInterval);
                elapsed += blinkInterval;
                visible = !visible;
                SetCharacterVisible(visible);
            }

            SetCharacterVisible(true);
            blinkRoutine = null;
        }

        private void OnDied()
        {
            StopBlinkAndRestore();
        }

        private void StopBlinkAndRestore()
        {
            if (blinkRoutine != null)
            {
                StopCoroutine(blinkRoutine);
                blinkRoutine = null;
            }
            SetCharacterVisible(true);
        }

        private void SetCharacterVisible(bool visible)
        {
            if (characterRenderers == null)
                return;

            for (int i = 0; i < characterRenderers.Length; i++)
            {
                SpriteRenderer renderer = characterRenderers[i];
                if (renderer == null)
                    continue;

                renderer.forceRenderingOff = !visible || originalForceRenderingOff[i];
            }
        }
    }
}
