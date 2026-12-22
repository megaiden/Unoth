using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Enemies;

namespace Unoth.DemoGameplay.Player
{
    // One pooled layer on the existing local HUD. No enemy Canvas or network UI.
    [DisallowMultipleComponent]
    public sealed class EnemyHealthBarUI : MonoBehaviour
    {
        [SerializeField] private PhotonView ownerView;
        [SerializeField] private Canvas hudCanvas;
        [SerializeField] private LocalCameraOcclusion occlusion;
        [Min(1f)] [SerializeField] private float maximumDistance = 18f;
        [SerializeField] private float headPadding = 9f;
        private sealed class Bar
        {
            public RectTransform root, fill;
            public Text label;
            public EnemyAIController enemy;
            public NetworkHealth health;
            public SpriteRenderer[] sprites;
            public float shown;
            public float current = -1;
            public float maximum = -1;
        }
        private readonly List<Bar> pool = new List<Bar>();
        private readonly Dictionary<EnemyAIController, Bar> active = new Dictionary<EnemyAIController, Bar>();
        private readonly List<EnemyAIController> expired = new List<EnemyAIController>();
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private RectTransform layer;
        private Font font;
        public int VisibleCount { get; private set; }
        private bool OwnsHud => ownerView != null && (!PhotonNetwork.InRoom ||
            (ownerView.IsMine && ownerView.Owner == PhotonNetwork.LocalPlayer));
        private void Awake()
        {
            if (ownerView == null) ownerView = GetComponent<PhotonView>();
            if (occlusion == null) occlusion = GetComponent<LocalCameraOcclusion>();
            if (hudCanvas == null)
            {
                var player = GetComponent<Behaviors.PlayerActionsBehaviour>();
                foreach (var canvas in GetComponentsInChildren<Canvas>(true))
                    if (player != null && canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == player.camera)
                    { hudCanvas = canvas; break; }
            }
        }

