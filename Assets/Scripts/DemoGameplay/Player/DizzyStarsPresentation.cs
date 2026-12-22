using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    // Local presentation only. Gameplay/status clocks are synchronized by their owner.
    [DisallowMultipleComponent]
    public sealed class DizzyStarsPresentation : MonoBehaviour
    {
        [SerializeField] private float height = 1.3f;
        private Transform root;
        private Transform[] stars;
        private Mesh mesh;
        private Material material;
        public bool IsVisible => root != null && root.gameObject.activeSelf;
        public void SetHeight(float value) => height = value;
        public void SetVisible(bool active)
        {
            if (active && root == null) Build();
            if (root != null && root.gameObject.activeSelf != active) root.gameObject.SetActive(active);
        }
        private void Build()
        {
            root = new GameObject("Dizzy Stars (local)").transform;root.SetParent(transform,false);
            mesh = new Mesh { name = "Five point status star" };
            var vertices = new Vector3[11];var colors = new Color[11];var uv = new Vector2[11];var triangles = new int[30];
            for(int i=0;i<11;i++) colors[i]=new Color(1f,.83f,.16f,1f);
            for(int i=0;i<10;i++)
            {
                float a=(90f+i*36f)*Mathf.Deg2Rad;float r=(i%2==0?.09f:.04f);
                vertices[i+1]=new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0);
                triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=(i+1)%10+1;
            }
            mesh.vertices=vertices;mesh.colors=colors;mesh.uv=uv;mesh.triangles=triangles;mesh.RecalculateBounds();
            material=new Material(Shader.Find("Sprites/Default"));stars=new Transform[3];
            for(int i=0;i<3;i++)
            {
                var go=new GameObject("Star "+(i+1));go.transform.SetParent(root,false);stars[i]=go.transform;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=80;
            }
        }
        private void LateUpdate()
        {
            if (!IsVisible) return;
            Camera camera=Camera.main;
            root.localPosition=Vector3.up*height;
            for(int i=0;i<stars.Length;i++)
            {
                float a=Time.unscaledTime*4f+i*Mathf.PI*2f/3f;
                stars[i].localPosition=new Vector3(Mathf.Cos(a)*.32f,Mathf.Sin(a)*.035f,Mathf.Sin(a)*.17f);
                stars[i].rotation=camera!=null?camera.transform.rotation:Quaternion.Euler(60,0,0);
            }
        }
        private void OnDisable()=>SetVisible(false);
        private void OnDestroy(){if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);}
    }
}
