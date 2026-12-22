using System.Collections;
using Hashtable = ExitGames.Client.Photon.Hashtable;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Serialization;

namespace Unoth.DemoGameplay.Dungeon
{
    public class DoorController : MonoBehaviourPunCallbacks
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

        [Tooltip("Delay before a closed door starts opening.")]
        [Min(0f)]
        [SerializeField] private float unlockLeadIn = 0.15f;

        [SerializeField]
        private AnimationCurve movementCurve =
            AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Door Unlock Audio")]
        [FormerlySerializedAs("audioSource")]
        [SerializeField] private AudioSource doorAudioSource;

        [FormerlySerializedAs("puzzleSolvedSound")]
        [SerializeField] private AudioClip doorUnlockSound;
        [Range(0f, 1f)][SerializeField] private float unlockGain = 0.35f;

        [Header("Puzzle Solved Jingle")]
        [SerializeField] private AudioSource puzzleJingleAudioSource;
        [SerializeField] private AudioClip puzzleSolvedJingle;
        [SerializeField] private bool playPuzzleJingle = true;
        [Range(0f, 1f)][SerializeField] private float puzzleVolume = 0.3f;

        [Min(0f)]
        [SerializeField] private float puzzleJingleDelay = 0.12f;

        private Vector3 closedLocalPosition;
        private Coroutine movementCoroutine;
        private bool isOpen;
        private bool permanentlyOpen;
        private bool plateHeldOpen;
        private bool openRequested;
        private bool feedbackPlayed;
        private string plateRoomPropertyKey;

        // Reflects the door's requested state, including a temporary plate opening.
        public bool IsOpen => isOpen;
        public bool IsPlateHeldOpen => plateHeldOpen;

        private void Awake()
        {
            Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.RegisterMechanism(this);
            permanentlyOpen = startsOpen;
            isOpen = startsOpen;
            openRequested = startsOpen;

            if (movingDoor != null)
                closedLocalPosition = movingDoor.localPosition;

            // A room property holds ONLY the latest momentary-plate state.
            // Unlike buffered RPCs, repeated stepping does not grow the RPC history.
            plateRoomPropertyKey = "UnothPlate:" + gameObject.scene.name + ":" + photonView.ViewID;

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
            if (movingDoor == null || openPosition == null)
            {
                Debug.LogError(gameObject.name + ": DoorController needs Moving Door and Open Position.", this);
                enabled = false;
                return;
            }

            ReadPlateStateFromRoom();
            isOpen = permanentlyOpen || plateHeldOpen;
            ApplyInitialState();
        }

        // Original behavior: the door opens permanently. Existing puzzles stay intact.
        public void OpenDoor()
        {
            if (permanentlyOpen || openRequested)
                return;

            if (CanUsePhoton() && !PhotonNetwork.IsMasterClient)
                return;

            openRequested = true;

            if (CanUsePhoton())
            {
                photonView.RPC(nameof(RPC_OpenDoorState), RpcTarget.AllBuffered);
                photonView.RPC(nameof(RPC_PlayOpenFeedback), RpcTarget.All);
            }
            else
            {
                OpenDoorPermanentlyLocally();
                PlayOpenFeedbackLocally();
            }
        }

        // NEW: called by a pressure plate configured to stay active only while occupied.
        // Designed for one momentary plate per door. A permanently opened door never closes.
        public void SetPlateHeldOpen(bool held)
        {
            if (CanUsePhoton() && !PhotonNetwork.IsMasterClient)
                return;

            if (plateHeldOpen == held)
                return;

            bool wasClosed = !isOpen;
            plateHeldOpen = held;
            RefreshDoorState();

            if (CanUsePhoton())
            {
                var changes = new Hashtable { { plateRoomPropertyKey, held } };
                PhotonNetwork.CurrentRoom.SetCustomProperties(changes);

                if (held && wasClosed)
                    photonView.RPC(nameof(RPC_PlayPlateOpenSound), RpcTarget.All);
            }
            else if (held && wasClosed)
            {
                PlayDoorUnlockLocally();
            }
        }