        private void LateUpdate()
        {
            Camera camera = PlayerTargetRegistry.LocalGameplayCamera;
            if (!OwnsHud || hudCanvas == null || camera == null) { Hide(); return; }
            if (layer == null)
            {
                layer = Rect("Enemy Health (local pool)", (RectTransform)hudCanvas.transform);
                layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one;
                layer.offsetMin = layer.offsetMax = Vector2.zero;
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            layer.gameObject.SetActive(true); expired.Clear(); VisibleCount = 0;
            Camera uiCamera = hudCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hudCanvas.worldCamera;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(uiCamera, layer.TransformPoint(Vector3.zero));
            float pixelsPerUnit = Vector2.Distance(origin, RectTransformUtility.WorldToScreenPoint(uiCamera, layer.TransformPoint(Vector3.up)));
            float displayScale = Mathf.Clamp(camera.pixelHeight / 1080f, .65f, 1.5f);
            if (pixelsPerUnit < .0001f) { Hide(); return; }
            foreach (var entry in active)
                if (entry.Key == null || !entry.Key.isActiveAndEnabled || entry.Value.health == null || entry.Value.health.IsDead)
                    expired.Add(entry.Key);
            foreach (var enemy in expired) { var bar = active[enemy]; bar.root.gameObject.SetActive(false); bar.enemy = null; active.Remove(enemy); }
            foreach (var enemy in EnemyAIController.ActiveEnemies)
            {
                if (enemy == null || !enemy.isActiveAndEnabled || !enemy.IsAlive) continue;
                if (!active.TryGetValue(enemy, out Bar bar))
                {
                    bar = pool.Find(b => b.enemy == null) ?? BuildBar();
                    bar.enemy = enemy; bar.health = enemy.GetComponent<NetworkHealth>();
                    bar.sprites = enemy.GetComponentsInChildren<SpriteRenderer>(true);
                    bar.shown = bar.health != null ? bar.health.EffectiveHealth / bar.health.EffectiveMaxHealth : 0;
                    bar.current = -1; active.Add(enemy, bar);
                }
                bool visible = TryPosition(bar, camera, out Vector2 screen);
                bar.root.gameObject.SetActive(visible);
                if (!visible) continue;
                VisibleCount++;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen,
                    hudCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hudCanvas.worldCamera, out Vector2 point);
                bar.root.anchoredPosition = point;
                // The player owns a scaled, camera-space Canvas. Normalize actual
                // projected size just as the inventory keycaps do.
                bar.root.localScale = Vector3.one * (displayScale / pixelsPerUnit);
                float target = bar.health.EffectiveHealth / Mathf.Max(1, bar.health.EffectiveMaxHealth);
                bar.shown = Mathf.MoveTowards(bar.shown, target, Time.unscaledDeltaTime * 2.5f);
                bar.fill.anchorMax = new Vector2(bar.shown, 1);
                if (bar.current != bar.health.EffectiveHealth || bar.maximum != bar.health.EffectiveMaxHealth)
                {
                    bar.current = bar.health.EffectiveHealth; bar.maximum = bar.health.EffectiveMaxHealth;
                    bar.label.text = bar.current.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture) + "/" + bar.maximum.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }
        private bool TryPosition(Bar bar, Camera camera, out Vector2 screen)
        {
            screen = Vector2.zero;
            if (bar.health == null || bar.health.IsDead || (bar.enemy.transform.position - transform.position).sqrMagnitude > maximumDistance * maximumDistance) return false;
            bool found = false; Bounds bounds = default; float top = float.MinValue;
            foreach (var sprite in bar.sprites)
            {
                if (sprite == null || !sprite.enabled || !sprite.gameObject.activeInHierarchy || sprite.forceRenderingOff ||
                    sprite.sprite == null || (camera.cullingMask & (1 << sprite.gameObject.layer)) == 0) continue;
                if (!found) bounds = sprite.bounds; else bounds.Encapsulate(sprite.bounds);
                Bounds local = sprite.sprite.bounds;
                for (int i=0;i<4;i++)
                {
                    Vector3 corner=local.center+new Vector3((i&1)==0?-local.extents.x:local.extents.x,(i&2)==0?-local.extents.y:local.extents.y,0);
                    top=Mathf.Max(top,camera.WorldToScreenPoint(sprite.transform.TransformPoint(corner)).y);
                }
                found = true;
            }
            if (!found) return false;
            Vector3 center = camera.WorldToViewportPoint(bounds.center);
            if (center.z <= camera.nearClipPlane || center.x < 0 || center.x > 1 || center.y < 0 || center.y > 1) return false;
            Vector3 ray = bounds.center - camera.transform.position;
            int count = Physics.RaycastNonAlloc(camera.transform.position, ray.normalized, hits, ray.magnitude, 22593, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false; // conservative on overflow
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].collider;
                if (hit.transform.IsChildOf(bar.enemy.transform) || hit.GetComponentInParent<PlayerHealth>() != null || hit.GetComponentInParent<EnemyAIController>() != null) continue;
                var renderer = hit.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.enabled && (occlusion == null || !occlusion.IsSectionFaded(renderer))) return false;
            }
            float displayScale = Mathf.Clamp(camera.pixelHeight / 1080f, .65f, 1.5f);
            screen = new Vector2(camera.WorldToScreenPoint(bounds.center).x, top + headPadding * displayScale);
            return screen.y < camera.pixelRect.yMax - 20 * displayScale;
        }
        private Bar BuildBar()
        {
            var bar = new Bar { root = Rect("Enemy bar", layer) }; bar.root.sizeDelta = new Vector2(54, 7);
            var bg = bar.root.gameObject.AddComponent<Image>(); bg.color = new Color(.045f,.035f,.035f,.95f); bg.raycastTarget = false;
            var inset = Rect("Inset", bar.root); inset.anchorMin = Vector2.zero; inset.anchorMax = Vector2.one; inset.offsetMin = Vector2.one; inset.offsetMax = -Vector2.one;
            bar.fill = Rect("Health", inset); bar.fill.anchorMin = Vector2.zero; bar.fill.anchorMax = Vector2.one; bar.fill.offsetMin = bar.fill.offsetMax = Vector2.zero;
            var fill = bar.fill.gameObject.AddComponent<Image>(); fill.color = new Color(.82f,.12f,.12f); fill.raycastTarget = false;
            var label = Rect("Current-Max", bar.root); label.anchoredPosition = new Vector2(0,11); label.sizeDelta = new Vector2(64,16);
            bar.label = label.gameObject.AddComponent<Text>(); bar.label.font = font; bar.label.fontSize = 11; bar.label.alignment = TextAnchor.MiddleCenter;
            bar.label.color = new Color(1,.95f,.88f); bar.label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0,0,0,.9f); outline.effectDistance = new Vector2(1,-1);
            pool.Add(bar); return bar;
        }
        private static RectTransform Rect(string name, RectTransform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = parent.gameObject.layer; rect.SetParent(parent,false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f); return rect;
        }
        private void Hide(){VisibleCount = 0; if (layer != null) layer.gameObject.SetActive(false);}
        private void OnDisable() => Hide();
        private void OnDestroy(){if (layer != null) Destroy(layer.gameObject);}
    }
}
