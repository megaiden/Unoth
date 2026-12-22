using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    // Camera-scoped tint preserves SpriteRenderer.color, action-pose copying,
    // lighting and any pre-existing material property overrides exactly.
    [DisallowMultipleComponent]
    public sealed class FrozenPresentation : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer[] characterSprites;
        [SerializeField] private Sprite iceCrystal;
        private MaterialPropertyBlock[] original;
        private MaterialPropertyBlock tinted;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private bool visible, applied;
        private Transform root;
        private SpriteRenderer[] crystals;
        public bool IsVisible => visible;
        private void Awake()
        {
            tinted = new MaterialPropertyBlock();
            if (characterSprites == null || characterSprites.Length == 0)
            {
                var action = GetComponent<PlayerActionPresentation>();
                characterSprites = action != null ? action.CharacterSprites : new[] { GetComponent<SpriteRenderer>() };
            }
            if (iceCrystal == null) iceCrystal = Resources.Load<Sprite>("EnemyProjectiles/IceProjectile");
        }
        private void OnEnable(){Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera;}
        public void SetVisible(bool value)
        {
            visible = value;
            if (!visible) Restore();
            if (visible && root == null && iceCrystal != null)
            {
                root = new GameObject("Frost crystals (local)").transform; root.SetParent(transform,false);
                crystals = new SpriteRenderer[3];
                for (int i=0;i<crystals.Length;i++)
                {
                    var child = new GameObject("Frost "+i); child.transform.SetParent(root,false);
                    crystals[i] = child.AddComponent<SpriteRenderer>(); crystals[i].sprite = iceCrystal;
                    crystals[i].color = new Color(.7f,.95f,1f,.8f); crystals[i].sortingOrder = 17;
                    child.transform.localScale = Vector3.one*.05f;
                }
            }
            if(root!=null)root.gameObject.SetActive(visible);
        }
        private void LateUpdate()
        {
            if (!visible || crystals == null) return;
            Camera camera = PlayerTargetRegistry.LocalGameplayCamera;
            if (camera == null) return;
            Vector3 basePosition = transform.position;
            // Use world axes, not Naika's tilted sprite root.
            for (int i=0;i<crystals.Length;i++)
            {
                crystals[i].transform.position = basePosition + camera.transform.right*(i==0?-.32f:i==1?.3f:.05f) + Vector3.up*(i==2?.4f:-.2f);
                crystals[i].transform.rotation = camera.transform.rotation * Quaternion.Euler(0,0,i==0?65:110);
            }
        }
        private void BeforeCamera(Camera camera)
        {
            Restore();
            if (!visible || camera != PlayerTargetRegistry.LocalGameplayCamera || characterSprites == null) return;
            if (original == null || original.Length != characterSprites.Length)
            {
                original = new MaterialPropertyBlock[characterSprites.Length];
                for(int i=0;i<original.Length;i++)original[i]=new MaterialPropertyBlock();
            }
            for(int i=0;i<characterSprites.Length;i++)
            {
                var sprite=characterSprites[i];if(sprite==null)continue;
                sprite.GetPropertyBlock(original[i]);sprite.GetPropertyBlock(tinted);
                Color color = tinted.GetColor(ColorId);
                if (color == default(Color)) color = sprite.sharedMaterial != null && sprite.sharedMaterial.HasProperty(ColorId) ? sprite.sharedMaterial.GetColor(ColorId) : Color.white;
                tinted.SetColor(ColorId,color*new Color(.48f,.85f,1f,1f));sprite.SetPropertyBlock(tinted);
            }
            applied=true;
        }
        private void AfterCamera(Camera camera)=>Restore();
        private void Restore()
        {
            if(!applied||original==null)return;
            for(int i=0;i<characterSprites.Length;i++)if(characterSprites[i]!=null)characterSprites[i].SetPropertyBlock(original[i]);
            applied=false;
        }
        private void OnDisable(){Camera.onPreCull-=BeforeCamera;Camera.onPostRender-=AfterCamera;SetVisible(false);}
        private void OnDestroy(){Restore();if(root!=null)Destroy(root.gameObject);}
    }
}