        public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
        {
            if (propertiesThatChanged == null ||
                !propertiesThatChanged.ContainsKey(plateRoomPropertyKey))
                return;

            object value = propertiesThatChanged[plateRoomPropertyKey];
            if (!(value is bool))
                return;

            plateHeldOpen = (bool)value;
            RefreshDoorState();
        }

        private void ReadPlateStateFromRoom()
        {
            if (!CanUsePhoton() || PhotonNetwork.CurrentRoom == null)
                return;

            var properties = PhotonNetwork.CurrentRoom.CustomProperties;
            if (properties != null && properties.ContainsKey(plateRoomPropertyKey) &&
                properties[plateRoomPropertyKey] is bool)
            {
                plateHeldOpen = (bool)properties[plateRoomPropertyKey];
            }
        }

        [PunRPC]
        private void RPC_OpenDoorState()
        {
            OpenDoorPermanentlyLocally();
        }

        [PunRPC]
        private void RPC_PlayOpenFeedback()
        {
            PlayOpenFeedbackLocally();
        }

        [PunRPC]
        private void RPC_PlayPlateOpenSound()
        {
            PlayDoorUnlockLocally();
        }

        private void OpenDoorPermanentlyLocally()
        {
            if (permanentlyOpen)
                return;

            permanentlyOpen = true;
            openRequested = true;
            RefreshDoorState();
        }

        private void RefreshDoorState()
        {
            if (movingDoor == null || openPosition == null)
                return;

            bool shouldOpen = permanentlyOpen || plateHeldOpen;
            if (isOpen == shouldOpen)
                return;

            isOpen = shouldOpen;

            if (movementCoroutine != null)
            {
                StopCoroutine(movementCoroutine);
                movementCoroutine = null;
            }

            movementCoroutine = StartCoroutine(MoveDoorSequence(shouldOpen));
        }

        private IEnumerator MoveDoorSequence(bool opening)
        {
            if (opening && unlockLeadIn > 0f)
                yield return new WaitForSeconds(unlockLeadIn);

            if (opening && blockingCollider != null)
                blockingCollider.enabled = false;

            Vector3 from = movingDoor.localPosition;
            Vector3 to = opening ? openPosition.localPosition : closedLocalPosition;
            float elapsed = 0f;

            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / openDuration);
                float eased = movementCurve.Evaluate(t);
                movingDoor.localPosition = Vector3.Lerp(from, to, eased);
                yield return null;
            }

            movingDoor.localPosition = to;
            if (!opening && blockingCollider != null)
                blockingCollider.enabled = true;

            movementCoroutine = null;
        }

        private void ApplyInitialState()
        {
            movingDoor.localPosition = isOpen ? openPosition.localPosition : closedLocalPosition;
            if (blockingCollider != null)
                blockingCollider.enabled = !isOpen;
        }

        private void PlayDoorUnlockLocally()
        {
            if (doorAudioSource != null && doorUnlockSound != null)
                doorAudioSource.PlayOneShot(doorUnlockSound, unlockGain);
        }

        private void PlayOpenFeedbackLocally()
        {
            if (feedbackPlayed)
                return;

            feedbackPlayed = true;
            PlayDoorUnlockLocally();

            if (playPuzzleJingle && puzzleJingleAudioSource != null && puzzleSolvedJingle != null)
            {
                puzzleJingleAudioSource.Stop();
                puzzleJingleAudioSource.volume = puzzleVolume;
                puzzleJingleAudioSource.clip = puzzleSolvedJingle;
                puzzleJingleAudioSource.PlayDelayed(puzzleJingleDelay);
            }
        }

        private bool CanUsePhoton()
        {
            return PhotonNetwork.InRoom && photonView != null && photonView.ViewID != 0;
        }

        [ContextMenu("TEST - Open Door Permanently")]
        private void TestOpenDoor()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Enter Play Mode before testing the door.", this);
                return;
            }
            OpenDoor();
        }

        [ContextMenu("TEST - Play Door/Puzzle Audio")]
        private void TestOpenFeedback()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Enter Play Mode before testing audio.", this);
                return;
            }
            PlayOpenFeedbackLocally();
        }
    }
}
