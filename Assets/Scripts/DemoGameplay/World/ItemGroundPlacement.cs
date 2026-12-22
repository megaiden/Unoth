using UnityEngine;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.World
{
    // Shared by voluntary drops, death fallback and recovered stolen equipment.
    public static class ItemGroundPlacement
    {
        static bool Ignore(Collider collider) => collider.GetComponentInParent<PlayerHealth>()!=null ||
            collider.GetComponentInParent<EnemyAIController>()!=null || collider.GetComponentInParent<ToolPickup>()!=null;

        public static bool TryGround(Vector3 near, out Vector3 surface)
        {
            surface=near;float nearest=float.MaxValue;Collider support=null;
            foreach(var hit in Physics.RaycastAll(near+Vector3.up*.65f,Vector3.down,2.2f,~0,QueryTriggerInteraction.Ignore)){
                if(Ignore(hit.collider)||hit.normal.y<.75f||hit.distance>=nearest)continue;
                string name=hit.collider.name.ToLowerInvariant();
                if(name.Contains("hole")||name.Contains("spike")||name.Contains("hazard"))continue;
                nearest=hit.distance;surface=hit.point;support=hit.collider;
            }
            if(support==null)return false;
            // A stable footprint, rather than one ray on a pit edge.
            foreach(Vector3 offset in new[]{Vector3.left*.24f,Vector3.right*.24f,Vector3.forward*.24f,Vector3.back*.24f}){
                bool supported=false;
                foreach(var hit in Physics.RaycastAll(surface+offset+Vector3.up*.15f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore))
                    if(!Ignore(hit.collider)&&hit.normal.y>.75f&&Mathf.Abs(hit.point.y-surface.y)<.12f)supported=true;
                if(!supported)return false;
            }
            foreach(var obstacle in Physics.OverlapCapsule(surface+Vector3.up*.32f,surface+Vector3.up*.9f,.24f,~0,QueryTriggerInteraction.Ignore))
                if(obstacle!=support&&!Ignore(obstacle))return false;
            return true;
        }

        public static bool WalkableConnection(Vector3 from, Vector3 to)
        {
            if(!TryGround(from,out var previous)||Mathf.Abs(from.y-to.y)>1.1f)return false;
            int steps=Mathf.CeilToInt(Vector3.Distance(from,to)/.35f);
            if(steps>48)return false;
            for(int i=1;i<=steps;i++){
                var p=Vector3.Lerp(from,to,(float)i/steps);
                if(!TryGround(p,out var next)||Mathf.Abs(next.y-previous.y)>.4f)return false;
                foreach(var hit in Physics.SphereCastAll(previous+Vector3.up*.5f,.22f,(next-previous).normalized,Vector3.Distance(next,previous),~0,QueryTriggerInteraction.Ignore))
                    if(!Ignore(hit.collider)&&hit.normal.y<.7f)return false;
                previous=next;
            }
            return true;
        }

        public static bool TryResolve(Vector3 requested, Vector3 safeAnchor, out Vector3 surface)
        {
            if(TryGround(requested,out surface)&&WalkableConnection(safeAnchor,surface))return true;
            // The anchor is a previously occupied supported position / checkpoint.
            if(TryGround(safeAnchor,out surface))return true;
            for(int i=0;i<16;i++){
                float angle=i*Mathf.PI/8;
                Vector3 nearby=safeAnchor+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*.6f;
                if(TryGround(nearby,out surface)&&WalkableConnection(safeAnchor,surface))return true;
            }
            return false;
        }
    }
}
