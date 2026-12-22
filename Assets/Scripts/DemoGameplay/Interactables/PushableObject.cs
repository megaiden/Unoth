
using System;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.World;
using PhotonHashtable = ExitGames.Client.Photon.Hashtable;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(BoxCollider))]
    [RequireComponent(typeof(PhotonView))]
    public class PushableObject : MonoBehaviourPunCallbacks
    {
        [Header("Push Movement")]
        [Min(0.05f)]
        [SerializeField] private float pushSpeed = 1.1f;

        [Min(0.05f)]
        [SerializeField] private float pullSpeed = 1.05f;

        [Min(0.05f)]
        [SerializeField] private float grabDistance = 0.4f;

        [Range(0.5f, 1f)]
        [SerializeField] private float gripAlignment = 0.8f;

        [SerializeField] private bool requireGroundSupport = true;
        [SerializeField] private bool cardinalDirectionsOnly = true;

        [Min(0f)]
        [SerializeField] private float obstacleSkin = 0.02f;

        [Header("Optional Puzzle Drop")]

        [Tooltip("Allow the box to be pushed off ledges.")]
        [SerializeField] private bool fallOffLedges = false;

        [Tooltip("Fall automatically when the supporting stone is destroyed.")]
        [SerializeField] private bool fallWhenSupportDestroyed = false;

        [Min(0.25f)]
        [SerializeField] private float supportCheckDistance = 0.6f;

        [Min(0.1f)]
        [SerializeField] private float settleSeconds = 0.3f;

        [Header("References")]
        [SerializeField] private Rigidbody pushRigidbody;
        [SerializeField] private BoxCollider pushCollider;

        [Header("Drag Audio")]
        [SerializeField] private AudioSource dragAudioSource;
        [SerializeField] private AudioClip dragLoop;

        [Min(0.00001f)]
        [SerializeField] private float movementSoundThreshold = 0.0004f;

        [Min(0.02f)]
        [SerializeField] private float soundStopDelay = 0.12f;

        [Header("Runtime Drop Status")]
        [SerializeField] private string dropStatus = "Pushable";

        private const int DropNone = 0;
        private const int DropFalling = 1;
        private const int DropResting = 2;

        private const float MinPushBeforeFall = 0.18f;
        private const float MinActualDrop = 1.0f;

        private readonly RaycastHit[] castHits =
            new RaycastHit[16];

        private readonly PlanarCollisionProbe collisionProbe =
            new PlanarCollisionProbe();

        private Vector3 lastObservedPosition;
        private float lastMovementTime = -999f;
        private float groundY;

        private int controllingPlayerId;
        private int controllingActor;
        private double leaseUntil;
        private double nextControlRequest;
        private int leaseRevision;
        private bool releasingControl;

        private int dropPhase;
        private int unsupportedSteps;

        private float pushedDistance;
        private float fallStartY;
        private float restingTime;
        private float lastFallY;
        private float stalledFallSeconds;

        // NEW: Remember that this box had real support.
        private bool hasHadSupport;

        private int dropRevision;
        private int appliedDropRevision = -1;
        private bool? lastPhysicsAuthority;

        private static double Now =>
            PhotonNetwork.InRoom
                ? PhotonNetwork.Time
                : Time.timeAsDouble;

        private bool IsPhysicsAuthority =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private bool DropEnabled =>
            fallOffLedges || fallWhenSupportDestroyed;

        private string DropStateKey =>
            "UnothPushDropV3:" + photonView.ViewID;

        public float PushSpeed => pushSpeed;

        private void Awake()
        {
            if (pushRigidbody == null)
                pushRigidbody = GetComponent<Rigidbody>();

            if (pushCollider == null)
                pushCollider = GetComponent<BoxCollider>();

            if (dragAudioSource == null)
                dragAudioSource = GetComponent<AudioSource>();

            ConfigureRigidbody();
            ConfigureAudio();

            lastObservedPosition = transform.position;

            groundY = transform.position.y;
            fallStartY = groundY;
            lastFallY = groundY;

            dropStatus = "Pushable";
        }

        private void Start()
        {
            if (!DropEnabled)
                return;

            // Detect initial support before the stone breaks.
            hasHadSupport = HasAnyFootprintSupport();

            RestoreDropState();
        }

        public override void OnJoinedRoom()
        {
            base.OnJoinedRoom();

            if (DropEnabled)
                RestoreDropState();
        }

        public override void OnRoomPropertiesUpdate(
            PhotonHashtable changedProperties)
        {
            base.OnRoomPropertiesUpdate(changedProperties);

            if (!DropEnabled ||
                changedProperties == null ||
                photonView.ViewID == 0)
                return;

            if (changedProperties.TryGetValue(
                DropStateKey, out object state))
            {
                ApplyDropState(state);
            }
        }

        private void ConfigureRigidbody()
        {
            if (pushRigidbody == null)
                return;

            pushRigidbody.isKinematic = true;
            pushRigidbody.useGravity = false;

            pushRigidbody.interpolation =
                RigidbodyInterpolation.Interpolate;

            pushRigidbody.collisionDetectionMode =
                CollisionDetectionMode.ContinuousSpeculative;

            pushRigidbody.constraints =
                RigidbodyConstraints.FreezePositionY |
                RigidbodyConstraints.FreezeRotation;
        }

        private void ConfigureAudio()
        {
            if (dragAudioSource == null)
                return;

            dragAudioSource.playOnAwake = false;
            dragAudioSource.loop = true;

            if (dragLoop != null)
                dragAudioSource.clip = dragLoop;
        }

        private void Update()
        {
            UpdateDragAudioFromActualMovement();

            if (PhotonNetwork.InRoom &&
                PhotonNetwork.IsMasterClient &&
                controllingActor != 0)
            {
                PhotonView controller =
                    PhotonView.Find(controllingPlayerId);

                PlayerActionsBehaviour player =
                    controller != null
                        ? controller.GetComponent<PlayerActionsBehaviour>()
                        : null;

                if (Now > leaseUntil ||
                    player == null ||
                    !player.CanManipulate)
                {
                    MasterRelease();
                }
            }
        }

        public bool CanGrip(
            PlayerActionsBehaviour player,
            Vector3 facing)
        {
            if (!CanMaintainGrip(player, facing))
                return false;

            Vector3 contact =
                PlanarCollisionProbe.ClosestPoint(
                    pushCollider,
                    PlanarCollisionProbe.PhysicsBounds(
                        player.BodyCollider).center);

            Vector3 reach =
                contact -
                PlanarCollisionProbe.ClosestPoint(
                    player.BodyCollider, contact);

            reach.y = 0f;

            return collisionProbe.CanMove(
                player.BodyCollider,
                reach,
                player.transform,
                transform);
        }

        public bool CanMaintainGrip(
            PlayerActionsBehaviour player,
            Vector3 facing)
        {
            // Only block interaction while actually falling.
            if (DropEnabled && dropPhase == DropFalling)
                return false;

            if (!isActiveAndEnabled ||
                player == null ||
                !player.CanManipulate ||
                player.BodyCollider == null)
                return false;

            if (controllingActor != 0 &&
                Now <= leaseUntil &&
                controllingPlayerId != player.photonView.ViewID)
                return false;

            Bounds body =
                PlanarCollisionProbe.PhysicsBounds(
                    player.BodyCollider);

            Bounds cubeBounds =
                PlanarCollisionProbe.PhysicsBounds(
                    pushCollider);

            Vector3 towards =
                cubeBounds.center - body.center;

            towards.y = 0f;

            if (towards.sqrMagnitude < 0.001f ||
                Vector3.Dot(
                    towards.normalized, facing) < gripAlignment)
                return false;

            Vector3 contact =
                PlanarCollisionProbe.ClosestPoint(
                    pushCollider, body.center);

            Vector3 nearestBody =
                PlanarCollisionProbe.ClosestPoint(
                    player.BodyCollider, contact);

            if (Vector3.Distance(
                contact, nearestBody) > grabDistance)
                return false;

            if (body.max.y < cubeBounds.min.y ||
                body.min.y > cubeBounds.max.y)
                return false;

            return true;
        }

        public Vector3 TryMoveGripped(
            PlayerActionsBehaviour player,
            Vector3 input,
            Vector3 facing,
            float dt)
        {
            if (player == null ||
                !player.IsGloveActionHeld ||
                !player.IsGrippingCube(this) ||
                !CanMaintainGrip(player, facing))
                return Vector3.zero;

            if (!EnsureControl(player))
                return Vector3.zero;

            input.y = 0f;

            if (input.sqrMagnitude < 0.0001f ||
                dt <= 0f)
                return Vector3.zero;

            Vector3 direction =
                cardinalDirectionsOnly
                    ? GetCardinalDirection(input)
                    : input.normalized;

            float speed =
                Vector3.Dot(direction, facing) < -0.2f
                    ? pullSpeed
                    : pushSpeed;

            Vector3 delta =
                direction *
                (speed *
                player.EffectiveMovementMultiplier *
                Mathf.Clamp01(input.magnitude) *
                dt);

            if (!CanMovePair(player, delta))
                return Vector3.zero;

            // Preserve current Y, including after a fall.
            Vector3 currentPosition =
                pushRigidbody.position;

            Vector3 cubePosition =
                currentPosition + delta;

            cubePosition.y = currentPosition.y;

            pushRigidbody.MovePosition(cubePosition);

            player.Body.MovePosition(
                player.Body.position + delta);

            if (DropEnabled)
                pushedDistance += delta.magnitude;

            return delta;
        }

        private bool CanMovePair(
            PlayerActionsBehaviour player,
            Vector3 delta)
        {
            int mask = Physics.AllLayers;

            if (!collisionProbe.CanMove(
                pushCollider,
                delta,
                transform,
                player.transform,
                mask,
                obstacleSkin))
                return false;

            if (!collisionProbe.CanMove(
                player.BodyCollider,
                delta,
                player.transform,
                transform,
                mask,
                obstacleSkin))
                return false;

            if (!requireGroundSupport && !fallOffLedges)
                return true;

            Bounds playerBounds =
                PlanarCollisionProbe.PhysicsBounds(
                    player.BodyCollider);

            // Never push Naika into an unsupported area.
            if (!HasSupportAt(
                playerBounds.center + delta,
                playerBounds.min.y + 0.15f,
                player.transform))
                return false;

            // Ledge-drop boxes can move beyond their support.
            if (fallOffLedges)
                return true;

            if (!requireGroundSupport)
                return true;

            // Preserve original movement rules
            // for normal boxes.
            Bounds bounds =
                PlanarCollisionProbe.PhysicsBounds(
                    pushCollider);

            Vector3 center = bounds.center + delta;
            float y = bounds.min.y + 0.15f;

            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 origin = new Vector3(
                        center.x +
                        x * bounds.extents.x * 0.95f,
                        y,
                        center.z +
                        z * bounds.extents.z * 0.95f);

                    if (!HasSupportAt(
                        origin,
                        y,
                        player.transform))
                        return false;
                }
            }

            return true;
        }

        private bool HasSupportAt(
            Vector3 point,
            float originY,
            Transform player)
        {
            point.y = originY;

            int count = Physics.RaycastNonAlloc(
                point,
                Vector3.down,
                castHits,
                0.55f,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);

            if (count == castHits.Length)
                return false;

            for (int i = 0; i < count; i++)
            {
                Collider hit = castHits[i].collider;

                if (hit == null)
                    continue;

                if (hit.transform.IsChildOf(transform) ||
                    hit.transform.IsChildOf(player))
                    continue;

                if (castHits[i].normal.y > 0.65f)
                    return true;
            }

            return false;
        }

        private void FixedUpdate()
        {
            if (!DropEnabled ||
                pushRigidbody == null ||
                pushCollider == null)
                return;

            bool ownsPhysics = IsPhysicsAuthority;

            if (lastPhysicsAuthority != ownsPhysics)
            {
                lastPhysicsAuthority = ownsPhysics;
                ConfigureDropBody();
            }

            if (!ownsPhysics)
                return;

            if (dropPhase != DropFalling)
            {
                bool hasSupport =
                    HasAnyFootprintSupport();

                // Remember that the box was resting
                // on an actual solid surface.
                if (hasSupport)
                    hasHadSupport = true;

                // Existing ledge-pushing behavior.
                bool pushedOffLedge =
                    fallOffLedges &&
                    pushedDistance >= MinPushBeforeFall;

                // NEW: a supporting pillar disappeared.
                // No player push is required.
                bool lostDestructibleSupport =
                    fallWhenSupportDestroyed &&
                    hasHadSupport;

                bool allowFall =
                    pushedOffLedge ||
                    lostDestructibleSupport;

                if (!allowFall)
                {
                    unsupportedSteps = 0;
                    return;
                }

                unsupportedSteps = hasSupport
                    ? 0
                    : unsupportedSteps + 1;

                if (unsupportedSteps >= 2)
                    BeginFall();

                return;
            }

            float currentY =
                pushRigidbody.position.y;

            bool nearlyStopped =
                Mathf.Abs(
                    pushRigidbody.velocity.y) <= 0.12f;

            if (nearlyStopped && HasEnoughSupport())
                restingTime += Time.fixedDeltaTime;
            else
                restingTime = 0f;

            if (restingTime >= settleSeconds)
            {
                FinishFall();
                return;
            }

            if (nearlyStopped &&
                Mathf.Abs(currentY - lastFallY) < 0.003f)
            {
                stalledFallSeconds +=
                    Time.fixedDeltaTime;
            }
            else
            {
                stalledFallSeconds = 0f;
            }

            lastFallY = currentY;

            if (stalledFallSeconds >= 0.5f &&
                fallStartY - currentY < MinActualDrop)
            {
                ReturnToPushable(
                    "Cube caught near upper ledge");
            }
        }

        private bool HasAnyFootprintSupport()
        {
            Bounds b =
                PlanarCollisionProbe.PhysicsBounds(
                    pushCollider);

            float y = b.min.y + 0.17f;

            float insetX =
                b.extents.x * 0.96f;

            float insetZ =
                b.extents.z * 0.96f;

            // Check support at 9 points under the box.
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (SupportBelow(
                        b.center.x + insetX * x,
                        b.center.z + insetZ * z,
                        y))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool HasEnoughSupport()
        {
            Bounds b =
                PlanarCollisionProbe.PhysicsBounds(
                    pushCollider);

            float insetX =
                b.extents.x * 0.78f;

            float insetZ =
                b.extents.z * 0.78f;

            float y = b.min.y + 0.17f;

            if (SupportBelow(
                b.center.x,
                b.center.z,
                y))
                return true;

            int corners = 0;

            if (SupportBelow(
                b.center.x - insetX,
                b.center.z - insetZ, y))
                corners++;

            if (SupportBelow(
                b.center.x - insetX,
                b.center.z + insetZ, y))
                corners++;

            if (SupportBelow(
                b.center.x + insetX,
                b.center.z - insetZ, y))
                corners++;

            if (SupportBelow(
                b.center.x + insetX,
                b.center.z + insetZ, y))
                corners++;

            return corners >= 2;
        }

        private bool SupportBelow(
            float x,
            float z,
            float y)
        {
            Vector3 origin =
                new Vector3(x, y, z);

            float length =
                Mathf.Max(
                    0.25f,
                    supportCheckDistance);

            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                castHits,
                length,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider surface =
                    castHits[i].collider;

                if (surface == null)
                    continue;

                if (surface.transform.IsChildOf(transform))
                    continue;

                if (surface.GetComponentInParent
                    <PlayerActionsBehaviour>() != null)
                    continue;

                if (castHits[i].normal.y > 0.65f)
                    return true;
            }

            return false;
        }

        private void BeginFall()
        {
            if (dropPhase == DropFalling ||
                !IsPhysicsAuthority)
                return;

            dropPhase = DropFalling;

            fallStartY =
                pushRigidbody.position.y;

            lastFallY = fallStartY;

            restingTime = 0f;
            stalledFallSeconds = 0f;

            dropStatus = "Falling";

            ConfigureDropBody();
            PublishDropState();

            Debug.Log(
                "[PushableObject] Falling: " + name,
                this);
        }

        private void FinishFall()
        {
            if (dropPhase != DropFalling ||
                !IsPhysicsAuthority)
                return;

            if (fallStartY -
                pushRigidbody.position.y <
                MinActualDrop)
            {
                ReturnToPushable(
                    "Insufficient drop height");
                return;
            }

            if (!pushRigidbody.isKinematic)
                pushRigidbody.velocity = Vector3.zero;

            // Adopt the NEW floor height.
            groundY = pushRigidbody.position.y;

            pushedDistance = 0f;
            unsupportedSteps = 0;
            restingTime = 0f;
            stalledFallSeconds = 0f;

            hasHadSupport = true;

            // Landing does not disable pushing.
            dropPhase = DropResting;

            dropStatus =
                "Grounded (pushable at new height)";

            ConfigureDropBody();
            PublishDropState();

            Debug.Log(
                "[PushableObject] Landed: " +
                name + " Y=" + groundY,
                this);
        }

        private void ReturnToPushable(string reason)
        {
            if (pushRigidbody == null ||
                !IsPhysicsAuthority)
                return;

            if (!pushRigidbody.isKinematic)
                pushRigidbody.velocity = Vector3.zero;

            dropPhase = DropNone;

            groundY =
                pushRigidbody.position.y;

            pushedDistance = 0f;
            unsupportedSteps = 0;
            restingTime = 0f;
            stalledFallSeconds = 0f;

            hasHadSupport = HasAnyFootprintSupport();

            dropStatus =
                "Pushable (recovered)";

            ConfigureDropBody();
            PublishDropState();

            Debug.Log(
                "[PushableObject] " +
                reason + ": " + name,
                this);
        }

        private void ConfigureDropBody()
        {
            if (pushRigidbody == null ||
                !DropEnabled)
                return;

            if (dropPhase != DropFalling)
            {
                // Normal pushing, at whatever
                // floor height the cube reached.
                ConfigureRigidbody();
                return;
            }

            if (IsPhysicsAuthority)
            {
                pushRigidbody.isKinematic = false;
                pushRigidbody.useGravity = true;

                pushRigidbody.constraints =
                    RigidbodyConstraints.FreezePositionX |
                    RigidbodyConstraints.FreezePositionZ |
                    RigidbodyConstraints.FreezeRotation;

                pushRigidbody.collisionDetectionMode =
                    CollisionDetectionMode.ContinuousDynamic;
            }
            else
            {
                if (!pushRigidbody.isKinematic)
                    pushRigidbody.velocity = Vector3.zero;

                pushRigidbody.isKinematic = true;
                pushRigidbody.useGravity = false;

                pushRigidbody.constraints =
                    RigidbodyConstraints.FreezeAll;
            }
        }

        private void PublishDropState()
        {
            if (!PhotonNetwork.InRoom ||
                PhotonNetwork.CurrentRoom == null ||
                photonView.ViewID == 0)
                return;

            if (PhotonNetwork.CurrentRoom.CustomProperties
                .TryGetValue(
                    DropStateKey,
                    out object previous))
            {
                object[] existing =
                    previous as object[];

                if (existing != null &&
                    existing.Length == 5 &&
                    existing[0] is int)
                {
                    dropRevision = Mathf.Max(
                        dropRevision,
                        (int)existing[0]);
                }
            }

            dropRevision++;
            appliedDropRevision = dropRevision;

            Vector3 p =
                pushRigidbody.position;

            PhotonNetwork.CurrentRoom.SetCustomProperties(
                new PhotonHashtable
                {
                    {
                        DropStateKey,
                        new object[]
                        {
                            dropRevision,
                            dropPhase,
                            p.x,
                            p.y,
                            p.z
                        }
                    }
                });
        }

        private void RestoreDropState()
        {
            if (!PhotonNetwork.InRoom ||
                PhotonNetwork.CurrentRoom == null ||
                photonView.ViewID == 0)
                return;

            if (PhotonNetwork.CurrentRoom.CustomProperties
                .TryGetValue(
                    DropStateKey,
                    out object state))
            {
                ApplyDropState(state);
            }
        }

        private void ApplyDropState(object state)
        {
            object[] values = state as object[];

            if (values == null ||
                values.Length != 5 ||
                !(values[0] is int) ||
                !(values[1] is int))
                return;

            int revision = (int)values[0];
            int newPhase = (int)values[1];

            if (revision <= appliedDropRevision ||
                newPhase < DropNone ||
                newPhase > DropResting)
                return;

            Vector3 position;

            try
            {
                position = new Vector3(
                    Convert.ToSingle(values[2]),
                    Convert.ToSingle(values[3]),
                    Convert.ToSingle(values[4]));
            }
            catch (Exception)
            {
                return;
            }

            appliedDropRevision = revision;

            dropRevision = Mathf.Max(
                dropRevision, revision);

            dropPhase = newPhase;

            dropStatus = newPhase == DropFalling
                ? "Falling"
                : newPhase == DropResting
                    ? "Grounded (pushable at new height)"
                    : "Pushable";

            if (newPhase != DropFalling)
            {
                groundY = position.y;
                pushedDistance = 0f;
                unsupportedSteps = 0;
                restingTime = 0f;

                hasHadSupport = true;
            }

            ConfigureDropBody();

            if (newPhase != DropFalling &&
                !IsPhysicsAuthority)
            {
                pushRigidbody.position = position;
                transform.position = position;

                Physics.SyncTransforms();
            }
        }

        private bool EnsureControl(
            PlayerActionsBehaviour player)
        {
            if (!player.CanManipulate)
                return false;

            if (!PhotonNetwork.InRoom)
                return true;

            if (player.photonView == null ||
                !player.photonView.IsMine ||
                photonView.ViewID == 0)
                return false;

            releasingControl = false;

            if (Now >= nextControlRequest)
            {
                nextControlRequest = Now + 0.2d;

                photonView.RPC(
                    nameof(RPC_RequestControl),
                    RpcTarget.MasterClient,
                    player.photonView.ViewID);
            }

            return HasControl(player);
        }

        public bool HasControl(
            PlayerActionsBehaviour player)
        {
            return !PhotonNetwork.InRoom ||
                (!releasingControl &&
                photonView.IsMine &&
                player != null &&
                controllingPlayerId ==
                player.photonView.ViewID &&
                Now < leaseUntil);
        }

        [PunRPC]
        private void RPC_RequestControl(
            int playerId,
            PhotonMessageInfo info)
        {
            if (!PhotonNetwork.IsMasterClient)
                return;

            PhotonView view =
                PhotonView.Find(playerId);

            if (view == null ||
                view.OwnerActorNr != info.Sender.ActorNumber)
                return;

            PlayerActionsBehaviour player =
                view.GetComponent<PlayerActionsBehaviour>();

            if (player == null ||
                !player.CanManipulate ||
                player.BodyCollider == null)
                return;

            Vector3 nearest =
                PlanarCollisionProbe.ClosestPoint(
                    pushCollider,
                    PlanarCollisionProbe.PhysicsBounds(
                        player.BodyCollider).center);

            if (Vector3.Distance(
                nearest,
                PlanarCollisionProbe.ClosestPoint(
                    player.BodyCollider, nearest)) >
                grabDistance + 0.35f)
                return;

            if (controllingActor != 0 &&
                Now < leaseUntil &&
                controllingPlayerId != playerId)
                return;

            controllingPlayerId = playerId;
            controllingActor = info.Sender.ActorNumber;

            leaseUntil = Now + 0.8d;

            if (photonView.OwnerActorNr != controllingActor)
                photonView.TransferOwnership(controllingActor);

            photonView.RPC(
                nameof(RPC_ControlState),
                RpcTarget.All,
                controllingPlayerId,
                controllingActor,
                leaseUntil,
                ++leaseRevision,
                pushRigidbody.position.y);
        }

        [PunRPC]
        private void RPC_ControlState(
            int playerId,
            int actor,
            double until,
            int revision,
            float authoritativeY,
            PhotonMessageInfo info)
        {
            if (info.Sender != PhotonNetwork.MasterClient ||
                revision < leaseRevision)
                return;

            bool newController =
                playerId != controllingPlayerId ||
                actor != controllingActor;

            leaseRevision = revision;
            controllingPlayerId = playerId;
            controllingActor = actor;
            leaseUntil = until;

            if (DropEnabled &&
                newController &&
                playerId != 0 &&
                dropPhase != DropFalling &&
                Mathf.Abs(
                    pushRigidbody.position.y -
                    authoritativeY) > 0.1f)
            {
                Vector3 corrected =
                    pushRigidbody.position;

                corrected.y = authoritativeY;

                pushRigidbody.position = corrected;
                transform.position = corrected;

                groundY = authoritativeY;

                Physics.SyncTransforms();
            }
        }

        public void ReleaseControl(
            PlayerActionsBehaviour player)
        {
            releasingControl = true;

            if (PhotonNetwork.InRoom &&
                photonView.ViewID != 0 &&
                player != null)
            {
                photonView.RPC(
                    nameof(RPC_ReleaseControl),
                    RpcTarget.MasterClient,
                    player.photonView.ViewID);
            }
        }

        [PunRPC]
        private void RPC_ReleaseControl(
            int playerId,
            PhotonMessageInfo info)
        {
            if (PhotonNetwork.IsMasterClient &&
                controllingPlayerId == playerId &&
                controllingActor ==
                info.Sender.ActorNumber)
            {
                MasterRelease();
            }
        }

        private void MasterRelease()
        {
            controllingActor = 0;
            controllingPlayerId = 0;
            leaseUntil = 0d;

            photonView.RPC(
                nameof(RPC_ControlState),
                RpcTarget.All,
                0,
                0,
                0d,
                ++leaseRevision,
                pushRigidbody.position.y);
        }

        public override void OnPlayerLeftRoom(
            Photon.Realtime.Player otherPlayer)
        {
            if (PhotonNetwork.IsMasterClient &&
                controllingActor ==
                otherPlayer.ActorNumber)
            {
                MasterRelease();
            }
        }

        public override void OnMasterClientSwitched(
            Photon.Realtime.Player newMasterClient)
        {
            leaseRevision = 0;
            controllingActor = 0;
            controllingPlayerId = 0;
            leaseUntil = 0d;

            if (DropEnabled)
                RestoreDropState();
        }

        private static Vector3 GetCardinalDirection(
            Vector3 direction)
        {
            if (Mathf.Abs(direction.x) >
                Mathf.Abs(direction.z))
            {
                return direction.x >= 0f
                    ? Vector3.right
                    : Vector3.left;
            }

            return direction.z >= 0f
                ? Vector3.forward
                : Vector3.back;
        }

        private void UpdateDragAudioFromActualMovement()
        {
            Vector3 currentPosition =
                transform.position;

            Vector3 delta =
                currentPosition - lastObservedPosition;

            delta.y = 0f;

            float thresholdSqr =
                movementSoundThreshold *
                movementSoundThreshold;

            bool isActuallyMoving =
                delta.sqrMagnitude >= thresholdSqr;

            if (isActuallyMoving)
            {
                lastMovementTime = Time.time;

                if (dragAudioSource != null &&
                    dragLoop != null &&
                    !dragAudioSource.isPlaying)
                {
                    dragAudioSource.clip = dragLoop;
                    dragAudioSource.Play();
                }
            }
            else if (dragAudioSource != null &&
                     dragAudioSource.isPlaying &&
                     Time.time - lastMovementTime >=
                     soundStopDelay)
            {
                dragAudioSource.Stop();
            }

            lastObservedPosition = currentPosition;
        }

        public override void OnDisable()
        {
            if (dragAudioSource != null &&
                dragAudioSource.isPlaying)
            {
                dragAudioSource.Stop();
            }

            if (PhotonNetwork.InRoom &&
                PhotonNetwork.IsMasterClient &&
                controllingActor != 0)
            {
                MasterRelease();
            }

            base.OnDisable();
        }
    }
}
