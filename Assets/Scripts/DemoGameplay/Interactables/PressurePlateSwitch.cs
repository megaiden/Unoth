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
        public enum ActivationMode
        {
            PushableOnly = 0,
            PlayerOnly = 1,
            PushableOrPlayer = 2
        }

        public enum SwitchBehavior
        {
            PermanentUnlock = 0,
            HoldOpenWhileOccupied = 1
        }

        [Header("Activation")]
        [Tooltip("Default preserves old cube puzzles.")]
        [SerializeField] private ActivationMode activationMode = ActivationMode.PushableOnly;

        [Tooltip("Default preserves the old permanently-open behavior.")]
        [SerializeField] private SwitchBehavior switchBehavior = SwitchBehavior.PermanentUnlock;

        [Header("Puzzle")]
        [Tooltip("Only used for cube activation. Empty accepts any PushableObject.")]
        [SerializeField] private PushableObject requiredPushable;

        [SerializeField] private DoorController doorToOpen;

        [Tooltip("Time an eligible player or cube must stay on the plate before opening.")]
        [Min(0f)]
        [SerializeField] private float activationHoldTime = 0.12f;

        [Tooltip("Only for Hold Open: delay after the last activator leaves before closing.")]
        [Min(0f)]
        [SerializeField] private float releaseDelay = 0.8f;

        [Header("Plate Visual")]
        [Tooltip("Prefer a separate child mesh transform rather than the trigger root.")]
        [SerializeField] private Transform plateVisual;

        [SerializeField] private Vector3 pressedLocalOffset = new Vector3(0f, -0.06f, 0f);

        [Min(0.01f)]
        [SerializeField] private float pressDuration = 0.12f;

        [Header("Switch Audio")]
        [SerializeField] private AudioSource switchAudioSource;
        [SerializeField] private AudioClip switchActivateSound;

        private readonly Collider[] overlapResults = new Collider[64];
        private BoxCollider triggerCollider;
        private Vector3 unpressedLocalPosition;
        private bool activated;
        private bool activationRequested;
        private bool holdingPlate;
        private bool hadActivatorLastFrame;
        private float occupiedSince;
        private float lastOccupiedTime;
        private Coroutine pressCoroutine;

        public bool IsActivated => activated ||
            (switchBehavior == SwitchBehavior.HoldOpenWhileOccupied &&
             doorToOpen != null && doorToOpen.IsPlateHeldOpen);

        private void Awake()
        {
            Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.RegisterMechanism(this);
            triggerCollider = GetComponent<BoxCollider>();
            if (!triggerCollider.isTrigger)
            {
                Debug.LogWarning(gameObject.name + ": Set BoxCollider Is Trigger = true.", this);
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

        // Master checks the actual overlap in the XZ world; this also catches
        // players who are already on a plate when the scene starts.
        private void FixedUpdate()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            if (switchBehavior == SwitchBehavior.PermanentUnlock &&
                (activated || activationRequested))
                return;

            if (doorToOpen == null || triggerCollider == null)
                return;

            bool occupied = HasValidActivator();

            if (occupied)
            {
                lastOccupiedTime = Time.time;
                if (!hadActivatorLastFrame)
                    occupiedSince = Time.time;

                hadActivatorLastFrame = true;

                if (Time.time - occupiedSince < activationHoldTime)
                    return;

                if (switchBehavior == SwitchBehavior.PermanentUnlock)
                    TryActivatePermanent();
                else if (!holdingPlate || !doorToOpen.IsPlateHeldOpen)
                    SetHoldState(true);
            }
            else
            {
                hadActivatorLastFrame = false;
                occupiedSince = 0f;

                if (switchBehavior == SwitchBehavior.HoldOpenWhileOccupied &&
                    (holdingPlate || doorToOpen.IsPlateHeldOpen) &&
                    Time.time - lastOccupiedTime >= releaseDelay)
                {
                    SetHoldState(false);
                }
            }
        }

        private bool HasValidActivator()
        {
            Transform plate = triggerCollider.transform;
            Vector3 worldCenter = plate.TransformPoint(triggerCollider.center);
            Vector3 lossy = plate.lossyScale;
            Vector3 size = triggerCollider.size;
            Vector3 halfExtents = new Vector3(
                Mathf.Abs(lossy.x * size.x) * 0.5f,
                Mathf.Abs(lossy.y * size.y) * 0.5f,
                Mathf.Abs(lossy.z * size.z) * 0.5f);

            int count = Physics.OverlapBoxNonAlloc(
                worldCenter,
                halfExtents,
                overlapResults,
                plate.rotation,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = overlapResults[i];
                if (hit == null || hit == triggerCollider || !hit.enabled)
                    continue;

                if (IsEligibleCollider(hit))
                    return true;
            }

            return false;
        }

        private bool IsEligibleCollider(Collider other)
        {
            if (activationMode != ActivationMode.PushableOnly && IsPlayerCollider(other))
                return true;

            if (activationMode == ActivationMode.PlayerOnly)
                return false;

            PushableObject pushable = other.GetComponentInParent<PushableObject>();
            return pushable != null &&
                   (requiredPushable == null || requiredPushable == pushable);
        }

        private static bool IsPlayerCollider(Collider other)
        {
            // Naika's root must use Unity's Player tag.
            Transform current = other.transform;
            while (current != null)
            {
                if (current.CompareTag("Player"))
                    return true;
                current = current.parent;
            }
            return false;
        }

        private void SetHoldState(bool held)
        {
            holdingPlate = held;
            doorToOpen.SetPlateHeldOpen(held);

            if (held)
                BroadcastSwitchSound();
        }

        private void TryActivatePermanent()
        {
            if (activated || activationRequested)
                return;

            activationRequested = true;
            if (CanUsePhoton())
            {
                photonView.RPC(nameof(RPC_SetActivated), RpcTarget.AllBuffered);
                photonView.RPC(nameof(RPC_PlaySwitchSound), RpcTarget.All);
            }
            else
            {
                SetActivatedLocally();
                PlaySwitchSoundLocally();
            }

            doorToOpen.OpenDoor();
        }

        private void BroadcastSwitchSound()
        {
            if (CanUsePhoton())
                photonView.RPC(nameof(RPC_PlaySwitchSound), RpcTarget.All);
            else
                PlaySwitchSoundLocally();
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
            Debug.Log("Pressure plate activated: " + gameObject.name, this);
        }

        private void PlaySwitchSoundLocally()
        {
            if (switchAudioSource != null && switchActivateSound != null)
                switchAudioSource.PlayOneShot(switchActivateSound);
        }

        private void Update()
        {
            if (plateVisual == null)
                return;

            bool shouldPress = activated ||
                (switchBehavior == SwitchBehavior.HoldOpenWhileOccupied &&
                 doorToOpen != null && doorToOpen.IsPlateHeldOpen);

            Vector3 target = unpressedLocalPosition +
                (shouldPress ? pressedLocalOffset : Vector3.zero);

            // Move at a fixed speed so the plate rises again when released.
            float distance = Mathf.Max(0.001f, pressedLocalOffset.magnitude);
            float speed = distance / Mathf.Max(0.01f, pressDuration);
            plateVisual.localPosition = Vector3.MoveTowards(
                plateVisual.localPosition, target, speed * Time.deltaTime);
        }

        private bool CanUsePhoton()
        {
            return PhotonNetwork.InRoom && photonView != null && photonView.ViewID != 0;
        }

        [ContextMenu("TEST - Activate Pressure Plate Permanently")]
        private void TestActivatePressurePlate()
        {
            if (!Application.isPlaying)
                return;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            TryActivatePermanent();
        }

        [ContextMenu("TEST - Play Switch Sound")]
        private void TestSwitchSound()
        {
            if (Application.isPlaying)
                PlaySwitchSoundLocally();
        }
    }
}
