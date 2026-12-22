using System;
using System.Collections.Generic;
using System.Text;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;
using PhotonHashtable = ExitGames.Client.Photon.Hashtable;

namespace Unoth.DemoGameplay.Dungeon
{
    // Each authored scene cube works independently. No manual ID or destination objects.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WeightSinkingPlatform : MonoBehaviourPunCallbacks
    {
        [Header("Independent vertical sinking")]
        [Min(0.1f)]
        [SerializeField] private float sinkDistance = 3f;

        [Min(0.25f)]
        [SerializeField] private float onePlayerDescentSeconds = 7.5f;

        [Min(0f)]
        [SerializeField] private float extraSpeedPerPlayer = 0.75f;

        [Min(0.25f)]
        [SerializeField] private float emptyAscentSeconds = 6f;

        [Header("Grounded player detection")]
        [Range(0.08f, 0.4f)]
        [SerializeField] private float feetTolerance = 0.25f;

        [Range(0f, 0.3f)]
        [SerializeField] private float detectionDelay = 0.1f;

        [Header("Diagnostics")]
        [SerializeField] private bool showDebug;

        // Migration-only references left serialized so old invisible destination
        // markers can have their accidental SOLID colliders turned off.
        // These markers are NOT used for movement anymore.
        [SerializeField, HideInInspector] private Transform topPoint;
        [SerializeField, HideInInspector] private Transform bottomPoint;

        private Rigidbody platformBody;
        private Collider supportCollider;
        private Vector3 originalWorldPosition;
        private Vector3 previousFixedPosition;
        private bool previousFixedPositionReady;
        private string roomStateKey;

        private readonly Collider[] nearbyColliders = new Collider[96];
        private readonly HashSet<int> countedPlayers = new HashSet<int>();

        private double stateTime;
        private float stateDepth;
        private int occupants;
        private int pendingOccupants;
        private float pendingSince;

        public Vector3 FixedStepDelta { get; private set; }
        public int OccupantCount => occupants;

        private double Now => PhotonNetwork.InRoom
            ? PhotonNetwork.Time
            : Time.timeAsDouble;

        private bool IsAuthority => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

        private void Awake()
        {
            platformBody = GetComponent<Rigidbody>();
            originalWorldPosition = transform.position;
            roomStateKey = BuildRoomKey();

            platformBody.isKinematic = true;
            platformBody.useGravity = false;
            platformBody.interpolation = RigidbodyInterpolation.Interpolate;
            platformBody.constraints |= RigidbodyConstraints.FreezeRotation;

            // Use the actual authored solid mesh, not the extra 1x1x1 box
            // that was incorrectly added to every platform.
            MeshCollider mesh = GetComponent<MeshCollider>();
            BoxCollider extraBox = GetComponent<BoxCollider>();
            if (mesh != null && mesh.enabled && mesh.sharedMesh != null)
            {
                supportCollider = mesh;
                if (extraBox != null && extraBox.enabled)
                    extraBox.enabled = false;
            }
            else if (extraBox != null && extraBox.enabled && !extraBox.isTrigger)
            {
                supportCollider = extraBox;
            }

            // Prior TopPoint/BottomPoint objects are invisible cubes with
            // active BoxColliders. They must not become invisible obstacles.
            DisableOldMarkerCollider(topPoint);
            DisableOldMarkerCollider(bottomPoint);
        }

        private void Start()
        {
            if (supportCollider == null || supportCollider.isTrigger)
            {
                Debug.LogError(
                    "[SinkingCube] A solid MeshCollider or BoxCollider is required.", this);
                enabled = false;
                return;
            }

            LoadState();
            MoveImmediately(PositionAt(Now));
        }

        private string BuildRoomKey()
        {
            // Stable for identical, authored Unity scenes, even if GameObject
            // names are duplicated. No inspector IDs or per-client random IDs.
            Stack<int> path = new Stack<int>();
            Transform current = transform;
            while (current != null)
            {
                path.Push(current.GetSiblingIndex());
                current = current.parent;
            }

            StringBuilder key = new StringBuilder("UnothWeight:");
            key.Append(gameObject.scene.path);
            while (path.Count > 0)
                key.Append('/').Append(path.Pop());
            return key.ToString();
        }

        private static void DisableOldMarkerCollider(Transform marker)
        {
            if (marker == null)
                return;

            // Narrow migration guard: these are the old marker prefabs,
            // not genuine platforms or dungeon walls.
            if (!marker.name.StartsWith("ElevatorTopPoint_", StringComparison.Ordinal) &&
                !marker.name.StartsWith("ElevatorBottomPoint_", StringComparison.Ordinal))
                return;

            Collider[] oldColliders = marker.GetComponents<Collider>();
            for (int i = 0; i < oldColliders.Length; i++)
            {
                if (oldColliders[i] != null)
                    oldColliders[i].enabled = false;
            }
        }

        public override void OnJoinedRoom()
        {
            base.OnJoinedRoom();
            LoadState();
            MoveImmediately(PositionAt(Now));
        }

        public override void OnLeftRoom()
        {
            base.OnLeftRoom();
            stateTime = Now;
            stateDepth = 0f;
            occupants = 0;
            pendingOccupants = 0;
            MoveImmediately(originalWorldPosition);
        }

        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            base.OnMasterClientSwitched(newMasterClient);
            LoadState();
        }

