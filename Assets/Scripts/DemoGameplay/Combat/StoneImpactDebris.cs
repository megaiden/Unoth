using UnityEngine;

namespace Unoth.DemoGameplay.Combat
{
    // Local presentation only: no colliders, rigidbodies or network objects.
    public sealed class StoneImpactDebris : MonoBehaviour
    {
        private Transform[] fragments;
        private Vector3[] velocities,spins;
        private float age,lifetime,floor;
        private Mesh mesh;
        private Material dustMaterial;
        private Texture2D dustTexture;
        public static void Spawn(Transform stone,Bounds bounds,Vector3 impact,bool collapse,int stage,Material material,float lifetime)
        {
            var effect=new GameObject("Stone impact debris").AddComponent<StoneImpactDebris>();
            effect.lifetime=lifetime;effect.floor=stone.TransformPoint(bounds.min).y;
            int count=collapse?18:3+stage*2;
            effect.fragments=new Transform[count];effect.velocities=new Vector3[count];effect.spins=new Vector3[count];
            effect.mesh=new Mesh { name="Stone fracture chip" };
            effect.mesh.vertices=new[]{new Vector3(-.5f,-.4f,-.4f),new Vector3(.5f,-.4f,-.3f),new Vector3(0,-.3f,.5f),new Vector3(.1f,.6f,0)};
            effect.mesh.triangles=new[]{0,2,1,0,1,3,1,2,3,2,0,3};
            effect.mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};effect.mesh.RecalculateNormals();
            var rng=new System.Random(stage*83+(int)(Time.time*100));
            for(int i=0;i<count;i++)
            {
                var chip=new GameObject("Stone chip",typeof(MeshFilter),typeof(MeshRenderer));chip.transform.SetParent(effect.transform);
                chip.GetComponent<MeshFilter>().sharedMesh=effect.mesh;chip.GetComponent<MeshRenderer>().sharedMaterial=material;
                float x=(float)rng.NextDouble(),y=(float)rng.NextDouble(),z=(float)rng.NextDouble();
                chip.transform.position=collapse?stone.TransformPoint(bounds.min+Vector3.Scale(bounds.size,new Vector3(x,y,z))):impact;
                chip.transform.localScale=Vector3.one*(collapse?.16f+y*.35f:.025f+y*.06f);
                effect.fragments[i]=chip.transform;effect.velocities[i]=new Vector3((x-.5f)*2,1+y*2,(z-.5f)*2);
                effect.spins[i]=new Vector3(x,y,z)*280;
            }
            var dust=new GameObject("Stone dust",typeof(ParticleSystem));dust.transform.SetParent(effect.transform);dust.transform.position=collapse?stone.TransformPoint(bounds.center):impact;
            var ps=dust.GetComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=.3f;main.startLifetime=1.4f;main.startSpeed=.5f;main.startSize=collapse?.65f:.22f;main.startColor=new Color(.52f,.49f,.44f,.5f);main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.rateOverTime=0;emission.SetBursts(new[]{new ParticleSystem.Burst(0,(short)(collapse?22:7+stage*2))});
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=collapse?.45f:.05f;
            var col=ps.colorOverLifetime;col.enabled=true;var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(.6f,0),new GradientAlphaKey(0,1)});col.color=gradient;
            effect.dustTexture=new Texture2D(32,32,TextureFormat.RGBA32,false);var pixels=new Color[1024];
            for(int y=0;y<32;y++)for(int x=0;x<32;x++){float a=Mathf.Clamp01(1-new Vector2((x-15.5f)/16,(y-15.5f)/16).sqrMagnitude);pixels[y*32+x]=new Color(1,1,1,a*a);}
            effect.dustTexture.SetPixels(pixels);effect.dustTexture.Apply();
            effect.dustMaterial=new Material(Shader.Find("Particles/Standard Unlit"));effect.dustMaterial.mainTexture=effect.dustTexture;
            effect.dustMaterial.SetFloat("_Mode",2);effect.dustMaterial.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);effect.dustMaterial.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);effect.dustMaterial.SetInt("_ZWrite",0);effect.dustMaterial.EnableKeyword("_ALPHABLEND_ON");effect.dustMaterial.renderQueue=3000;
            dust.GetComponent<ParticleSystemRenderer>().sharedMaterial=effect.dustMaterial;ps.Play();
        }
        private void Update()
        {
            age+=Time.deltaTime;
            for(int i=0;i<fragments.Length;i++)
            {
                velocities[i]+=Physics.gravity*Time.deltaTime;var p=fragments[i].position+velocities[i]*Time.deltaTime;
                if(p.y<floor){p.y=floor;velocities[i]=new Vector3(velocities[i].x*.7f,-velocities[i].y*.2f,velocities[i].z*.7f);}
                fragments[i].position=p;fragments[i].Rotate(spins[i]*Time.deltaTime);
                if(age>lifetime-.5f)fragments[i].localScale*=Mathf.Max(0,1-Time.deltaTime*9);
            }
            if(age>=lifetime)Destroy(gameObject);
        }
        private void OnDestroy(){if(mesh!=null)Destroy(mesh);if(dustMaterial!=null)Destroy(dustMaterial);if(dustTexture!=null)Destroy(dustTexture);}
    }
}
