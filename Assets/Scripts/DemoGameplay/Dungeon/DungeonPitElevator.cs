
using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Player;
using PhotonHashtable = ExitGames.Client.Photon.Hashtable;

namespace Unoth.DemoGameplay.Dungeon
{
    /// <summary>
    /// Authored scene elevator. Starts at TOP, stays there until its lever is used,
    /// then cycles TOP -> BOTTOM -> TOP forever on PhotonNetwork.Time.
    /// The single activation timestamp is stored in room properties; NO position RPCs.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DungeonPitElevator : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        // Event code must not collide with other UNOTH RaiseEvent uses.
        private const byte ActivateRequestEvent = 173;

        [Header("Unique room-state identity")]
        [SerializeField] private string elevatorId = "Orgate.WestPit01";

        [Header("Moving physical stone platform")]
        [SerializeField] private Rigidbody platformBody;
        [SerializeField] private Transform topPoint;
        [SerializeField] private Transform bottomPoint;
        [SerializeField] private DungeonElevatorLever lever;

        [Header("Activation mode")]
        [Tooltip("When checked, starts cycling from TOP as soon as this elevator's Photon room is ready. No lever is required. Leave unchecked for normal E-lever activation.")]
        [SerializeField] private bool startAutomatically;

        [Header("Automatic cycle after activation")]
        [Min(.2f)][SerializeField] private float descentSeconds = 3.5f;
        [Min(.2f)][SerializeField] private float ascentSeconds = 3.5f;
        [Min(.2f)][SerializeField] private float lowerPauseSeconds = 2.5f;
        [Min(.2f)][SerializeField] private float upperPauseSeconds = 2.5f;
        [Min(0f)][SerializeField] private float leverAnimationSeconds = .8f;

        private bool activated;
        private double activatedAt;
        private Vector3 lastFixedPosition;
        private bool fixedPositionReady;

        public bool IsActivated => activated;
        public Vector3 FixedStepDelta { get; private set; }
        public string RoomPropertyKey => "UnothElevator:" + gameObject.scene.name + ":" + elevatorId;

        public void Configure(
            Rigidbody body,
            Transform top,
            Transform bottom,
            DungeonElevatorLever targetLever,
            string uniqueId)
        {
            platformBody = body;
            topPoint = top;
            bottomPoint = bottom;
            lever = targetLever;
            elevatorId = uniqueId;
        }

        private void Awake()
        {
            if (platformBody == null)
                platformBody = GetComponent<Rigidbody>();

            platformBody.isKinematic = true;
            platformBody.useGravity = false;
            platformBody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void Start()
        {
            if (topPoint == null ||
                bottomPoint == null ||
                (!startAutomatically && lever == null))
            {
                Debug.LogError(
                    "UNOTH elevator: missing top/bottom references, or a missing lever while Start Automatically is unchecked.",
                    this);

                enabled = false;
                return;
            }

            ReadRoomState();
            TryStartAutomatically();

            Vector3 position = EvaluatePosition(CurrentTime);

            platformBody.position = position;
            transform.position = position;

            lastFixedPosition = position;
            fixedPositionReady = true;

            UpdateLeverPose();
        }

        public override void OnJoinedRoom()
        {
            base.OnJoinedRoom();

            ReadRoomState();
            TryStartAutomatically();
        }

        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            base.OnMasterClientSwitched(newMasterClient);

            ReadRoomState();
            TryStartAutomatically();
        }

        public override void OnLeftRoom()
        {
            base.OnLeftRoom();

            activated = false;
            fixedPositionReady = false;
            FixedStepDelta = Vector3.zero;

            if (lever != null)
                lever.SetPose(0);

            TryStartAutomatically();
        }

        public override void OnRoomPropertiesUpdate(PhotonHashtable changed)
        {
            base.OnRoomPropertiesUpdate(changed);

            if (changed == null ||
                !changed.TryGetValue(RoomPropertyKey, out object raw))
                return;

            ApplyActivationTime(Convert.ToDouble(raw), true);
        }

