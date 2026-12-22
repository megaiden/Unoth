using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Behaviors;
[InitializeOnLoad]
public static class UnityStairTraversalTests
{
    static IEnumerator routine;static double resume;const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static UnityStairTraversalTests(){EditorApplication.update+=Tick;}
    public static void Diagnose(){UnityOrgateMapTests.Run();SessionState.SetBool("OrgateMap",false);SessionState.SetBool("StairDiagnose",true);}
    static void Tick(){if(!SessionState.GetBool("StairDiagnose",false)||!EditorApplication.isPlaying)return;try{
        if(routine==null)routine=Checks();if(Time.timeAsDouble<resume)return;
        if(routine.MoveNext()){resume=Time.timeAsDouble+(routine.Current is float d?d:0);return;}
        Debug.Log("STAIR_DIAGNOSIS_COMPLETE");EditorApplication.Exit(0);
    }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    static Mesh Ramp(Mesh source){
        var v=source.vertices;var idx=source.triangles;var vertices=new List<Vector3>();var triangles=new List<int>();
        for(int i=0;i<idx.Length;i+=3){Vector3 a=v[idx[i]],b=v[idx[i+1]],c=v[idx[i+2]];
            Vector3 normal=Vector3.Cross(b-a,c-a).normalized;
            // Preserve exact authored side walls; replace only treads/risers with slope.
            if(Mathf.Abs(normal.x)<.99f)continue;
            int first=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);triangles.AddRange(new[]{first,first+1,first+2});
        }
        int start=vertices.Count;vertices.AddRange(new[]{new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,2,-1),new Vector3(-1,2,-1)});
        triangles.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
        var mesh=new Mesh{name=source.name+"_RampCandidate"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.RecalculateNormals();return mesh;
    }
    static IEnumerator Checks(){
        Application.runInBackground=true;Time.captureFramerate=0;yield return .2f;
        var actor=GameObject.Find("MapAcceptanceNaika");var move=actor.GetComponent<PlayerActionsBehaviour>();move.enabled=false;
        foreach(var script in actor.GetComponents<MonoBehaviour>())if(!(script is Photon.Pun.PhotonView))script.enabled=false;
        actor.transform.rotation=Quaternion.Euler(59.44f,0,0);
        var body=actor.GetComponent<Rigidbody>();body.isKinematic=false;body.useGravity=true;
        var capsule=actor.GetComponent<CapsuleCollider>();Debug.Log("STAIR_CAPSULE root="+actor.transform.eulerAngles+" axis="+actor.transform.up+" bounds="+capsule.bounds+" constraints="+body.constraints);
        var probe=actor.AddComponent<StairContactProbe>();Physics.autoSimulation=false;var fixedMove=typeof(PlayerActionsBehaviour).GetMethod("FixedUpdate",F);
        var stairs=UnityEngine.Object.FindObjectsOfType<MeshCollider>().Where(c=>c.sharedMesh!=null&&c.sharedMesh.name.StartsWith("stairs_")).ToArray();
        var originals=stairs.Select(c=>c.sharedMesh).ToArray();
        var rows=new List<string>{"mode,stair,direction,offset,frame,x,y,z,localZ,speedY"};
        foreach(int mode in new[]{4}){ bool ramp=mode>0;
            if(ramp)for(int i=0;i<stairs.Length;i++){stairs[i].sharedMesh=Ramp(originals[i]);stairs[i].sharedMaterial=new PhysicMaterial("RampZeroFriction"){dynamicFriction=0,staticFriction=0,frictionCombine=PhysicMaterialCombine.Minimum};}
            foreach(var stair in stairs)foreach(bool up in new[]{true,false}){
                Vector3 start=stair.transform.TransformPoint(new Vector3(0,up?1:3,up?1.75f:-1.75f));
                body.position=start;body.velocity=Vector3.zero;body.angularVelocity=Vector3.zero;Physics.SyncTransforms();Set(move,"moveVector",Vector3.zero);
                for(int frame=0;frame<100;frame++)Physics.Simulate(.02f);
                Vector3 settled=body.position;Vector3 direction=stair.transform.TransformDirection(up?Vector3.back:Vector3.forward);
                Set(move,"moveVector",direction);
                for(int frame=0;frame<150;frame++){
                    if(mode==4){
                        var contact=probe.Contacts.FirstOrDefault(c=>c.otherCollider==stair&&c.normal.y>.6f);
                        Set(move,"moveVector",contact.otherCollider!=null?Vector3.ProjectOnPlane(direction,contact.normal).normalized:direction);
                        if(contact.otherCollider!=null)body.velocity=Vector3.zero;
                    }
                    if(mode==3){
                        var hits=Physics.RaycastAll(capsule.bounds.center+Vector3.up*.4f,Vector3.down,2.5f);
                        var support=hits.Where(h=>h.collider==stair&&h.normal.y>.5f).OrderBy(h=>h.distance).FirstOrDefault();
                        Set(move,"moveVector",support.collider!=null?Vector3.ProjectOnPlane(direction,support.normal).normalized:direction);
                    }
                    probe.Contacts.Clear();fixedMove.Invoke(move,null);Physics.Simulate(.02f);
                    var p=body.position;rows.Add(string.Join(",",ramp?"ramp":"original",stair.name,up?"up":"down",0,frame,p.x,p.y,p.z,stair.transform.InverseTransformPoint(p).z,body.velocity.y));
                }
                var contacts=probe.Contacts;int contactCount=contacts.Count;
                for(int k=0;k<contactCount;k++)Debug.Log("STAIR_CONTACT mode="+mode+" stair="+stair.name+" other="+contacts[k].otherCollider.name+" point="+contacts[k].point.ToString("F3")+" normal="+contacts[k].normal.ToString("F3")+" bounds="+contacts[k].otherCollider.bounds);
                Vector3 finish=stair.transform.InverseTransformPoint(body.position);
                Debug.Log("STAIR_TRIAL "+("mode"+mode)+" "+stair.name+" "+(up?"up":"down")+" settled="+settled.ToString("F3")+" finalLocal="+finish.ToString("F3"));
            }
        }
        Physics.autoSimulation=true;string output=Path.GetFullPath("../../StairLightingEvidence");Directory.CreateDirectory(output);File.WriteAllLines(Path.Combine(output,"Traversal-Contacts.csv"),rows);yield return null;
    }
}



public class StairContactProbe : MonoBehaviour { public List<ContactPoint> Contacts=new List<ContactPoint>();void OnCollisionStay(Collision collision){Contacts.AddRange(collision.contacts);}void OnCollisionEnter(Collision collision){Contacts.AddRange(collision.contacts);} }
