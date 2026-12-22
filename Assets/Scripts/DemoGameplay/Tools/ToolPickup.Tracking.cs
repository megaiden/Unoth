using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Tools
{
    public partial class ToolPickup
    {
        private readonly HashSet<string> trackedEnemyLives=new HashSet<string>();
        private readonly Dictionary<string,float> trackingRequests=new Dictionary<string,float>();
        private float nextTrackingCleanup;
        private readonly HashSet<string> liveEnemySnapshot=new HashSet<string>();
        public bool TracksEnemy(EnemyAIController enemy)
        {
            var life=enemy!=null?enemy.GetComponent<EnemyLootCarrier>():null;
            return life!=null&&enemy.IsAlive&&trackedEnemyLives.Contains(enemy.gameObject.scene.name+"/"+life.LifeId);
        }
        public void RequestEnemyTracking(PlayerToolHolder holder,EnemyAIController enemy)
        {
            if(toolType!=ToolType.Radar||holder==null||enemy==null||TracksEnemy(enemy))return;
            var life=enemy.GetComponent<EnemyLootCarrier>();if(life==null||string.IsNullOrEmpty(life.LifeId))return;
            if(PhotonNetwork.InRoom){
                if(!holder.photonView.IsMine||enemy.photonView.ViewID==0)return;
                if(trackingRequests.TryGetValue(life.LifeId,out float next)&&Time.unscaledTime<next)return;
                trackingRequests[life.LifeId]=Time.unscaledTime+1;
                photonView.RPC(nameof(RPC_RequestEnemyTracking),RpcTarget.MasterClient,holder.photonView.ViewID,enemy.photonView.ViewID,life.LifeId);
            }else AcceptEnemyTracking(holder,enemy,life.LifeId);
        }
        [PunRPC] void RPC_RequestEnemyTracking(int playerId,int enemyId,string life,PhotonMessageInfo info)
        {
            if(!PhotonNetwork.IsMasterClient)return;
            var player=PhotonView.Find(playerId);var enemy=PhotonView.Find(enemyId)?.GetComponent<EnemyAIController>();
            if(player==null||player.OwnerActorNr!=info.Sender.ActorNumber)return;
            AcceptEnemyTracking(player.GetComponent<PlayerToolHolder>(),enemy,life);
        }
        void AcceptEnemyTracking(PlayerToolHolder holder,EnemyAIController enemy,string life)
        {
            if(toolType!=ToolType.Radar||!isTaken||isConsumed||IsEnemyCarried||holder==null||enemy==null||!enemy.IsAlive)return;
            if(holder.GetComponent<PlayerHealth>()?.IsDead==true)return;
            int slot=holder.FindSlotContainingTool(ToolType.Radar);
            if(slot<0||holder.GetPickupViewIdAtSlot(slot)!=PickupId||enemy.GetComponent<EnemyLootCarrier>()?.LifeId!=life)return;
            var map=holder.GetComponent<PlayerMapDisplay>();
            if(map==null||map.DungeonDefinition==null||enemy.gameObject.scene!=holder.gameObject.scene)return;
            if(trackedEnemyLives.Add(enemy.gameObject.scene.name+"/"+life))BroadcastCurrentWorldState();
        }
        void CleanupEnemyTracking()
        {
            if(toolType!=ToolType.Radar||(trackedEnemyLives.Count==0&&!isTaken)||(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient)||Time.unscaledTime<nextTrackingCleanup)return;
            nextTrackingCleanup=Time.unscaledTime+1;
            liveEnemySnapshot.Clear();
            foreach(var enemy in EnemyAIController.ActiveEnemies)if(enemy!=null&&enemy.IsAlive&&enemy.gameObject.scene==gameObject.scene){
                var life=enemy.GetComponent<EnemyLootCarrier>();if(life!=null)liveEnemySnapshot.Add(enemy.gameObject.scene.name+"/"+life.LifeId);
            }
            bool changed=trackedEnemyLives.RemoveWhere(key=>!liveEnemySnapshot.Contains(key))>0;
            // Master batches automatic registration once per second. Moving markers use
            // existing transforms; snapshots are sent only when the set of lives changes.
            if(isTaken&&!IsEnemyCarried)foreach(var life in liveEnemySnapshot)if(trackedEnemyLives.Add(life))changed=true;
            if(changed)BroadcastCurrentWorldState();
        }
        void BroadcastEnemyTracking(){
            if(toolType!=ToolType.Radar||!PhotonNetwork.InRoom)return;
            var snapshot=new string[trackedEnemyLives.Count];trackedEnemyLives.CopyTo(snapshot);
            photonView.RPC(nameof(RPC_EnemyTrackingSnapshot),RpcTarget.OthersBuffered,(object)snapshot);
        }
        [PunRPC] void RPC_EnemyTrackingSnapshot(string[] snapshot,PhotonMessageInfo info){
            if(!info.Sender.IsMasterClient||toolType!=ToolType.Radar)return;
            trackedEnemyLives.Clear();if(snapshot!=null)foreach(var key in snapshot)trackedEnemyLives.Add(key);
        }
    }
}
