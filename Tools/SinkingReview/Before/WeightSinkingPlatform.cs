
using System;
using System.Collections.Generic;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;
using PhotonHashtable = ExitGames.Client.Photon.Hashtable;

namespace Unoth.DemoGameplay.Dungeon
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(BoxCollider))]
    public class WeightSinkingPlatform : MonoBehaviourPunCallbacks
    {
        [Header("Platform Identity")]
        [SerializeField] private string platformId = "WeightPlatform01";

        [Header("Positions")]
        [SerializeField] private Transform topPoint;
        [SerializeField] private Transform bottomPoint;

        [Header("Movement")]
        [Min(0.25f)]
        [SerializeField] private float onePlayerDescentSeconds = 9f;

        [Min(0f)]
        [SerializeField] private float extraSpeedPerPlayer = 0.75f;

        [Min(0.25f)]
        [SerializeField] private float emptyAscentSeconds = 6f;

        [Header("Player Detection")]
        [Range(0.1f, 0.5f)]
        [SerializeField] private float feetTolerance = 0.25f;

        [Range(0f, 0.3f)]
        [SerializeField] private float detectionDelay = 0.1f;

        [Header("Debug")]
        [SerializeField] private bool showDebug = true;

        private Rigidbody platformBody;
        private BoxCollider platformCollider;

        private readonly Collider[] detected = new Collider[128];
        private readonly HashSet<int> playerIds = new HashSet<int>();

        private double stateTime;
        private float stateDepth;
        private int occupants;

        private int pendingOccupants;
        private float pendingSince;

        private double Now =>
            PhotonNetwork.InRoom
                ? PhotonNetwork.Time
                : Time.timeAsDouble;

        private bool IsAuthority =>
            !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private string StateKey =>
            "UnothWeight:" + gameObject.scene.name + ":" + platformId;

        private void Awake()
        {
            platformBody = GetComponent<Rigidbody>();
            platformCollider = GetComponent<BoxCollider>();

            platformBody.isKinematic = true;
            platformBody.useGravity = false;
            platformBody.interpolation =
                RigidbodyInterpolation.Interpolate;

            platformBody.constraints |=
                RigidbodyConstraints.FreezeRotation;
        }

        private void Start()
        {
            if (topPoint == null || bottomPoint == null)
            {
                Debug.LogError(
                    "[WeightPlatform] Assign TopPoint and BottomPoint.",
                    this);

                enabled = false;
                return;
            }

            if (platformCollider.isTrigger)
            {
                Debug.LogError(
                    "[WeightPlatform] BoxCollider must NOT be a trigger.",
                    this);

                enabled = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(platformId))
            {
                Debug.LogError(
                    "[WeightPlatform] Platform Id cannot be empty.",
                    this);

                enabled = false;
                return;
            }

            LoadState();
            MoveImmediately(GetPosition(Now));
        }

        public override void OnJoinedRoom()
        {
            base.OnJoinedRoom();
            LoadState();
        }

        public override void OnLeftRoom()
        {
            base.OnLeftRoom();

            stateTime = Now;
            stateDepth = 0f;
            occupants = 0;
            pendingOccupants = 0;

            if (topPoint != null)
                MoveImmediately(topPoint.position);
        }

        public override void OnMasterClientSwitched(
            Photon.Realtime.Player newMasterClient)
        {
            base.OnMasterClientSwitched(newMasterClient);
            LoadState();
        }

        public override void OnRoomPropertiesUpdate(
            PhotonHashtable changedProperties)
        {
            base.OnRoomPropertiesUpdate(changedProperties);

            if (changedProperties != null &&
                changedProperties.ContainsKey(StateKey))
            {
                LoadState();
            }
        }

        private void LoadState()
        {
            stateTime = Now;
            stateDepth = 0f;
            occupants = 0;

            if (PhotonNetwork.InRoom &&
                PhotonNetwork.CurrentRoom != null &&
                PhotonNetwork.CurrentRoom.CustomProperties
                    .TryGetValue(StateKey, out object raw) &&
                raw is object[] values &&
                values.Length == 3)
            {
                stateTime = Convert.ToDouble(values[0]);
                stateDepth = Mathf.Clamp01(
                    Convert.ToSingle(values[1]));

                occupants = Mathf.Max(
                    0, Convert.ToInt32(values[2]));
            }

            pendingOccupants = occupants;
            pendingSince = Time.time;
        }

        private float GetDepth(double time)
        {
            float elapsed = (float)Math.Max(
                0.0, time - stateTime);

            float speed;

            if (occupants > 0)
            {
                float multiplier =
                    1f + (occupants - 1) * extraSpeedPerPlayer;

                speed = multiplier /
                    Mathf.Max(0.25f, onePlayerDescentSeconds);
            }
            else
            {
                speed = -1f /
                    Mathf.Max(0.25f, emptyAscentSeconds);
            }

            return Mathf.Clamp01(
                stateDepth + elapsed * speed);
        }

        private Vector3 GetPosition(double time)
        {
            return Vector3.Lerp(
                topPoint.position,
                bottomPoint.position,
                GetDepth(time));
        }

        private void FixedUpdate()
        {
            if (topPoint == null || bottomPoint == null)
                return;

            if (IsAuthority)
                UpdateOccupants();

            Vector3 destination = GetPosition(Now);
            platformBody.MovePosition(destination);
        }

        private void UpdateOccupants()
        {
            int count = CountStandingPlayers();

            if (count != pendingOccupants)
            {
                pendingOccupants = count;
                pendingSince = Time.time;
            }

            if (pendingOccupants != occupants &&
                Time.time - pendingSince >= detectionDelay)
            {
                ChangeOccupants(pendingOccupants);
            }
        }

        private int CountStandingPlayers()
        {
            Bounds bounds = platformCollider.bounds;

            float topY = bounds.max.y;

            Vector3 center = new Vector3(
                bounds.center.x,
                topY + 0.1f,
                bounds.center.z);

            Vector3 halfSize = new Vector3(
                Mathf.Max(0.05f, bounds.extents.x - 0.05f),
                0.35f,
                Mathf.Max(0.05f, bounds.extents.z - 0.05f));

            int hitCount = Physics.OverlapBoxNonAlloc(
                center,
                halfSize,
                detected,
                Quaternion.identity,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);

            playerIds.Clear();

            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = detected[i];

                if (hit == null || !hit.enabled)
                    continue;

                PlayerActionsBehaviour player =
                    hit.GetComponentInParent<PlayerActionsBehaviour>();

                if (player == null || !player.isActiveAndEnabled)
                    continue;

                PlayerHealth health =
                    player.GetComponent<PlayerHealth>();

                if (health != null && health.IsDead)
                    continue;

                PlayerJumpAbility jump =
                    player.GetComponent<PlayerJumpAbility>();

                if (jump != null && jump.IsJumping)
                    continue;

                Collider body = player.BodyCollider;

                if (body == null || !body.enabled)
                    continue;

                float feetY = body.bounds.min.y;

                if (Mathf.Abs(feetY - topY) > feetTolerance)
                    continue;

                PhotonView view =
                    player.GetComponent<PhotonView>();

                int id = view != null && view.ViewID > 0
                    ? view.ViewID
                    : player.GetInstanceID();

                playerIds.Add(id);
            }

            return playerIds.Count;
        }

        private void ChangeOccupants(int newCount)
        {
            double currentTime = Now;

            // Preserve current height before changing speed.
            float currentDepth = GetDepth(currentTime);

            stateTime = currentTime;
            stateDepth = currentDepth;
            occupants = newCount;

            if (showDebug)
            {
                Debug.Log(
                    "[WeightPlatform] Players: " + occupants +
                    " | Depth: " + currentDepth.ToString("F2"),
                    this);
            }

            if (PhotonNetwork.InRoom &&
                PhotonNetwork.IsMasterClient &&
                PhotonNetwork.CurrentRoom != null)
            {
                PhotonNetwork.CurrentRoom.SetCustomProperties(
                    new PhotonHashtable
                    {
                        {
                            StateKey,
                            new object[]
                            {
                                currentTime,
                                currentDepth,
                                occupants
                            }
                        }
                    });
            }
        }

        private void MoveImmediately(Vector3 position)
        {
            platformBody.position = position;
            transform.position = position;
            Physics.SyncTransforms();
        }

        private void OnDrawGizmosSelected()
        {
            if (topPoint == null || bottomPoint == null)
                return;

            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(topPoint.position, 0.3f);

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(bottomPoint.position, 0.3f);

            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(
                topPoint.position,
                bottomPoint.position);
        }
    }
}
