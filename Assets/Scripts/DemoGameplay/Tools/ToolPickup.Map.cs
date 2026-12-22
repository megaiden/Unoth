using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Tools
{
    public partial class ToolPickup
    {
        [Header("Map detection (horizontal world units)")]
        [SerializeField, Min(1)] private int mapLevel = 1;
        [Tooltip("Detection radius per authored Map level. Shared by both views; does not reveal rooms.")]
        [SerializeField] private float[] mapDetectionRadii = { 24f, 32f, 44f, 56f };
        private const float DefaultMapRadius = 24f;
        public int MapLevel => Mathf.Clamp(mapLevel, 1, mapDetectionRadii != null && mapDetectionRadii.Length > 0 ? mapDetectionRadii.Length : 1);
        public float MapDetectionRadius {
            get {
                float value = mapDetectionRadii != null && mapDetectionRadii.Length > 0 ? mapDetectionRadii[MapLevel - 1] : DefaultMapRadius;
                return float.IsNaN(value) || float.IsInfinity(value) ? DefaultMapRadius : Mathf.Max(1f, value);
            }
        }
        // Configuration belongs to the physical pickup, so transfer/theft preserves it.
        // These authored levels are a future progression hook, not an upgrade transaction API.

        // Discovery travels with this pickup identity, never with a player or a global flag.
        public int MapDiscoveryRevision { get; private set; }
        private readonly HashSet<string> mapDiscoveries = new HashSet<string>();
        public bool HasMapDiscovery(string dungeon, string room) => mapDiscoveries.Contains(dungeon + "/" + room);

        public void RequestMapDiscovery(PlayerToolHolder holder, string room)
        {
            if (toolType != ToolType.Radar || holder == null) return;
            if (PhotonNetwork.InRoom)
            {
                if (!holder.photonView.IsMine) return;
                photonView.RPC(nameof(RPC_RequestMapDiscovery), RpcTarget.MasterClient, holder.photonView.ViewID, room);
            }
            else AcceptMapDiscovery(holder, room);
        }

        [PunRPC] private void RPC_RequestMapDiscovery(int playerId, string room, PhotonMessageInfo info)
        {
            if (!PhotonNetwork.IsMasterClient) return;
            PhotonView view = PhotonView.Find(playerId);
            if (view == null || view.OwnerActorNr != info.Sender.ActorNumber) return;
            AcceptMapDiscovery(view.GetComponent<PlayerToolHolder>(), room);
        }

        private void AcceptMapDiscovery(PlayerToolHolder holder, string room)
        {
            if (holder == null || toolType != ToolType.Radar || !isTaken || isConsumed) return;
            int slot = holder.FindSlotContainingTool(ToolType.Radar);
            if (slot < 0 || holder.GetPickupViewIdAtSlot(slot) != PickupId) return;
            var health = holder.GetComponent<PlayerHealth>();
            if (health != null && health.IsDead) return;
            var display = holder.GetComponent<PlayerMapDisplay>();
            var definition = display != null ? display.DungeonDefinition : null;
            if (definition == null) return;
            var actualRoom = definition.RoomAt(holder.transform.position);
            var connection=definition.ConnectionAt(holder.transform.position);
            if ((actualRoom == null || actualRoom.id != room) && (connection==null || Unoth.DemoGameplay.Radar.DungeonMapDefinition.ConnectionId(connection)!=room)) return;
            if (mapDiscoveries.Add(definition.id + "/" + room)) { MapDiscoveryRevision++; BroadcastCurrentWorldState(); }
        }

        private void BroadcastMapDiscovery()
        {
            if (toolType != ToolType.Radar || !PhotonNetwork.InRoom) return;
            var snapshot = new string[mapDiscoveries.Count];
            mapDiscoveries.CopyTo(snapshot);
            // Called AFTER RemoveRPCs and the world-state snapshot, including on drop/transfer.
            photonView.RPC(nameof(RPC_MapDiscoverySnapshot), RpcTarget.OthersBuffered, (object)snapshot);
        }

        [PunRPC] private void RPC_MapDiscoverySnapshot(string[] snapshot, PhotonMessageInfo info)
        {
            if (info.Sender == null || !info.Sender.IsMasterClient || toolType != ToolType.Radar) return;
            if(snapshot!=null&&mapDiscoveries.SetEquals(snapshot))return;
            MapDiscoveryRevision++;
            mapDiscoveries.Clear();
            if (snapshot != null) foreach (string entry in snapshot) mapDiscoveries.Add(entry);
        }
    }
}
