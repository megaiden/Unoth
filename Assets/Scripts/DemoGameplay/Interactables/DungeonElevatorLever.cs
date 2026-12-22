using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Dungeon;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Interactables
{
    /// <summary>One-time local E interaction; its persistent A/B/C pose is driven by DungeonPitElevator.</summary>
    [DisallowMultipleComponent]
    public sealed class DungeonElevatorLever : MonoBehaviour, IInteractable
    {
        [SerializeField] private DungeonPitElevator elevator;
        [SerializeField] private Renderer poseA;
        [SerializeField] private Renderer poseB;
        [SerializeField] private Renderer poseC;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip switchClip;
        [Range(0f, 1f)] [SerializeField] private float switchGain = .65f;
        private int currentPose = -1;

        public void Configure(DungeonPitElevator target, Renderer a, Renderer b, Renderer c,
            AudioSource source, AudioClip clip)
        {
            elevator = target;
            poseA = a;
            poseB = b;
            poseC = c;
            audioSource = source;
            switchClip = clip;
        }

        private void Awake()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource != null) { audioSource.playOnAwake = false; audioSource.loop = false; }
        }

        public bool CanInteract(PlayerToolHolder holder)
        {
            if (holder == null || elevator == null || elevator.IsActivated) return false;
            PlayerHealth health = holder.GetComponent<PlayerHealth>();
            PlayerStatusController status = holder.GetComponent<PlayerStatusController>();
            return (health == null || !health.IsDead) && (status == null || !status.BlocksActions);
        }

        public void Interact(PlayerToolHolder holder)
        {
            if (CanInteract(holder)) elevator.RequestActivation(holder);
        }

        public void SetPose(int pose)
        {
            pose = Mathf.Clamp(pose, 0, 2);
            if (currentPose == pose) return;
            currentPose = pose;
            if (poseA != null) poseA.enabled = pose == 0;
            if (poseB != null) poseB.enabled = pose == 1;
            if (poseC != null) poseC.enabled = pose == 2;
        }

        public void PlayActivationAudio()
        {
            if (audioSource != null && switchClip != null)
                audioSource.PlayOneShot(switchClip, switchGain);
        }
    }
}
