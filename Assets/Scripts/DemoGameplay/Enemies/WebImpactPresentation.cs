using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    /// <summary>Local-only silk spread; the authoritative projectile sends one impact event.</summary>
    public sealed class WebImpactPresentation : MonoBehaviour
    {
        private SpriteRenderer visual;
        private float age;
        public static void Spawn(Vector3 position)
        {
            var sprite = Resources.Load<Sprite>("EnemyProjectiles/WebProjectile");
            if (sprite == null) return;
            var obj = new GameObject("WebImpact", typeof(SpriteRenderer), typeof(WebImpactPresentation));
            obj.transform.position = position;
            var effect = obj.GetComponent<WebImpactPresentation>();
            effect.visual = obj.GetComponent<SpriteRenderer>();
            effect.visual.sprite = sprite;
            effect.visual.sortingOrder = 16;
            obj.transform.localScale = Vector3.one * .55f;
        }
        private void LateUpdate()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / .22f);
            transform.localScale = Vector3.one * Mathf.Lerp(.55f, 1.05f, t);
            visual.color = new Color(1f, 1f, 1f, 1f-t);
            Camera camera = PlayerTargetRegistry.LocalGameplayCamera;
            if (camera == null) camera = Camera.main;
            if (camera != null) transform.rotation = camera.transform.rotation;
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
