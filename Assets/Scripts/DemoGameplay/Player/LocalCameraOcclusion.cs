using System.Collections.Generic;
using Behaviors;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>Built-in camera presentation only. No RPC or network state.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class LocalCameraOcclusion : MonoBehaviour
    {
        [SerializeField] private PhotonView ownerView;
        [SerializeField] private PlayerActionsBehaviour player;
        [SerializeField] private SpriteRenderer bodySprite;
        [SerializeField] private SpriteRenderer actionSprite;
        [SerializeField] private Shader dungeonFadeShader;
        [SerializeField] private Shader silhouetteShader;
        [Tooltip("Default, Dungeon, CombatBlocker, JumpBlocker and Walls. Floors and gameplay objects are filtered separately.")]
        [SerializeField] private LayerMask occluderLayers = 22593;
        [Range(.1f, .6f)] [SerializeField] private float wallOpacity = .3f;
        [Range(.05f, .5f)] [SerializeField] private float transitionSeconds = .22f;
        [Range(.02f, .2f)] [SerializeField] private float detectionInterval = .05f;
        [Tooltip("Larger/combined renderers use the silhouette instead of fading a whole room.")]
        [Min(1f)] [SerializeField] private float maximumSectionSpan = 8f;
        [SerializeField] private Color silhouetteColor = new Color(.35f, .55f, .58f, .7f);

        private sealed class Fade
        {
            public MeshRenderer renderer;
            public Material[] original, local;
            public float opacity = 1f;
            public bool applied;
        }
        private readonly RaycastHit[] hits = new RaycastHit[96];
        private readonly HashSet<MeshRenderer> obstructing = new HashSet<MeshRenderer>();
        private readonly Dictionary<MeshRenderer, Fade> fades = new Dictionary<MeshRenderer, Fade>();
        private readonly List<MeshRenderer> expired = new List<MeshRenderer>();
        private readonly HashSet<MeshRenderer> unsupported = new HashSet<MeshRenderer>();
        private Camera targetCamera, commandCamera;
        private PlayerHealth health;
        private float nextDetection, fallbackOpacity;
        private bool needsSilhouette;
        private Material silhouetteMaterial;
        private CommandBuffer silhouetteCommands;
        private static readonly int Visibility = Shader.PropertyToID("_Visibility");
        private static readonly int SilhouetteColor = Shader.PropertyToID("_SilhouetteColor");
        private const string CompatibleShader = "zerinlabs/sh_SOLID_standardWithVertexColor";

        private void Awake()
        {
            if (ownerView == null) ownerView = GetComponent<PhotonView>();
            if (player == null) player = GetComponent<PlayerActionsBehaviour>();
            if (bodySprite == null) bodySprite = GetComponent<SpriteRenderer>();
            health = GetComponent<PlayerHealth>();
        }
        private void OnEnable()
        {
            Camera.onPreCull += BeforeCamera;
            Camera.onPostRender += AfterCamera;
            SceneManager.sceneUnloaded += SceneUnloaded;
        }
        // No scene search and no MasterClient shortcut. This is the player
        // prefab's explicit camera, including when that reference is replaced.
        public bool HasLocalOwnership => ownerView != null && (!PhotonNetwork.InRoom ||
            (ownerView.IsMine && ownerView.Owner != null && ownerView.Owner == PhotonNetwork.LocalPlayer));
        public bool IsSectionFaded(MeshRenderer section) => HasLocalOwnership && section != null &&
            fades.TryGetValue(section, out Fade fade) && fade.opacity <= .5f;
        private bool CanPresent => HasLocalOwnership && player != null &&
            (health == null || !health.IsDead) && player.gameObject.activeInHierarchy;

        private void LateUpdate() => Tick(Time.unscaledDeltaTime);
        private void Tick(float deltaTime)
        {
            Camera nextCamera = player != null ? player.camera : null;
            if (targetCamera != nextCamera) { Cleanup(); targetCamera = nextCamera; }
            if (!CanPresent || targetCamera == null || !targetCamera.isActiveAndEnabled || GraphicsSettings.currentRenderPipeline != null)
            { Cleanup(); return; }
            if (Time.unscaledTime >= nextDetection)
            {
                Detect();
                nextDetection = Time.unscaledTime + detectionInterval;
            }
            expired.Clear();
            foreach (var pair in fades)
            {
                Fade fade = pair.Value;
                float desired = obstructing.Contains(pair.Key) ? wallOpacity : 1f;
                fade.opacity = Mathf.MoveTowards(fade.opacity, desired, deltaTime * (1f - wallOpacity) / Mathf.Max(.01f, transitionSeconds));
                if (fade.renderer == null || fade.opacity >= 1f && desired == 1f) expired.Add(pair.Key);
            }
            foreach (MeshRenderer renderer in expired) { Dispose(fades[renderer]); fades.Remove(renderer); }
            fallbackOpacity = Mathf.MoveTowards(fallbackOpacity, needsSilhouette ? 1f : 0f, deltaTime / Mathf.Max(.01f, transitionSeconds));
        }

        private SpriteRenderer VisibleSprite => actionSprite != null && actionSprite.enabled &&
            !actionSprite.forceRenderingOff && actionSprite.gameObject.activeInHierarchy && actionSprite.sprite != null
            ? actionSprite
            : bodySprite != null && !bodySprite.forceRenderingOff ? bodySprite : null;
        private void Detect()
        {
            obstructing.Clear(); needsSilhouette = false;
            SpriteRenderer sprite = VisibleSprite;
            if (sprite == null || !sprite.enabled || sprite.sprite == null) return;
            Bounds bounds = sprite.bounds;
            for (int point = 0; point < 3; point++)
            {
                Vector3 target = bounds.center;
                target.y = Mathf.Lerp(bounds.min.y, bounds.max.y, .12f + point * .38f);
                Vector3 viewport = targetCamera.WorldToViewportPoint(target);
                if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) continue;
                Ray ray = targetCamera.ViewportPointToRay(viewport);
                float distance = Vector3.Dot(target - ray.origin, ray.direction) - .04f;
                if (distance <= 0f) continue;
                int count = Physics.RaycastNonAlloc(ray, hits, distance, occluderLayers & targetCamera.cullingMask, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) needsSilhouette = true;
                for (int i = 0; i < count; i++)
                {
                    Collider collider = hits[i].collider;
                    if (!IsDungeonGeometry(collider, bounds)) continue;
                    // Orgate MeshColliders and MeshRenderers share the same
                    // section object. Do not walk up to a whole dungeon root.
                    MeshRenderer renderer = collider.GetComponent<MeshRenderer>();
                    if (renderer == null) renderer = collider.GetComponentInParent<MeshRenderer>();
                    if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                        Unoth.DemoGameplay.Radar.RadarOnlyBridge.IsBridgeRenderer(renderer)) continue;
                    if ((targetCamera.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                    if (!CanFade(renderer)) { needsSilhouette = true; continue; }
                    obstructing.Add(renderer);
                }
            }
        }

        private bool IsDungeonGeometry(Collider collider, Bounds body)
        {
            if (collider == null || collider.isTrigger || collider.transform.IsChildOf(transform)) return false;
            // Floors below the feet cannot hide the body. Thin floor surfaces,
            // pickups, switches, actors and manipulable cubes are never faded.
            if (collider.bounds.max.y <= body.min.y + .08f || collider.bounds.size.y < .45f) return false;
            if (collider.GetComponentInParent<PlayerActionsBehaviour>() != null ||
                collider.GetComponentInParent<EnemyAIController>() != null ||
                collider.GetComponentInParent<ToolPickup>() != null ||
                collider.GetComponentInParent<PressurePlateSwitch>() != null ||
                collider.GetComponentInParent<PushableObject>() != null ||
                collider.GetComponentInParent<IInteractable>() != null) return false;
            return true;
        }

        private bool CanFade(MeshRenderer renderer)
        {
            Vector3 size = renderer.bounds.size;
            if (Mathf.Max(size.x, size.y, size.z) > maximumSectionSpan || renderer.isPartOfStaticBatch) return false;
            if (fades.ContainsKey(renderer)) return true;
            if (unsupported.Contains(renderer)) return false;
            if (dungeonFadeShader == null || !dungeonFadeShader.isSupported) return false;
            Material[] original = renderer.sharedMaterials;
            if (original.Length == 0) return false;
            foreach (Material material in original)
                if (material == null || material.shader == null || material.shader.name != CompatibleShader)
                { unsupported.Add(renderer); return false; }
            var fade = new Fade { renderer = renderer, original = original, local = new Material[original.Length] };
            for (int i = 0; i < original.Length; i++)
            {
                fade.local[i] = new Material(original[i]) { shader = dungeonFadeShader, hideFlags = HideFlags.HideAndDontSave };
                fade.local[i].SetFloat(Visibility, 1f);
            }
            fades.Add(renderer, fade);
            return true;
        }

        private void BeforeCamera(Camera camera)
        {
            // Restore before ANY camera. In particular the minimap, Scene view,
            // reflection and another player's camera must see original assets.
            RestoreApplied();
            if (camera != targetCamera || !CanPresent || !isActiveAndEnabled) return;
            foreach (Fade fade in fades.Values)
            {
                if (fade.renderer == null || fade.opacity >= 1f) continue;
                foreach (Material material in fade.local) material.SetFloat(Visibility, fade.opacity);
                fade.renderer.sharedMaterials = fade.local;
                fade.applied = true;
            }
            // This command buffer runs after UI transparency. Do not paint the
            // world-space silhouette over the local player's opaque map overlay.
            if (GetComponent<PlayerMapDisplay>()?.IsExpanded == true) return;
            SpriteRenderer sprite = VisibleSprite;
            if (fallbackOpacity <= .001f || sprite == null || !sprite.enabled || silhouetteShader == null || !silhouetteShader.isSupported) return;
            if (silhouetteMaterial == null) silhouetteMaterial = new Material(silhouetteShader) { hideFlags = HideFlags.HideAndDontSave };
            Color color = silhouetteColor; color.a *= fallbackOpacity;
            silhouetteMaterial.SetColor(SilhouetteColor, color);
            if (silhouetteCommands == null) silhouetteCommands = new CommandBuffer { name = "Local Naika occlusion silhouette" };
            silhouetteCommands.Clear();
            silhouetteCommands.DrawRenderer(sprite, silhouetteMaterial, 0, 0);
            camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, silhouetteCommands);
            commandCamera = camera;
        }
        private void AfterCamera(Camera camera) => RestoreApplied();
        private void RestoreApplied()
        {
            foreach (Fade fade in fades.Values)
            {
                if (fade.applied && fade.renderer != null) fade.renderer.sharedMaterials = fade.original;
                fade.applied = false;
            }
            if (commandCamera != null && silhouetteCommands != null)
                commandCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, silhouetteCommands);
            commandCamera = null;
        }
        private static void Release(Object value)
        { if (value != null) { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); } }
        private static void Dispose(Fade fade)
        {
            if (fade.applied && fade.renderer != null) fade.renderer.sharedMaterials = fade.original;
            foreach (Material material in fade.local) Release(material);
        }
        private void Cleanup()
        {
            RestoreApplied();
            foreach (Fade fade in fades.Values) Dispose(fade);
            fades.Clear(); obstructing.Clear(); expired.Clear(); unsupported.Clear();
            needsSilhouette = false; fallbackOpacity = 0f; nextDetection = 0f;
            if (silhouetteCommands != null) { silhouetteCommands.Release(); silhouetteCommands = null; }
            Release(silhouetteMaterial); silhouetteMaterial = null;
        }
        private void SceneUnloaded(Scene scene) => Cleanup();
        private void OnDisable()
        {
            Camera.onPreCull -= BeforeCamera; Camera.onPostRender -= AfterCamera;
            SceneManager.sceneUnloaded -= SceneUnloaded;
            Cleanup();
        }
        private void OnDestroy() => Cleanup();
    }
}