        public override void OnRoomPropertiesUpdate(PhotonHashtable changedProperties)
        {
            base.OnRoomPropertiesUpdate(changedProperties);
            if (changedProperties != null && changedProperties.ContainsKey(roomStateKey))
                LoadState();
        }

        private void LoadState()
        {
            stateTime = Now;
            stateDepth = 0f;
            occupants = 0;

            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null &&
                PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(roomStateKey, out object raw) &&
                raw is object[] values && values.Length == 3)
            {
                stateTime = Convert.ToDouble(values[0]);
                stateDepth = Mathf.Clamp01(Convert.ToSingle(values[1]));
                occupants = Mathf.Max(0, Convert.ToInt32(values[2]));
            }

            pendingOccupants = occupants;
            pendingSince = Time.time;
        }

        private float DepthAt(double time)
        {
            float elapsed = (float)Math.Max(0.0, time - stateTime);
            float speed = occupants == 0
                ? -1f / Mathf.Max(0.25f, emptyAscentSeconds)
                : (1f + (occupants - 1) * extraSpeedPerPlayer) /
                  Mathf.Max(0.25f, onePlayerDescentSeconds);

            return Mathf.Clamp01(stateDepth + elapsed * speed);
        }

        private Vector3 PositionAt(double time)
        {
            return originalWorldPosition + Vector3.down * (sinkDistance * DepthAt(time));
        }

        private void FixedUpdate()
        {
            if (supportCollider == null || !supportCollider.enabled)
                return;

            if (IsAuthority)
                UpdateOccupants();

            Vector3 next = PositionAt(Now);
            FixedStepDelta = previousFixedPositionReady
                ? next - previousFixedPosition
                : Vector3.zero;

            previousFixedPosition = next;
            previousFixedPositionReady = true;
            platformBody.MovePosition(next);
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
                ChangeOccupants(pendingOccupants);
        }

        private int CountStandingPlayers()
        {
            // Bounds of the REAL MeshCollider, not the former 1x1x1 BoxCollider.
            Bounds surface = supportCollider.bounds;
            Vector3 searchCenter = new Vector3(
                surface.center.x, surface.max.y + 0.30f, surface.center.z);
            Vector3 halfExtents = new Vector3(
                surface.extents.x + 0.15f, 0.72f, surface.extents.z + 0.15f);

            int hits = Physics.OverlapBoxNonAlloc(
                searchCenter, halfExtents, nearbyColliders,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);

            countedPlayers.Clear();
            for (int i = 0; i < hits; i++)
            {
                Collider candidate = nearbyColliders[i];
                if (candidate == null || !candidate.enabled)
                    continue;

                PlayerActionsBehaviour player =
                    candidate.GetComponentInParent<PlayerActionsBehaviour>();
                if (player == null || !player.isActiveAndEnabled ||
                    !player.gameObject.activeInHierarchy)
                    continue;

                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health != null && health.IsDead)
                    continue;

                PlayerJumpAbility jump = player.GetComponent<PlayerJumpAbility>();
                if (jump != null && jump.IsJumping)
                    continue;

                Collider body = player.BodyCollider;
                if (body == null || !body.enabled)
                    continue;

                // The center of THIS player's feet must be supported by THIS
                // cube's collider. Adjacent cubes cannot claim that player.
                float footY = body.bounds.min.y;
                Vector3 footXZ = body.bounds.center;
                Ray footRay = new Ray(
                    new Vector3(footXZ.x, footY + 0.35f, footXZ.z),
                    Vector3.down);

                if (!supportCollider.Raycast(footRay, out RaycastHit support, 0.75f))
                    continue;
                if (support.normal.y < 0.55f)
                    continue;
                if (Mathf.Abs(footY - support.point.y) > feetTolerance)
                    continue;

                PhotonView view = player.GetComponent<PhotonView>();
                int playerKey = view != null && view.ViewID > 0
                    ? view.ViewID
                    : player.GetInstanceID();
                countedPlayers.Add(playerKey);
            }

            return countedPlayers.Count;
        }

        private void ChangeOccupants(int count)
        {
            double time = Now;
            float depth = DepthAt(time); // preserve current height when speed changes
            stateTime = time;
            stateDepth = depth;
            occupants = count;

            if (showDebug)
                Debug.Log("[SinkingCube] " + name + " players=" + occupants +
                          " depth=" + depth.ToString("F2"), this);

            if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient &&
                PhotonNetwork.CurrentRoom != null)
            {
                PhotonNetwork.CurrentRoom.SetCustomProperties(
                    new PhotonHashtable
                    {
                        { roomStateKey, new object[] { time, depth, occupants } }
                    });
            }
        }

        private void MoveImmediately(Vector3 position)
        {
            if (platformBody == null)
                return;

            platformBody.position = position;
            transform.position = position;
            previousFixedPosition = position;
            previousFixedPositionReady = true;
            FixedStepDelta = Vector3.zero;
            Physics.SyncTransforms();
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 top = Application.isPlaying ? originalWorldPosition : transform.position;
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(top, Vector3.one * 0.3f);
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(top + Vector3.down * sinkDistance, Vector3.one * 0.3f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(top, top + Vector3.down * sinkDistance);
        }
    }
}
