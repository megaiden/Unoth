using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Radar
{
    public class RadarRevealable : MonoBehaviourPun
    {
        [Header("State")]
        [SerializeField] private bool startsRevealed;
        [SerializeField] private bool isRevealed;

        [Header("World Visuals")]
        [Tooltip("Optional visual shown before discovery, for example a normal wall.")]
        [SerializeField] private GameObject hiddenStateRoot;

        [Tooltip("Visual enabled after the radar discovers this object.")]
        [SerializeField] private GameObject revealedStateRoot;

        [Header("Minimap")]
        [Tooltip("Optional icon shown on the minimap after discovery.")]
        [SerializeField] private GameObject minimapIconRoot;

        [Header("Optional Gameplay Colliders")]
        [Tooltip("Use only when discovery should enable a bridge, chest, or interaction collider.")]
        [SerializeField] private Collider[] collidersEnabledAfterReveal;

        [Header("Reveal Feedback")]
        [SerializeField] private ParticleSystem revealParticles;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip revealSound;

        public bool IsRevealed => isRevealed;

        private void Awake()
        {
            isRevealed = startsRevealed;

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            ApplyState();
        }

        public bool MasterReveal()
        {
            if (isRevealed)
                return false;

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            SetRevealedLocally(true, true);

            if (PhotonNetwork.InRoom)
            {
                if (photonView == null || photonView.ViewID == 0)
                {
                    Debug.LogError(
                        $"RadarRevealable {gameObject.name} needs a valid PhotonView " +
                        "for online synchronized discovery."
                    );
                }
                else
                {
                    photonView.RPC(
                        nameof(RPC_SetRevealed),
                        RpcTarget.OthersBuffered,
                        true
                    );
                }
            }

            return true;
        }

        public bool RevealOffline()
        {
            if (isRevealed)
                return false;

            SetRevealedLocally(true, true);
            return true;
        }

        [PunRPC]
        private void RPC_SetRevealed(bool revealed)
        {
            SetRevealedLocally(revealed, true);
        }

        private void SetRevealedLocally(
            bool revealed,
            bool playFeedback
        )
        {
            bool changed = isRevealed != revealed;
            isRevealed = revealed;

            ApplyState();

            if (!changed || !isRevealed || !playFeedback)
                return;

            if (revealParticles != null)
            {
                revealParticles.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear
                );
                revealParticles.Play(true);
            }

            if (audioSource != null && revealSound != null)
                audioSource.PlayOneShot(revealSound);
        }

        private void ApplyState()
        {
            if (hiddenStateRoot != null)
                hiddenStateRoot.SetActive(!isRevealed);

            if (revealedStateRoot != null)
                revealedStateRoot.SetActive(isRevealed);

            if (minimapIconRoot != null)
                minimapIconRoot.SetActive(isRevealed);

            if (collidersEnabledAfterReveal == null)
                return;

            foreach (Collider targetCollider in collidersEnabledAfterReveal)
            {
                if (targetCollider != null)
                    targetCollider.enabled = isRevealed;
            }
        }
    }
}
