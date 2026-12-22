using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Tools
{
    public partial class ToolPickup : MonoBehaviourPunCallbacks
    {
        [Header("Item")]
        [SerializeField] private ToolType toolType = ToolType.None;

        [Header("World Representation")]
        [SerializeField] private GameObject worldVisualRoot;
        [SerializeField] private Collider pickupCollider;
        [Header("Shared local / authority pickup eligibility")]
        [Min(.1f)] [SerializeField] private float maximumPickupDistance = 1.5f;
        [Min(.1f)] [SerializeField] private float maximumVerticalDifference = 1.25f;
        [SerializeField] private LayerMask pickupObstructionLayers = ~0;

        public bool CanPickup(PlayerToolHolder holder)
        {
            if (holder != null && holder.GetComponent<PlayerMapDisplay>()?.IsExpanded == true) return false;
            if(holder==null||!IsAvailable||isEmerging||!holder.CanEquipFromPickup(toolType,PickupId))return false;
            var hp=holder.GetComponent<PlayerHealth>();if(hp!=null&&hp.IsDead)return false;
            int identity=PhotonNetwork.InRoom ? holder.photonView.OwnerActorNr : holder.GetInstanceID();
            if(identity==blockedActorNumber&&GetNetworkTime()<blockedUntilNetworkTime)return false;
            var body=holder.GetComponent<Behaviors.PlayerActionsBehaviour>();
            Vector3 position=body!=null&&body.Body!=null?body.Body.position:holder.transform.position;
            Vector3 delta=transform.position-position;
            if(new Vector2(delta.x,delta.z).sqrMagnitude>maximumPickupDistance*maximumPickupDistance+.000001f || Mathf.Abs(delta.y)>maximumVerticalDifference)return false;
            Vector3 origin=body!=null&&body.BodyCollider!=null?body.BodyCollider.bounds.center:position;
            Vector3 ray=transform.position-origin;
            foreach(var hit in Physics.RaycastAll(origin,ray.normalized,ray.magnitude,pickupObstructionLayers,QueryTriggerInteraction.Ignore))
                if(!hit.collider.transform.IsChildOf(holder.transform)&&!hit.collider.transform.IsChildOf(transform)&&hit.collider.GetComponentInParent<PlayerHealth>()==null)return false;
            return true;
        }
        private bool TrySafeDropPosition(PlayerToolHolder holder,Vector3 requested,out Vector3 result)
        {
            var body=holder.GetComponent<Behaviors.PlayerActionsBehaviour>();
            Vector3 origin=body!=null&&body.BodyCollider!=null?body.BodyCollider.bounds.center:holder.transform.position;
            Vector3 offset=requested-origin;
            if(float.IsNaN(offset.sqrMagnitude)||float.IsInfinity(offset.sqrMagnitude))offset=Vector3.zero;
            offset=Vector3.ClampMagnitude(offset,2f);
            float distance=offset.magnitude;
            foreach(var hit in Physics.SphereCastAll(origin,.25f,offset.normalized,distance,pickupObstructionLayers,QueryTriggerInteraction.Ignore))
                if(!hit.collider.transform.IsChildOf(holder.transform)&&!hit.collider.transform.IsChildOf(transform)&&hit.collider.GetComponentInParent<PlayerHealth>()==null)
                    distance=Mathf.Min(distance,Mathf.Max(0,hit.distance-.1f));
            Vector3 clipped=origin+offset.normalized*distance;
            Vector3 anchor=holder.GetComponent<PlayerDeathRespawn>()?.SafeRecoveryPosition??holder.transform.position;
            Vector3 checkpoint=holder.GetComponent<PlayerDeathRespawn>()?.CheckpointPosition??originalSpawnPosition;
            if(World.ItemGroundPlacement.TryResolve(clipped,anchor,out var surface)||World.ItemGroundPlacement.TryResolve(checkpoint,checkpoint,out surface)||World.ItemGroundPlacement.TryResolve(originalSpawnPosition,originalSpawnPosition,out surface)){
                result=GroundedItemPosition(surface);return true;
            }
            result=Vector3.zero;return false;
        }

        [Header("State")]
        [SerializeField] private bool isTaken;
        [SerializeField] private bool isConsumed;

        [Header("Pickup Request Protection")]
        [Min(0.05f)] [SerializeField] private float localRequestCooldown = 0.2f;
        [SerializeField] private bool returnToSpawnIfHolderDisconnects = true;

        private Renderer[] cachedRenderers;
        private Light[] cachedLights;
        private Vector3 originalSpawnPosition;

        private int blockedActorNumber = -1;
        private float blockedUntilNetworkTime;
        private int holderActorNumber = -1;
        private float nextLocalRequestTime;

        private static readonly Dictionary<int, ToolPickup> OfflineRegistry =
            new Dictionary<int, ToolPickup>();
        private static readonly HashSet<ToolPickup> ActivePickupSet =
            new HashSet<ToolPickup>();

        public static IEnumerable<ToolPickup> ActivePickups => ActivePickupSet;

        private Coroutine emergenceRoutine;
        private bool isEmerging;
        private Vector3 originalLocalScale;

        public ToolType ToolType => toolType;
        public bool IsTaken => isTaken;
        public bool IsConsumed => isConsumed;
        public bool IsAvailable => !isTaken && !isConsumed;
        public int PickupId =>
            photonView != null && photonView.ViewID != 0
                ? photonView.ViewID
                : -Mathf.Abs(GetInstanceID());

        private void Awake()
        {
            originalSpawnPosition = transform.position;
            originalLocalScale = transform.localScale;

            if (pickupCollider == null)
                pickupCollider = GetComponent<Collider>();

            cachedRenderers = GetComponentsInChildren<Renderer>(true);
            cachedLights = GetComponentsInChildren<Light>(true);
            RegisterOfflineIdentity();
        }

        public override void OnEnable()
        {
            base.OnEnable();
            ActivePickupSet.Add(this);
        }

        public override void OnDisable()
        {
            base.OnDisable();
            ActivePickupSet.Remove(this);
            if (emergenceRoutine != null)
            {
                StopCoroutine(emergenceRoutine);
                emergenceRoutine = null;
            }
            isEmerging = false;
            if (pickupCollider != null && IsAvailable)
                pickupCollider.enabled = true;
        }

        private void Start()
        {
            ApplyWorldState();
            RegisterOfflineIdentity();
        }

        public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
        {
            if(PhotonNetwork.IsMasterClient){BroadcastCurrentWorldState();nextCarrierCheck=0;}
        }

        private void OnDestroy()
        {
            ActivePickupSet.Remove(this);
            int id = -Mathf.Abs(GetInstanceID());
            if (OfflineRegistry.TryGetValue(id, out ToolPickup pickup) && pickup == this)
                OfflineRegistry.Remove(id);
        }

        /// <summary>
        /// Plays a local visual emergence for a newly spawned chest reward.
        /// The authoritative pickup remains at its final world position in its
        /// network state; every connected client animates the same short reveal.
        /// </summary>
        public void MasterPlayChestEmergence(Vector3 startPosition, float duration)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            if (PhotonNetwork.InRoom && photonView != null && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_PlayChestEmergence),
                    RpcTarget.All,
                    startPosition.x,
                    startPosition.y,
                    startPosition.z,
                    Mathf.Max(0.1f, duration)
                );
            }
            else
            {
                BeginChestEmergence(startPosition, Mathf.Max(0.1f, duration));
            }
        }

        [PunRPC]
        private void RPC_PlayChestEmergence(
            float startX,
            float startY,
            float startZ,
            float duration
        )
        {
            BeginChestEmergence(
                new Vector3(startX, startY, startZ),
                Mathf.Max(0.1f, duration)
            );
        }

        private void BeginChestEmergence(Vector3 startPosition, float duration)
        {
            if (emergenceRoutine != null)
                StopCoroutine(emergenceRoutine);

            emergenceRoutine = StartCoroutine(
                ChestEmergenceRoutine(startPosition, transform.position, duration)
            );
        }

        private IEnumerator ChestEmergenceRoutine(
            Vector3 startPosition,
            Vector3 finalPosition,
            float duration
        )
        {
            isEmerging = true;
            ApplyWorldState();
            transform.position = startPosition;
            transform.localScale = originalLocalScale * 0.82f;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);
                transform.position = Vector3.Lerp(startPosition, finalPosition, eased);
                transform.localScale = Vector3.Lerp(
                    originalLocalScale * 0.82f,
                    originalLocalScale,
                    eased
                );
                yield return null;
            }

            transform.position = finalPosition;
            transform.localScale = originalLocalScale;
            isEmerging = false;
            emergenceRoutine = null;
            ApplyWorldState();
        }

        private void Update()
        {
            TickCarrier();
            CleanupEnemyTracking();
            if (
                !returnToSpawnIfHolderDisconnects ||
                !PhotonNetwork.InRoom ||
                !PhotonNetwork.IsMasterClient ||
                isConsumed ||
                !isTaken ||
                holderActorNumber <= 0 ||
                PhotonNetwork.CurrentRoom == null
            )
            {
                return;
            }

            if (PhotonNetwork.CurrentRoom.Players.ContainsKey(holderActorNumber))
                return;

            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            isTaken = false;
            transform.position = originalSpawnPosition;

            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryRequestPickup(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryRequestPickup(other);
        }

        private void TryRequestPickup(Collider other)
        {
            if (!IsAvailable || Time.time < nextLocalRequestTime)
                return;

            if (!other.CompareTag("Player"))
                return;

            PhotonView playerView = other.GetComponentInParent<PhotonView>();
            if (
                playerView == null ||
                (PhotonNetwork.InRoom && !playerView.IsMine)
            )
                return;

            PlayerToolHolder holder = other.GetComponentInParent<PlayerToolHolder>();
            if (!CanPickup(holder))
                return;

            nextLocalRequestTime = Time.time + localRequestCooldown;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                photonView.RPC(
                    nameof(RPC_RequestPickup),
                    RpcTarget.MasterClient,
                    playerView.ViewID
                );
            }
            else
            {
                CompletePickupOffline(holder);
            }
        }

        [PunRPC]
        private void RPC_RequestPickup(int playerViewId, PhotonMessageInfo messageInfo)
        {
            if (!PhotonNetwork.IsMasterClient || !IsAvailable)
                return;

            PhotonView playerView = PhotonView.Find(playerViewId);

            if (
                playerView == null ||
                playerView.OwnerActorNr != messageInfo.Sender.ActorNumber
            )
            {
                return;
            }

            PlayerToolHolder holder = playerView.GetComponent<PlayerToolHolder>();
            if (holder == null)
                return;

            MasterTryAssignToHolder(holder, messageInfo.Sender.ActorNumber);
        }

        private void CompletePickupOffline(PlayerToolHolder holder)
        {
            if (!IsAvailable || holder == null)
                return;

            MasterTryAssignToHolder(holder, -1);
        }

        public void RequestDrop(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            // Do not reject the request using the local cached isTaken value.
            // The MasterClient owns the authoritative validation and may already
            // know the item is taken while this client is one state update behind.
            if (holder == null || isConsumed)
                return;

            if (PhotonNetwork.InRoom && photonView.ViewID != 0)
            {
                int playerViewId = holder.photonView.ViewID;
                photonView.RPC(
                    nameof(RPC_RequestDrop),
                    RpcTarget.MasterClient,
                    playerViewId,
                    slotIndex,
                    dropPosition.x,
                    dropPosition.y,
                    dropPosition.z,
                    repickDelay
                );
            }
            else
            {
                CompleteDropOffline(holder, slotIndex, dropPosition, repickDelay);
            }
        }

        [PunRPC]
        private void RPC_RequestDrop(
            int playerViewId,
            int slotIndex,
            float x,
            float y,
            float z,
            float repickDelay,
            PhotonMessageInfo messageInfo
        )
        {
            if (!PhotonNetwork.IsMasterClient || !isTaken || isConsumed)
                return;

            PhotonView playerView = PhotonView.Find(playerViewId);

            if (
                playerView == null ||
                playerView.OwnerActorNr != messageInfo.Sender.ActorNumber
            )
            {
                return;
            }

            PlayerToolHolder holder = playerView.GetComponent<PlayerToolHolder>();

            if (
                holder == null ||
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId
            )
            {
                return;
            }

            if (!TrySafeDropPosition(holder,new Vector3(x,y,z),out var grounded) || !holder.MasterClearFromPickup(slotIndex, PickupId))
                return;

            CompleteWorldDrop(
                grounded,
                messageInfo.Sender.ActorNumber,
                repickDelay
            );
        }

        internal void MasterForceDrop(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            if (!isTaken || isConsumed || holder == null)
                return;

            if (
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId ||
                !TrySafeDropPosition(holder,dropPosition,out var grounded) ||
                !holder.MasterClearFromPickup(slotIndex, PickupId)
            )
            {
                return;
            }

            int actorNumber =
                PhotonNetwork.InRoom && holder.photonView != null
                    ? holder.photonView.OwnerActorNr
                    : holder.GetInstanceID();
            CompleteWorldDrop(grounded, actorNumber, repickDelay);
        }

        private void CompleteDropOffline(
            PlayerToolHolder holder,
            int slotIndex,
            Vector3 dropPosition,
            float repickDelay
        )
        {
            if (
                !isTaken ||
                holder == null ||
                holder.GetPickupViewIdAtSlot(slotIndex) != PickupId ||
                !TrySafeDropPosition(holder,dropPosition,out var grounded) ||
                !holder.MasterClearFromPickup(slotIndex, PickupId)
            )
            {
                return;
            }

            CompleteWorldDrop(grounded, holder.GetInstanceID(), repickDelay);
        }

        private void CompleteWorldDrop(
            Vector3 dropPosition,
            int blockedActor,
            float repickDelay
        )
        {
            isTaken = false;
            isConsumed = false;
            holderActorNumber = -1;
            blockedActorNumber = blockedActor;
            blockedUntilNetworkTime = GetNetworkTime() + Mathf.Max(0f, repickDelay);
            transform.position = dropPosition;

            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        [PunRPC]
        private void RPC_ApplyWorldState(
            bool taken,
            bool consumed,
            float x,
            float y,
            float z,
            int blockedActor,
            float blockedUntil,
            int holderActor
        )
        {
            isTaken = taken;
            if(!taken){carrierId=0;offlineCarrier=null;}
            isConsumed = consumed;
            transform.position = new Vector3(x, y, z);
            blockedActorNumber = blockedActor;
            blockedUntilNetworkTime = blockedUntil;
            holderActorNumber = holderActor;
            ApplyWorldState();
        }

        private void BroadcastCurrentWorldState()
        {
            if (!PhotonNetwork.InRoom)
                return;

            PhotonNetwork.RemoveRPCs(photonView);

            photonView.RPC(
                nameof(RPC_ApplyWorldState),
                RpcTarget.OthersBuffered,
                isTaken,
                isConsumed,
                transform.position.x,
                transform.position.y,
                transform.position.z,
                blockedActorNumber,
                blockedUntilNetworkTime,
                holderActorNumber
            );
            BroadcastMapDiscovery();
            BroadcastCarrierState();
            BroadcastEnemyTracking();
        }

        private void ApplyWorldState()
        {
            bool visible = !isTaken && !isConsumed;

            if (worldVisualRoot != null)
            {
                if (worldVisualRoot.activeSelf != visible)
                    worldVisualRoot.SetActive(visible);
            }
            else
            {
                if (cachedRenderers != null)
                {
                    foreach (Renderer cachedRenderer in cachedRenderers)
                    {
                        if (cachedRenderer != null)
                            cachedRenderer.enabled = visible;
                    }
                }

                if (cachedLights != null)
                {
                    foreach (Light cachedLight in cachedLights)
                    {
                        if (cachedLight != null)
                            cachedLight.enabled = visible;
                    }
                }
            }

            if (pickupCollider != null)
                pickupCollider.enabled = visible && !isEmerging;
        }

        private static float GetNetworkTime()
        {
            return PhotonNetwork.InRoom ? (float)PhotonNetwork.Time : Time.time;
        }

        public static ToolPickup FindById(int pickupId)
        {
            if (pickupId > 0)
            {
                PhotonView view = PhotonView.Find(pickupId);
                return view != null ? view.GetComponent<ToolPickup>() : null;
            }

            OfflineRegistry.TryGetValue(pickupId, out ToolPickup pickup);
            return pickup;
        }

        public bool MasterTryAssignToHolder(
            PlayerToolHolder holder,
            int holderActor = -1
        )
        {
            if (!CanPickup(holder))
                return false;
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;

            int equippedSlot = holder.MasterEquipFromPickup(toolType, PickupId);
            if (equippedSlot < 0)
                return false;

            isTaken = true;
            isConsumed = false;
            holderActorNumber = holderActor > 0
                ? holderActor
                : PhotonNetwork.InRoom && holder.photonView != null
                    ? holder.photonView.OwnerActorNr
                    : -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
            return true;
        }

        public void MasterPlaceInWorld(Vector3 worldPosition)
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            if (isConsumed)
                return;

            transform.position = worldPosition;
            carrierId=0;offlineCarrier=null;
            isTaken = false;
            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
        }

        public bool CanMasterConsume(PlayerToolHolder holder, int slotIndex)
        {
            return holder != null && isTaken && !isConsumed &&
                   slotIndex >= 0 &&
                   holder.GetPickupViewIdAtSlot(slotIndex) == PickupId &&
                   holder.GetToolAtSlot(slotIndex) == toolType;
        }

        public bool MasterConsumeFromHolder(
            PlayerToolHolder holder,
            int slotIndex
        )
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return false;
            if (!CanMasterConsume(holder, slotIndex))
                return false;
            if (!holder.MasterClearFromPickup(slotIndex, PickupId))
                return false;

            isTaken = false;
            isConsumed = true;
            holderActorNumber = -1;
            blockedActorNumber = -1;
            blockedUntilNetworkTime = 0f;
            ApplyWorldState();
            BroadcastCurrentWorldState();
            return true;
        }

        private void RegisterOfflineIdentity()
        {
            OfflineRegistry[-Mathf.Abs(GetInstanceID())] = this;
        }
    }
}
