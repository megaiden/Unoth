using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Radar
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DungeonMapGraphic : MaskableGraphic
    {
        public PlayerMapDisplay Owner { get; set; }
        public bool Expanded { get; set; }
        private int boundsFrame=-1;
        private Rect projectionBounds;
        private readonly List<UIVertex> geometryStream=new List<UIVertex>();
        private int cachedRevision=-1;
        private Rect cachedWorldBounds,cachedRect;
        public Vector2 Project(Vector2 world)
        {
            if(boundsFrame!=Time.frameCount){projectionBounds=Owner.MapWorldBounds(Expanded);boundsFrame=Time.frameCount;}
            Rect bounds=projectionBounds, canvas=rectTransform.rect;
            float scale=Mathf.Min((canvas.width-16)/bounds.width,(canvas.height-16)/bounds.height);
            return canvas.center+(world-bounds.center)*scale;
        }
        protected override void OnPopulateMesh(VertexHelper vh) { using (new Unity.Profiling.ProfilerMarker("UNOTH.Map.Geometry").Auto()) PopulateProfiled(vh); }
        private void PopulateProfiled(VertexHelper vh)
        {
            vh.Clear();
            if(Owner==null || !Owner.HasMapAccess || Owner.DungeonDefinition==null)return;
            Rect worldBounds=Owner.MapWorldBounds(Expanded),rect=rectTransform.rect;
            if(cachedRevision==Owner.GeometryRevision){
                // Reproject the retained stream for centering, viewport resizing or
                // authored item-level changes. Triangulation and discovery stay cached.
                if(cachedWorldBounds!=worldBounds || cachedRect!=rect){
                    float oldScale=Mathf.Min((cachedRect.width-16)/cachedWorldBounds.width,(cachedRect.height-16)/cachedWorldBounds.height);
                    float newScale=Mathf.Min((rect.width-16)/worldBounds.width,(rect.height-16)/worldBounds.height);
                    float ratio=newScale/Mathf.Max(.0001f,oldScale);
                    Vector2 shift=rect.center-cachedRect.center*ratio+(cachedWorldBounds.center-worldBounds.center)*newScale;
                    for(int i=0;i<geometryStream.Count;i++){var vertex=geometryStream[i];vertex.position=vertex.position*ratio+(Vector3)shift;geometryStream[i]=vertex;}
                    cachedWorldBounds=worldBounds;cachedRect=rect;
                }
                vh.AddUIVertexTriangleStream(geometryStream);return;
            }
            var map=Owner.DungeonDefinition;
            foreach(var connection in map.connections){
                if(!Owner.CanShowConnection(connection))continue;
                for(int i=1;i<connection.points.Length;i++){
                    Vector2 a=Project(connection.points[i-1]),b=Project(connection.points[i]);
                    float scale=Vector2.Distance(Project(Vector2.zero),Project(Vector2.right));
                    Line(vh,a,b,Mathf.Max(2,connection.width*scale),new Color(.37f,.35f,.29f));
                    if(connection.stairs){
                        Vector2 normal=new Vector2(-(b-a).y,(b-a).x).normalized*3;
                        for(int j=1;j<5;j++){Vector2 c=Vector2.Lerp(a,b,j/5f);Line(vh,c-normal,c+normal,1.1f,new Color(.72f,.66f,.47f));}
                    }
                    else if(connection.doorway && Expanded){
                        Vector2 center=(a+b)*.5f, normal=new Vector2(-(b-a).y,(b-a).x).normalized*4;
                        Line(vh,center-normal,center+normal,3,new Color(.72f,.61f,.39f));
                    }
                }
            }
            foreach(var room in map.rooms){
                if(!Owner.CanShowRoom(room))continue;
                bool visited=Owner.IsRoomDiscovered(room.id), current=Owner.CurrentMapRoomId==room.id;
                Polygon(vh,room.outline,new Color(.075f,.085f,.085f));
                foreach(var floor in room.floors)
                    if(Owner.CanShowFloor(room,floor))Polygon(vh,floor.points,current?new Color(.30f,.37f,.34f):new Color(.35f,.34f,.29f));
                Color edge=current?new Color(.61f,.77f,.68f):visited?new Color(.66f,.62f,.49f):new Color(.37f,.38f,.33f);
                for(int i=0;i<room.outline.Length;i++)Line(vh,Project(room.outline[i]),Project(room.outline[(i+1)%room.outline.Length]),Expanded?2:1,edge);
                foreach(var floor in room.floors)if(floor.raised && floor.logicalFloor==1 && Owner.CanShowFloor(room,floor))
                    for(int i=0;i<floor.points.Length;i++)Line(vh,Project(floor.points[i]),Project(floor.points[(i+1)%floor.points.Length]),1,new Color(.55f,.53f,.42f));
                if(room.stairs!=null)foreach(var stair in room.stairs){
                    Vector2 center=Project(stair);
                    for(int j=-2;j<=2;j++)Line(vh,center+new Vector2(-4,j*2),center+new Vector2(4,j*2),1,new Color(.8f,.72f,.52f));
                }
            }
            // Individual collider footprints preserve every turn and gap; they are
            // never added to persistent discovery or joined into a fake corridor.
            if (Owner.CanShowRadarBridges)
                foreach (var bridge in RadarOnlyBridge.ActiveBridges)
                {
                    if (bridge == null || bridge.gameObject.scene != Owner.gameObject.scene) continue;
                    foreach (var block in bridge.MapFootprints)
                    {
                        if (block.source == null || !block.source.enabled ||
                            !block.source.gameObject.activeInHierarchy || block.points == null || block.points.Length < 3) continue;
                        for (int i = 0; i + 2 < block.points.Length; i += 3)
                        {
                            int start = vh.currentVertCount;
                            for (int j = 0; j < 3; j++)
                                vh.AddVert(Project(block.points[i+j]), new Color(.12f, .90f, .95f), Vector2.zero);
                            vh.AddTriangle(start, start+1, start+2);
                        }
                    }
                }
            geometryStream.Clear();vh.GetUIVertexStream(geometryStream);
            cachedRevision=Owner.GeometryRevision;cachedWorldBounds=worldBounds;cachedRect=rect;
        }
        static void Line(VertexHelper vh,Vector2 a,Vector2 b,float width,Color color)
        {
            Vector2 normal=new Vector2(-(b-a).y,(b-a).x).normalized*width*.5f;
            int start=vh.currentVertCount;
            vh.AddVert(a-normal,color,Vector2.zero);vh.AddVert(a+normal,color,Vector2.zero);
            vh.AddVert(b+normal,color,Vector2.zero);vh.AddVert(b-normal,color,Vector2.zero);
            vh.AddTriangle(start,start+1,start+2);vh.AddTriangle(start,start+2,start+3);
        }
        void Polygon(VertexHelper vh,Vector2[] world,Color color)
        {
            if(world==null || world.Length<3)return;
            int offset=vh.currentVertCount;
            foreach(var p in world)vh.AddVert(Project(p),color,Vector2.zero);
            var triangles=Owner.DungeonDefinition.Triangles(world);
            for(int i=0;i<triangles.Length;i+=3)vh.AddTriangle(offset+triangles[i],offset+triangles[i+1],offset+triangles[i+2]);
        }
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static bool InTriangle(Vector2 p,Vector2 a,Vector2 b,Vector2 c)=>Cross(b-a,p-a)>=0&&Cross(c-b,p-b)>=0&&Cross(a-c,p-c)>=0;
    }
}