        private void ReadRoomState()
        {
            if (PhotonNetwork.InRoom &&
                PhotonNetwork.CurrentRoom != null &&
                PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                    RoomPropertyKey,
                    out object raw))
            {
                ApplyActivationTime(Convert.ToDouble(raw), false);
            }
            else
            {
                activated = false;

                if (lever != null)
                    lever.SetPose(0);
            }
        }

        private double CurrentTime =>
            PhotonNetwork.InRoom
                ? PhotonNetwork.Time
                : Time.timeAsDouble;

        /// <summary>
        /// A switch-free elevator is started exactly once per Photon room
        /// by the MasterClient.
        /// The room property stores its cycle origin, so late joiners
        /// and a replacement Master reconstruct the same phase
        /// without per-frame network messages.
        /// </summary>
        private void TryStartAutomatically()
        {
            if (!startAutomatically ||
                activated ||
                topPoint == null ||
                bottomPoint == null)
                return;

            if (!PhotonNetwork.InRoom)
            {
                ApplyActivationTime(Time.timeAsDouble, false);
                return;
            }

            if (!PhotonNetwork.IsMasterClient ||
                PhotonNetwork.CurrentRoom == null)
                return;

            // Reuse a pre-existing timestamp after MasterClient migration.
            if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                RoomPropertyKey,
                out object existing))
            {
                ApplyActivationTime(Convert.ToDouble(existing), false);
                return;
            }

            double start = PhotonNetwork.Time;

            ApplyActivationTime(start, false);

            PhotonNetwork.CurrentRoom.SetCustomProperties(
                new PhotonHashtable
                {
                    { RoomPropertyKey, start }
                });
        }

        private void ApplyActivationTime(double start, bool liveUpdate)
        {
            bool firstTime =
                !activated ||
                Math.Abs(activatedAt - start) > .001;

            activated = true;
            activatedAt = start;

            UpdateLeverPose();

            if (firstTime &&
                liveUpdate &&
                lever != null &&
                CurrentTime - start < 1.5)
            {
                lever.PlayActivationAudio();
            }
        }

        public void RequestActivation(PlayerToolHolder holder)
        {
            if (startAutomatically ||
                activated ||
                holder == null ||
                lever == null ||
                !lever.CanInteract(holder))
                return;

            if (!PhotonNetwork.InRoom)
            {
                ApplyActivationTime(CurrentTime, true);
                return;
            }

            PhotonView playerView = holder.photonView;

            if (playerView == null ||
                !playerView.IsMine ||
                playerView.ViewID == 0)
                return;

            if (PhotonNetwork.IsMasterClient)
            {
                TryMasterActivate(
                    playerView.ViewID,
                    PhotonNetwork.LocalPlayer.ActorNumber);
            }
            else
            {
                PhotonNetwork.RaiseEvent(
                    ActivateRequestEvent,
                    new object[]
                    {
                        elevatorId,
                        playerView.ViewID
                    },
                    new RaiseEventOptions
                    {
                        Receivers = ReceiverGroup.MasterClient
                    },
                    SendOptions.SendReliable);
            }
        }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent == null ||
                photonEvent.Code != ActivateRequestEvent ||
                !PhotonNetwork.InRoom ||
                !PhotonNetwork.IsMasterClient)
                return;

            object[] payload = photonEvent.CustomData as object[];

            if (payload == null ||
                payload.Length != 2 ||
                !(payload[0] is string id) ||
                id != elevatorId ||
                !(payload[1] is int viewId))
                return;

            TryMasterActivate(viewId, photonEvent.Sender);
        }

        private void TryMasterActivate(int playerViewId, int actorNumber)
        {
            if (activated || !PhotonNetwork.IsMasterClient)
                return;

            PhotonView pv = PhotonView.Find(playerViewId);

            if (pv == null || pv.OwnerActorNr != actorNumber)
                return;

            PlayerToolHolder holder = pv.GetComponent<PlayerToolHolder>();
            PlayerInteractor interactor = pv.GetComponent<PlayerInteractor>();
            PlayerHealth health = pv.GetComponent<PlayerHealth>();

            if (holder == null ||
                interactor == null ||
                (health != null && health.IsDead) ||
                !lever.CanInteract(holder) ||
                !interactor.IsCurrentGenericTarget(lever))
                return;

            double start = PhotonNetwork.Time;

            ApplyActivationTime(start, true);

            // Persistent room property, not a buffered RPC.
            PhotonNetwork.CurrentRoom.SetCustomProperties(
                new PhotonHashtable
                {
                    { RoomPropertyKey, start }
                });
        }

        private void FixedUpdate()
        {
            if (platformBody == null ||
                topPoint == null ||
                bottomPoint == null)
                return;

            Vector3 next = EvaluatePosition(CurrentTime);

            FixedStepDelta = fixedPositionReady
                ? next - lastFixedPosition
                : Vector3.zero;

            lastFixedPosition = next;
            fixedPositionReady = true;

            platformBody.MovePosition(next);
        }

        private void Update()
        {
            if (lever != null)
                UpdateLeverPose();
        }

        private void UpdateLeverPose()
        {
            if (lever == null)
                return;

            if (!activated)
            {
                lever.SetPose(0);
                return;
            }

            if (startAutomatically)
            {
                lever.SetPose(2);
                return;
            }

            double seconds = CurrentTime - activatedAt;

            if (seconds < .22)
                lever.SetPose(0);
            else if (seconds < leverAnimationSeconds)
                lever.SetPose(1);
            else
                lever.SetPose(2);
        }

        public Vector3 EvaluatePosition(double networkTime)
        {
            if (topPoint == null || bottomPoint == null)
                return transform.position;

            if (!activated)
                return topPoint.position;

            // Automatic elevators start descending immediately.
            double elapsed =
                networkTime -
                activatedAt -
                (startAutomatically ? 0.0 : leverAnimationSeconds);

            if (elapsed <= 0)
                return topPoint.position;

            double cycle =
                descentSeconds +
                lowerPauseSeconds +
                ascentSeconds +
                upperPauseSeconds;

            double t = elapsed % cycle;

            if (t < descentSeconds)
            {
                return Vector3.LerpUnclamped(
                    topPoint.position,
                    bottomPoint.position,
                    Smooth((float)(t / descentSeconds)));
            }

            t -= descentSeconds;

            if (t < lowerPauseSeconds)
                return bottomPoint.position;

            t -= lowerPauseSeconds;

            if (t < ascentSeconds)
            {
                return Vector3.LerpUnclamped(
                    bottomPoint.position,
                    topPoint.position,
                    Smooth((float)(t / ascentSeconds)));
            }

            return topPoint.position;
        }

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private void OnDrawGizmosSelected()
        {
            if (topPoint == null || bottomPoint == null)
                return;

            Gizmos.color = Color.cyan;

            Gizmos.DrawLine(
                topPoint.position,
                bottomPoint.position);

            Gizmos.DrawWireCube(
                topPoint.position,
                new Vector3(1, .15f, 1));

            Gizmos.DrawWireCube(
                bottomPoint.position,
                new Vector3(1, .15f, 1));
        }
    }
}
