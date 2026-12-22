using System;
using UnityEngine;

namespace Unoth.DemoGameplay.Radar
{
    // Authored XZ navigation shapes, independent of cameras and renderable scene geometry.
    [Serializable]
    public sealed class DungeonMapDefinition
    {
        public string id;
        public string title;
        public MapRoom[] rooms;
        public MapConnection[] connections;
        public int[] logicalFloors = { 1 };
        // Shared by small/expanded views. World polygons never change during play.
        readonly System.Collections.Generic.Dictionary<Vector2[],int[]> triangleCache = new System.Collections.Generic.Dictionary<Vector2[],int[]>();
        public int[] Triangles(Vector2[] points)
        {
            if(triangleCache.TryGetValue(points,out var cached))return cached;
            var indices=new System.Collections.Generic.List<int>();var result=new System.Collections.Generic.List<int>();
            float area=0;for(int i=0;i<points.Length;i++){indices.Add(i);var a=points[i];var b=points[(i+1)%points.Length];area+=a.x*b.y-b.x*a.y;}
            if(area<0)indices.Reverse();int budget=points.Length*points.Length;
            while(indices.Count>2&&budget-->0){bool removed=false;
                for(int i=0;i<indices.Count;i++){
                    int a=indices[(i+indices.Count-1)%indices.Count],b=indices[i],c=indices[(i+1)%indices.Count];
                    if(Cross(points[b]-points[a],points[c]-points[b])<=.0001f)continue;
                    bool contains=false;foreach(int p in indices)if(p!=a&&p!=b&&p!=c&&Cross(points[b]-points[a],points[p]-points[a])>=0&&Cross(points[c]-points[b],points[p]-points[b])>=0&&Cross(points[a]-points[c],points[p]-points[c])>=0){contains=true;break;}
                    if(contains)continue;result.Add(a);result.Add(b);result.Add(c);indices.RemoveAt(i);removed=true;break;
                }
                if(!removed)break;
            }
            cached=result.ToArray();triangleCache.Add(points,cached);return cached;
        }
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;

        public MapRoom FindRoom(string roomId) => Array.Find(rooms, r => r.id == roomId);
        public static string ConnectionId(MapConnection connection)=>"passage/"+connection.from+"/"+connection.to;
        public MapConnection ConnectionAt(Vector3 position)
        {
            Vector2 p=new Vector2(position.x,position.z);int floor=FloorAt(position);
            foreach(var connection in connections)if(connection.logicalFloor==floor)
                for(int i=1;i<connection.points.Length;i++){
                    Vector2 a=connection.points[i-1],v=connection.points[i]-a;
                    float t=Mathf.Clamp01(Vector2.Dot(p-a,v)/Mathf.Max(.001f,v.sqrMagnitude));
                    if(Vector2.Distance(p,a+t*v)<=connection.width*.5f)return connection;
                }
            return null;
        }
        public MapRoom RoomAt(Vector3 world)
        {
            foreach (var room in rooms)
                if (world.y >= room.minimumY && world.y <= room.maximumY && Contains(room.outline, new Vector2(world.x,world.z))) return room;
            // Upper terraces can extend beyond the enclosing ground-floor room.
            foreach (var room in rooms)
                foreach (var shape in room.floors)
                    if (Mathf.Abs(world.y-shape.elevation)<1.5f && Contains(shape.points,new Vector2(world.x,world.z))) return room;
            return null;
        }
        public int FloorAt(Vector3 feet)
        {
            float nearest=float.MaxValue; int floor=1;
            foreach(var room in rooms) foreach(var surface in room.floors)
            {
                if(!Contains(surface.points,new Vector2(feet.x,feet.z)))continue;
                float distance=Mathf.Abs(feet.y-surface.elevation);
                if(distance<nearest){nearest=distance;floor=surface.logicalFloor;}
            }
            return floor;
        }
        public static bool Contains(Vector2[] polygon, Vector2 p)
        {
            bool inside=false;
            for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++){
                Vector2 a=polygon[i],b=polygon[j];
                if((a.y>p.y)!=(b.y>p.y) && p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
            }
            return inside;
        }
        public static Rect Bounds(Vector2[] points)
        {
            Vector2 min=points[0],max=min;
            foreach(var p in points){min=Vector2.Min(min,p);max=Vector2.Max(max,p);}
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        public static DungeonMapDefinition Load(TextAsset asset) => asset==null ? null : JsonUtility.FromJson<DungeonMapDefinition>(asset.text);
    }
    [Serializable] public sealed class MapRoom
    {
        public string id, name;
        public bool secret;
        public float minimumY=-.5f, maximumY=4f;
        public Vector2[] outline;
        public MapShape[] floors;
        public Vector2[] stairs;
    }
    [Serializable] public sealed class MapShape { public Vector2[] points; public bool raised; public int logicalFloor=1; public float elevation; }
    [Serializable] public sealed class MapConnection
    {
        public string from, to;
        public Vector2[] points;
        public float width=1.4f;
        public bool stairs;
        public bool doorway = true;
        public int logicalFloor=1;
    }
}
