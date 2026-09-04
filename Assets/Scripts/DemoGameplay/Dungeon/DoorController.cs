using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Serialization;

namespace Unoth.DemoGameplay.Dungeon
{
    public class DoorController : MonoBehaviourPun
    {
        [Header("Door References")]
        [Tooltip("The visible door object that will move.")]
        [SerializeField] private Transform movingDoor;

        [Tooltip("Empty transform indicating where the open door should finish.")]
        [SerializeField] private Transform openPosition;

        [Tooltip("Collider that physically blocks the doorway.")]
        [SerializeField] private Collider blockingCollider;

        [Header("Door Movement")]
        [SerializeField] private bool startsOpen = false;

        [Min(0.05f)]
        [SerializeField] private float openDuration = 0.8f;

        [Tooltip("Small delay after the lock releases before the door starts moving.")]
        [Min(0f)]
        [SerializeField] private float unlockLeadIn = 0.15f;

        [SerializeField]
        private AnimationCurve movementCurve =
            AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Door Unlock Audio")]
        [FormerlySerializedAs("audioSource")]
        [Tooltip("3D AudioSource located at the door. Route this to the FX mixer group.")]
        [SerializeField] private AudioSource doorAudioSource;

        [FormerlySerializedAs("puzzleSolvedSound")]
        [Tooltip("Mechanical lock/bolt release played from the door.")]
        [SerializeField] private AudioClip doorUnlockSound;

        [Header("Puzzle Solved Jingle")]
        [Tooltip("2D AudioSource used for the short puzzle solved musical sting. Route this to Music.")]
        [SerializeField] private AudioSource puzzleJingleAudioSource;

        [Tooltip("Short original puzzle-complete musical sting.")]
        [SerializeField] private AudioClip puzzleSolvedJingle;

        [Min(0f)]
        [SerializeField] private float puzzleJingleDelay = 0.12f;

        private Vector3 closedLocalPosition;
        private Coroutine movementCoroutine;
        private bool isOpen;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            if (movingDoor != null)
                closedLocalPosition = movingDoor.localPosition;

            if (doorAudioSource == null)
                doorAudioSource = GetComponent<AudioSource>();

            if (doorAudioSource != null)
            {
                doorAudioSource.playOnAwake = false;
                doorAudioSource.loop = false;
            }

            if (puzzleJingleAudioSource != null)
            {
                puzzleJingleAudioSource.playOnAwake = false;
                puzzleJingleAudioSource.loop = false;
            }
        }

        private void Start()
        {
            isOpen = startsOpen;

            if (movingDoor == null)
            {
                Debug.LogError(
                    "DoorController: Moving Door is not assigned on " +
                    gameObject.name
                );
                return;
            }

            if (openPosition == null)
            {
                Debug.LogError(
                    "DoorController: Open Position is not assigned on " +
                    gameObject.name
                );
                return;
            }

            ApplyInitialState();
        }

        public void OpenDoor()
        {
            if (isOpen)
                return;

            if (CanUsePhoton())
            {
                // Buffered state: late joiners still see the door open.
                photonView.RPC(
                    nameof(RPC_OpenDoorState),
                    RpcTarget.AllBuffered
                );

                // Transient feedback: current players hear it once,
                // late joiners do NOT replay the completion sounds.
                photonView.RPC(
                    nameof(RPC_PlayOpenFeedback),
                    RpcTarget.All
                );

                return;
            }

            PlayOpenFeedbackLocally();
            OpenDoorLocally();
        }

        [PunRPC]
        private void RPC_OpenDoorState()
        {
            OpenDoorLocally();
        }

        [PunRPC]
        private void RPC_PlayOpenFeedback()
        {
            PlayOpenFeedbackLocally();
        }

        private void OpenDoorLocally()
        {
            if (isOpen)
                return;

            isOpen = true;

            if (movementCoroutine != null)
                StopCoroutine(movementCoroutine);

            movementCoroutine = StartCoroutine(OpenDoorSequence());
        }

        private void PlayOpenFeedbackLocally()
        {
            if (doorAudioSource != null && doorUnlockSound != null)
                doorAudioSource.PlayOneShot(doorUnlockSound);

            if (puzzleJingleAudioSource != null && puzzleSolvedJingle != null)
            {
                puzzleJingleAudioSource.Stop();
                puzzleJingleAudioSource.clip = puzzleSolvedJingle;
                puzzleJingleAudioSource.PlayDelayed(puzzleJingleDelay);
            }
        }

        private IEnumerator OpenDoorSequence()
        {
            if (unlockLeadIn > 0f)
                yield return new WaitForSeconds(unlockLeadIn);

            // Disable only when the physical opening actually begins.
            if (blockingCollider != null)
                blockingCollider.enabled = false;

            Vector3 startPosition = movingDoor.localPosition;
            Vector3 targetPosition = openPosition.localPosition;

            float elapsed = 0f;

            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;

                float normalizedTime = Mathf.Clamp01(
                    elapsed / openDuration
                );

                float curvedTime = movementCurve.Evaluate(normalizedTime);

                movingDoor.localPosition = Vector3.Lerp(
                    startPosition,
                    targetPosition,
                    curvedTime
                );

                yield return null;
            }

            movingDoor.localPosition = targetPosition;
            movementCoroutine = null;

            Debug.Log("Door opened successfully: " + gameObject.name);
        }

        private void ApplyInitialState()
        {
            if (startsOpen)
            {
                movingDoor.localPosition = openPosition.localPosition;

                if (blockingCollider != null)
                    blockingCollider.enabled = false;
            }
            else
            {
                movingDoor.localPosition = closedLocalPosition;

                if (blockingCollider != null)
                    blockingCollider.enabled = true;
            }
        }

        private bool CanUsePhoton()
        {
            return PhotonNetwork.InRoom &&
                   photonView != null &&
                   photonView.ViewID != 0;
        }

        [ContextMenu("TEST - Open Door")]
        private void TestOpenDoor()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning(
                    "Enter Play Mode before using TEST - Open Door."
                );
                return;
            }

            OpenDoor();
        }

        [ContextMenu("TEST - Play Door/Puzzle Audio")]
        private void TestOpenFeedback()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning(
                    "Enter Play Mode before testing door audio."
                );
                return;
            }

            PlayOpenFeedbackLocally();
        }
    }
}