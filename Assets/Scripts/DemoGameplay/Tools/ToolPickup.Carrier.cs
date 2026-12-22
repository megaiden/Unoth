using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.World;

namespace Unoth.DemoGameplay.Tools
{
    public partial class ToolPickup
    {
        private int carrierId;
        private EnemyLootCarrier offlineCarrier;
        private Vector3 recoveryAnchor;
        private float nextCarrierCheck;
        public int CarrierId => carrierId;
        public EnemyLootCarrier Carrier => carrierId>0 ? PhotonView.Find(carrierId)?.GetComponent<EnemyLootCarrier>() : offlineCarrier;
        public bool IsEnemyCarried => carrierId!=0;

        public bool MasterSteal(PlayerToolHolder holder,int slot,EnemyLootCarrier carrier)
        {
            if(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient)return false;
            if(carrier==null||!carrier.CanSteal||!CanMasterConsume(holder,slot)||IsEnemyCarried)return false;
            Vector3 safe=holder.GetComponent<PlayerDeathRespawn>()?.SafeRecoveryPosition??holder.transform.position;
            // Do not lock the only traversal tool behind a traversal challenge.
            if(toolType==Core.ToolType.Jump)safe=holder.GetComponent<PlayerDeathRespawn>()?.CheckpointPosition??safe;
            if(!ItemGroundPlacement.TryGround(safe,out var anchor))return false;
            if(!ItemGroundPlacement.WalkableConnection(anchor,carrier.transform.position))return false;
            if(!holder.MasterClearFromPickup(slot,PickupId))return false;
            recoveryAnchor=anchor;offlineCarrier=carrier;carrierId=PhotonNetwork.InRoom?carrier.photonView.ViewID:-Mathf.Abs(carrier.GetInstanceID());
            holderActorNumber=-1;blockedActorNumber=-1;blockedUntilNetworkTime=0;
            isTaken=true;ApplyWorldState();BroadcastCurrentWorldState();carrier.RefreshLoot();
            return true;
        }

        internal void TickCarrier()
        {
            if(!IsEnemyCarried || (PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient) || Time.unscaledTime<nextCarrierCheck)return;
            nextCarrierCheck=Time.unscaledTime+.5f;
            var owner=Carrier;
            if(owner==null||!owner.CanSteal||!ItemGroundPlacement.WalkableConnection(recoveryAnchor,owner.transform.position))MasterReleaseFromCarrier();
        }

        public bool MasterReleaseFromCarrier()
        {
            if(!IsEnemyCarried||(PhotonNetwork.InRoom&&!PhotonNetwork.IsMasterClient))return false;
            var owner=Carrier;
            Vector3 desired=owner!=null?owner.transform.position:recoveryAnchor;
            float angle=(Mathf.Abs(PickupId)%8)*Mathf.PI/4;
            desired+=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*.65f;
            if(!ItemGroundPlacement.TryResolve(desired,recoveryAnchor,out var surface))return false;
            carrierId=0;offlineCarrier=null;
            CompleteWorldDrop(GroundedItemPosition(surface),-1,.5f);
            if(owner!=null)owner.RefreshLoot();
            return true;
        }

        private Vector3 GroundedItemPosition(Vector3 surface)
        {
            // Keep the lowest visible geometry just above its supporting surface.
            float bottom=transform.position.y;
            bool found=false;
            foreach(var renderer in cachedRenderers)if(renderer!=null){bottom=found?Mathf.Min(bottom,renderer.bounds.min.y):renderer.bounds.min.y;found=true;}
            return surface+Vector3.up*(Mathf.Max(.08f,transform.position.y-bottom)+.025f);
        }

        private void BroadcastCarrierState()
        {
            if(PhotonNetwork.InRoom)photonView.RPC(nameof(RPC_CarrierState),RpcTarget.OthersBuffered,carrierId,recoveryAnchor);
        }
        [PunRPC] private void RPC_CarrierState(int id,Vector3 anchor,PhotonMessageInfo info)
        {
            if(!info.Sender.IsMasterClient)return;
            carrierId=id;recoveryAnchor=anchor;
        }
    }
}
