using System.Collections;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Dungeon;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    [RequireComponent(typeof(PhotonView))]
    public class PressurePlateSwitch : MonoBehaviourPun
    {
        [Header("Puzzle")]
        [Tooltip("If assigned, only this specific pushable object can activate the plate.")]
        [SerializeField] private PushableObject requiredPushable;

        [SerializeField] private DoorController doorToOpen;

        [Tooltip("How long the cube must remain inside the activation zone before the puzzle completes.")]
        [Min(0f)]
        [SerializeField] private float activationHoldTime = 0.12f;

        [Header("Plate Visual")]
        [Tooltip("Optional visual transform that moves down when pressed. Can be this transform.")]
        [SerializeField] private Transform plateVisual;

        [SerializeField]
        private Vector3 pressedLocalOffset =
            new Vector3(0f, -0.06f, 0f);

        [Min(0.01f)]
        [SerializeField] private float pressDuration = 0.12f;

        [Header("Switch Audio")]
        [Tooltip("3D AudioSource located at the pressure plate. Route it to FX.")]
        [SerializeField] private AudioSource switchAudioSource;

        [SerializeField] private AudioClip switchActivateSound;

        private BoxCollider triggerCollider;
        private PushableObject candidate;
        private float candidateStartTime;
        private Vector3 unpressedLocalPosition;
        private Coroutine pressCoroutine;

        private bool activated;
        private bool activationRequested;

        public bool IsActivated => activated;

        private void Awake()
        {
            triggerCollider = GetComponent<BoxCollider>();

            if (triggerCollider != null && !triggerCollider.isTrigger)
            {
                Debug.LogWarning(
                    $"{gameObject.name}: PressurePlateSwitch BoxCollider should have Is Trigger enabled.",
                    this
                );
            }

            if (plateVisual == null)
                plateVisual = transform;

            unpressedLocalPosition = plateVisual.localPosition;

            if (switchAudioSource == null)
                switchAudioSource = GetComponent<AudioSource>();

            if (switchAudioSource != null)
            {
                switchAudioSource.playOnAwake = false;
                switchAudioSource.loop = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            RegisterCandidate(other);
        }

        private void OnTriggerStay(Collider other)
        {
            if (activated || activationRequested)
                return;

            PushableObject pushable =
                other.GetComponentInParent<PushableObject>();

            if (!IsValidPushable(pushable))
                return;

            if (candidate != pushable)
            {
                candidate = pushable;
                candidateStartTime = Time.time;
                return;
            }

            if (Time.time - candidateStartTime < activationHoldTime)
                return;

            TryActivate();
        }

        private void OnTriggerExit(Collider other)
        {
            PushableObject pushable =
                other.GetComponentInParent<PushableObject>();

            if (pushable != null && pushable == candidate)
            {
                candidate = null;
                candidateStartTime = 0f;
            }
        }

        private void RegisterCandidate(Collider other)
        {
            if (activated || activationRequested)
                return;

            PushableObject pushable =
                other.GetComponentInParent<PushableObject>();

            if (!IsValidPushable(pushable))
                return;

            candidate = pushable;
            candidateStartTime = Time.time;

            if (activationHoldTime <= 0f)
                TryActivate();
        }

        private bool IsValidPushable(PushableObject pushable)
        {
            if (pushable == null)
                return false;

            if (
                requiredPushable != null &&
                pushable != requiredPushable
            )
            {
                return false;
            }

            return true;
        }

        private void TryActivate()
        {
            if (activated || activationRequested)
                return;

            // The Master Client is the authority that resolves the puzzle.
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            activationRequested = true;

            if (CanUsePhoton())
            {
                // Buffered state for late joiners: plate remains visibly pressed.
                photonView.RPC(
                    nameof(RPC_SetActivated),
                    RpcTarget.AllBuffered
                );

                // Non-buffered transient sound: heard once by current players.
                photonView.RPC(
                    nameof(RPC_PlaySwitchSound),
                    RpcTarget.All
                );
            }
            else
            {
                SetActivatedLocally();
                PlaySwitchSoundLocally();
            }

            if (doorToOpen == null)
            {
                Debug.LogError(
                    $"{gameObject.name}: Door To Open is not assigned.",
                    this
                );
                return;
            }

            // DoorController handles its own Photon synchronization plus
            // the door unlock sound and puzzle-solved jingle.
            doorToOpen.OpenDoor();
        }

        [PunRPC]
        private void RPC_SetActivated()
        {
            SetActivatedLocally();
        }

        [PunRPC]
        private void RPC_PlaySwitchSound()
        {
            PlaySwitchSoundLocally();
        }

        private void SetActivatedLocally()
        {
            if (activated)
                return;

            activated = true;
            activationRequested = true;

            if (pressCoroutine != null)
                StopCoroutine(pressCoroutine);

            pressCoroutine = StartCoroutine(PressPlateVisual());

            Debug.Log(
                $"Pressure plate activated: {gameObject.name}",
                this
            );
        }

        private void PlaySwitchSoundLocally()
        {
            if (
                switchAudioSource != null &&
                switchActivateSound != null
            )
            {
                switchAudioSource.PlayOneShot(switchActivateSound);
            }
        }

        private IEnumerator PressPlateVisual()
        {
            if (plateVisual == null)
                yield break;

            Vector3 start = plateVisual.localPosition;
            Vector3 target =
                unpressedLocalPosition + pressedLocalOffset;

            float elapsed = 0f;

            while (elapsed < pressDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / pressDuration);

                // SmoothStep keeps the plate from looking robotic.
                t = t * t * (3f - 2f * t);

                plateVisual.localPosition =
                    Vector3.Lerp(start, target, t);

                yield return null;
            }

            plateVisual.localPosition = target;
            pressCoroutine = null;
        }

        private bool CanUsePhoton()
        {
            return PhotonNetwork.InRoom &&
                   photonView != null &&
                   photonView.ViewID != 0;
        }

        [ContextMenu("TEST - Activate Pressure Plate")]
        private void TestActivatePressurePlate()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning(
                    "Enter Play Mode before testing the pressure plate."
                );
                return;
            }

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            {
                Debug.LogWarning(
                    "Run this test from the Master Client.",
                    this
                );
                return;
            }

            TryActivate();
        }

        [ContextMenu("TEST - Play Switch Sound")]
        private void TestSwitchSound()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning(
                    "Enter Play Mode before testing switch audio."
                );
                return;
            }

            PlaySwitchSoundLocally();
        }
    }
}