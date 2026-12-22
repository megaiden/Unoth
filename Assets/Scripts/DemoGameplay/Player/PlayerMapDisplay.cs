using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Tools;
using Unoth.DemoGameplay.Combat;
using Behaviors;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Local-only radar presentation. Static dungeon floor meshes are combined
    /// into a flat map-only mesh; live players, enemies, chests and pickups are
    /// drawn as lightweight UI markers over the existing minimap RenderTexture.
    /// No radar marker state is sent over Photon.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerToolHolder))]
    [DefaultExecutionOrder(500)]
    public partial class PlayerMapDisplay : MonoBehaviourPun
    {
        private enum MarkerKind
        {
            LocalPlayer,
            Teammate,
            Enemy,
            Chest,
            Item, SpecialEnemy, Boss, Carrier, BossCarrier, Mechanism
        }

        private sealed class MarkerView
        {
            public Transform Target;
            public MarkerKind Kind;
            public Image Image;
            public RectTransform Rect;
            public Text Elevation;
        }

        private static readonly Dictionary<MarkerKind, Sprite> MarkerSprites =
            new Dictionary<MarkerKind, Sprite>();

        private static readonly Color LocalPlayerColor = new Color32(80, 205, 255, 255);
        private static readonly Color TeammateColor = new Color32(65, 220, 155, 255);
        private static readonly Color EnemyColor = new Color32(240, 80, 85, 255);
        private static readonly Color ChestColor = new Color32(245, 190, 65, 255);
        private static readonly Color ItemColor = new Color32(180, 125, 245, 255);

        [SerializeField] private PlayerToolHolder toolHolder;
        [SerializeField] private GameObject mapRoot;
        [SerializeField] private Camera minimapCamera;
        [SerializeField] private bool disableCameraWhenMapHidden = true;

        [Header("Map presentation")]
        [SerializeField] private RawImage mapImage;
        [SerializeField] private RectTransform markerRoot;
        [Min(0.04f)] [SerializeField] private float markerRefreshInterval = 0.1f;
        [Min(12f)] [SerializeField] private float markerSize = 40f;
        [SerializeField] private bool showEnemies = true;
        [SerializeField] private bool showChests = true;
        [SerializeField] private bool showDroppedItems = true;
        [SerializeField] private bool showOtherPlayers = true;

        private readonly Dictionary<int, MarkerView> markers =
            new Dictionary<int, MarkerView>();
        private readonly HashSet<int> seenMarkerKeys =
            new HashSet<int>();

        private readonly List<int> removedMarkerKeys=new List<int>();
        private readonly Stack<MarkerView> markerPool=new Stack<MarkerView>();
        private bool isSubscribed;
        private bool hasStarted;
        private bool mapVisible;
        private float nextMarkerRefresh;
        private Camera gameplayCamera;
        private int originalGameplayCullingMask;
        private int originalMinimapCullingMask;
        private bool changedGameplayCullingMask;
        private bool changedMinimapCullingMask;
        private bool capturedGameplayCullingMask;
        private GameObject localFloorMapObject;
        private Mesh localFloorMapMesh;
        private Material localFloorMapMaterial;
        private bool floorMapBuilt;

        private const string RadarMapLayerName = "RadarMapGeometry";

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || (photonView != null && photonView.IsMine);

        private void Awake()
        {
            if (toolHolder == null)
                toolHolder = GetComponent<PlayerToolHolder>();

            if (minimapCamera == null)
            {
                Minimap follower = GetComponentInChildren<Minimap>(true);
                if (follower != null)
                    minimapCamera = follower.GetComponent<Camera>();
            }

            Behaviors.PlayerActionsBehaviour movement =
                GetComponent<Behaviors.PlayerActionsBehaviour>();
            gameplayCamera = movement != null ? movement.camera : null;
            if (gameplayCamera == null)
                gameplayCamera = Camera.main;

            if (minimapCamera != null)
                originalMinimapCullingMask = minimapCamera.cullingMask;
            if (gameplayCamera != null)
            {
                originalGameplayCullingMask = gameplayCamera.cullingMask;
                capturedGameplayCullingMask = true;
            }
        }

        private void OnEnable()
        {
            Subscribe();
            if (hasStarted)
                RefreshDisplay();
        }

        private void Start()
        {
            hasStarted = true;
            RefreshDisplay();
        }

        private void LateUpdate()
        {
            if (DungeonDefinition != null) { UpdateDungeonMap(); return; }
            if (!IsLocalPlayer || !mapVisible || minimapCamera == null)
                return;

            if (Time.unscaledTime < nextMarkerRefresh)
                return;

            nextMarkerRefresh = Time.unscaledTime + markerRefreshInterval;
            RefreshWorldMarkers();
            PositionMarkers();
        }

        private void OnDisable()
        {
            CloseExpandedMap();
            Unsubscribe();
            mapVisible = false;
            SetMarkersVisible(false);
            if (mapRoot != null && mapRoot.activeSelf)
                mapRoot.SetActive(false);
            if (disableCameraWhenMapHidden && minimapCamera != null)
                minimapCamera.enabled = false;
        }

        private void OnDestroy()
        {
            Canvas.preWillRenderCanvases -= SyncDungeonCanvas;
            if (healthSubscribed && mapHealth != null) mapHealth.Died -= CloseExpandedMap;
            CloseExpandedMap();
            if (expandedPanel != null) Destroy(expandedPanel.gameObject);
            Unsubscribe();
            RestoreCameraMasks();
            if (localFloorMapObject != null)
                Destroy(localFloorMapObject);
            if (localFloorMapMesh != null)
                Destroy(localFloorMapMesh);
            if (localFloorMapMaterial != null)
                Destroy(localFloorMapMaterial);
        }

        private void Subscribe()
        {
            if (isSubscribed || toolHolder == null)
                return;

            toolHolder.InventoryChanged += RefreshDisplay;
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!isSubscribed || toolHolder == null)
                return;

            toolHolder.InventoryChanged -= RefreshDisplay;
            isSubscribed = false;
        }

        public void RefreshDisplay()
        {
            if (DungeonDefinition != null) { RefreshDungeonMap(); return; }
            bool shouldShowMap =
                IsLocalPlayer &&
                toolHolder != null &&
                toolHolder.HasToolType(ToolType.Radar);

            mapVisible = shouldShowMap;

            if (mapRoot != null && mapRoot.activeSelf != shouldShowMap)
                mapRoot.SetActive(shouldShowMap);

            if (disableCameraWhenMapHidden && minimapCamera != null &&
                minimapCamera.enabled != shouldShowMap)
            {
                minimapCamera.enabled = shouldShowMap;
            }

            if (shouldShowMap)
            {
                EnsureMarkerOverlay();
                BuildLocalFloorMapOnce();
                RefreshWorldMarkers();
                PositionMarkers();
            }
            else
            {
                SetMarkersVisible(false);
            }
        }

        private void EnsureMarkerOverlay()
        {
            if (mapImage == null && mapRoot != null)
                mapImage = mapRoot.GetComponentInChildren<RawImage>(true);

            if (mapImage == null)
                return;

            if (markerRoot == null)
            {
                Transform existing = mapImage.transform.Find("RadarMarkers");
                if (existing != null)
                    markerRoot = existing as RectTransform;
            }

            if (markerRoot == null)
            {
                GameObject overlay = new GameObject(
                    "RadarMarkers",
                    typeof(RectTransform),
                    typeof(RectMask2D)
                );
                markerRoot = overlay.GetComponent<RectTransform>();
                markerRoot.SetParent(mapImage.transform, false);
            }

            markerRoot.anchorMin = Vector2.zero;
            markerRoot.anchorMax = Vector2.one;
            markerRoot.offsetMin = Vector2.zero;
            markerRoot.offsetMax = Vector2.zero;
            markerRoot.pivot = new Vector2(0.5f, 0.5f);
            markerRoot.localScale = Vector3.one;
        }

        private void BuildLocalFloorMapOnce()
        {
            if (floorMapBuilt || !IsLocalPlayer || minimapCamera == null)
                return;

            floorMapBuilt = true;
            ResolveGameplayCamera();
            int mapLayer = LayerMask.NameToLayer(RadarMapLayerName);
            if (mapLayer < 0)
            {
                Debug.LogWarning(
                    $"PlayerMapDisplay: add the '{RadarMapLayerName}' layer to TagManager to render the simplified floor map.",
                    this
                );
                return;
            }

            MeshFilter[] filters = FindObjectsOfType<MeshFilter>();
            List<CombineInstance> combine = new List<CombineInstance>(filters.Length);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter == null || filter.sharedMesh == null ||
                    filter.gameObject.scene != gameObject.scene ||
                    !IsWalkableFloorMeshName(filter.gameObject.name))
                {
                    continue;
                }

                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                if (renderer != null && !renderer.enabled)
                    continue;

                Mesh source = filter.sharedMesh;
                for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
                {
                    combine.Add(new CombineInstance
                    {
                        mesh = source,
                        subMeshIndex = subMesh,
                        transform = filter.transform.localToWorldMatrix
                    });
                }
            }

            if (combine.Count == 0)
            {
                // Fall back to the existing top-down scene camera if this scene
                // does not contain the Orgate floor tile naming convention.
                return;
            }

            localFloorMapMesh = new Mesh
            {
                name = "UNOTH_RadarFloorMap",
                indexFormat = IndexFormat.UInt32
            };
            localFloorMapMesh.CombineMeshes(combine.ToArray(), true, true, false);
            localFloorMapMesh.RecalculateBounds();

            localFloorMapObject = new GameObject("UNOTH_RadarFloorMap_Local");
            localFloorMapObject.layer = mapLayer;
            localFloorMapObject.transform.position = Vector3.zero;
            localFloorMapObject.transform.rotation = Quaternion.identity;
            localFloorMapObject.transform.localScale = Vector3.one;
            localFloorMapObject.AddComponent<MeshFilter>().sharedMesh = localFloorMapMesh;

            MeshRenderer mapRenderer = localFloorMapObject.AddComponent<MeshRenderer>();
            Shader flatShader = Shader.Find("Unlit/Color");
            if (flatShader == null)
                flatShader = Shader.Find("Sprites/Default");
            if (flatShader != null)
            {
                localFloorMapMaterial = new Material(flatShader)
                {
                    name = "UNOTH_RadarFloorMap_Material",
                    hideFlags = HideFlags.DontSave
                };
                localFloorMapMaterial.color = new Color(0.27f, 0.34f, 0.40f, 1f);
                mapRenderer.sharedMaterial = localFloorMapMaterial;
            }
            mapRenderer.shadowCastingMode = ShadowCastingMode.Off;
            mapRenderer.receiveShadows = false;
            mapRenderer.lightProbeUsage = LightProbeUsage.Off;
            mapRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            if (gameplayCamera != null)
            {
                gameplayCamera.cullingMask = originalGameplayCullingMask & ~(1 << mapLayer);
                changedGameplayCullingMask = true;
            }

            minimapCamera.cullingMask = 1 << mapLayer;
            changedMinimapCullingMask = true;
        }

        private void ResolveGameplayCamera()
        {
            if (gameplayCamera == null)
            {
                Behaviors.PlayerActionsBehaviour movement =
                    GetComponent<Behaviors.PlayerActionsBehaviour>();
                gameplayCamera = movement != null ? movement.camera : Camera.main;
            }

            if (gameplayCamera != null && !capturedGameplayCullingMask)
            {
                originalGameplayCullingMask = gameplayCamera.cullingMask;
                capturedGameplayCullingMask = true;
            }
        }

        private static bool IsWalkableFloorMeshName(string objectName)
        {
            if (string.IsNullOrEmpty(objectName))
                return false;

            return objectName.StartsWith("floor_A", StringComparison.OrdinalIgnoreCase) ||
                   objectName.StartsWith("floor_B", StringComparison.OrdinalIgnoreCase) ||
                   objectName.StartsWith("floor_big", StringComparison.OrdinalIgnoreCase) ||
                   objectName.StartsWith("floorHole", StringComparison.OrdinalIgnoreCase);
        }

        private void RefreshWorldMarkers() { using (new Unity.Profiling.ProfilerMarker("UNOTH.Map.Registry").Auto()) RefreshWorldMarkersProfiled(); }
        private void RefreshWorldMarkersProfiled()
        {
            if (markerRoot == null || (DungeonDefinition == null && minimapCamera == null))
                return;

            seenMarkerKeys.Clear();

            foreach (PlayerHealth player in PlayerTargetRegistry.ActivePlayers)
            {
                if (player == null || player.IsDead)
                    continue;

                bool isLocal = !PhotonNetwork.InRoom ||
                    (player.photonView != null && player.photonView.IsMine);
                if (!isLocal && !showOtherPlayers)
                    continue;

                int id = player.photonView != null && player.photonView.ViewID != 0
                    ? player.photonView.ViewID
                    : player.GetInstanceID();
                AddMarker(player.gameObject.GetInstanceID(), player.transform,
                    isLocal ? MarkerKind.LocalPlayer : MarkerKind.Teammate);
            }

            if (showEnemies)
            {
                foreach (EnemyAIController enemy in EnemyAIController.ActiveEnemies)
                {
                    if (enemy == null || !enemy.IsAlive)
                        continue;
                    AddMarker(enemy.gameObject.GetInstanceID(), enemy.transform, EnemyMarker(enemy));
                }
            }

            if (showChests || DungeonDefinition != null)
            {
                foreach (ChestInteractable chest in DungeonDefinition != null ? DungeonChests() : ChestInteractable.ActiveChests)
                {
                    if (chest == null || chest.IsOpen)
                        continue;
                    AddMarker(chest.gameObject.GetInstanceID(), chest.transform, MarkerKind.Chest);
                }
            }

            if (showDroppedItems)
            {
                foreach (ToolPickup pickup in ToolPickup.ActivePickups)
                {
                    if (pickup == null || !pickup.IsAvailable)
                        continue;
                    AddMarker(pickup.gameObject.GetInstanceID(), pickup.transform, MarkerKind.Item);
                }
            }

            if(DungeonDefinition!=null)foreach(var mechanism in Unoth.DemoGameplay.Radar.DungeonMapSceneIndex.For(gameObject.scene).Mechanisms)
                if(mechanism!=null&&mechanism.gameObject.activeInHierarchy)AddMarker(mechanism.gameObject.GetInstanceID(),mechanism,MarkerKind.Mechanism);
            removedMarkerKeys.Clear();
            var remove=removedMarkerKeys;
            foreach (KeyValuePair<int, MarkerView> pair in markers)
            {
                if (seenMarkerKeys.Contains(pair.Key))
                    continue;
                remove.Add(pair.Key);
            }

            if (remove.Count>0)
            {
                for (int i = 0; i < remove.Count; i++)
                {
                    MarkerView marker = markers[remove[i]];
                    if (marker.Image != null)
                        marker.Image.gameObject.SetActive(false);
                    markerPool.Push(marker);
                    markers.Remove(remove[i]);
                }
            }
            orderedMarkers.Clear();foreach(var marker in markers.Values)if(marker.Target!=null)orderedMarkers.Add(marker);
            orderedMarkers.Sort(CompareMarkers);
            for(int i=orderedMarkers.Count-1;i>=0;i--){int sibling=orderedMarkers.Count-1-i;if(orderedMarkers[i].Rect.GetSiblingIndex()!=sibling)orderedMarkers[i].Rect.SetSiblingIndex(sibling);}
        }

        private void AddMarker(int key, Transform target, MarkerKind kind)
        {
            if (target == null)
                return;

            if (DungeonDefinition != null && !IsEligibleMapMarker(target, kind)) return;

            seenMarkerKeys.Add(key);
            if (!markers.TryGetValue(key, out MarkerView marker))
            {
                if(markerPool.Count>0){marker=markerPool.Pop();marker.Image.gameObject.SetActive(true);marker.Rect.SetParent(markerRoot,false);}
                else {
                    var markerObject=new GameObject("RadarMarker_"+kind,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
                    var rect=markerObject.GetComponent<RectTransform>();rect.SetParent(markerRoot,false);
                    var image=markerObject.GetComponent<Image>();image.raycastTarget=false;
                    marker=new MarkerView { Image=image,Rect=rect };
                    if(DungeonDefinition!=null){marker.Elevation=MakeText(rect,"Elevation",10,TextAnchor.MiddleCenter,new Color(.92f,.87f,.7f));
                        marker.Elevation.rectTransform.anchorMin=marker.Elevation.rectTransform.anchorMax=new Vector2(1,.5f);marker.Elevation.rectTransform.sizeDelta=new Vector2(10,14);marker.Elevation.rectTransform.anchoredPosition=new Vector2(4,0);}
                }
                marker.Target=target;marker.Kind=kind;marker.Image.name="RadarMarker_"+kind;
                marker.Rect.sizeDelta=Vector2.one*markerSize;
                marker.Image.sprite=GetMarkerSprite(kind);marker.Image.color=GetMarkerColor(kind);
                markers.Add(key, marker);
            }
            else
            {
                marker.Target = target;
                if(marker.Kind!=kind){marker.Kind=kind;marker.Image.name="RadarMarker_"+kind;
                    marker.Image.sprite=GetMarkerSprite(kind);marker.Image.color=GetMarkerColor(kind);}
            }
        }

        private void PositionMarkers()
        {
            if (DungeonDefinition != null) { PositionDungeonMarkers(); return; }
            if (mapImage == null || minimapCamera == null || markerRoot == null)
                return;

            Rect mapRect = mapImage.rectTransform.rect;
            foreach (MarkerView marker in markers.Values)
            {
                if (marker.Target == null || marker.Image == null)
                {
                    if (marker.Image != null) marker.Image.enabled = false;
                    continue;
                }

                Vector3 worldPosition = marker.Target.position;
                Vector3 viewport = minimapCamera.WorldToViewportPoint(worldPosition);
                bool visible = viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f &&
                    viewport.y >= 0f && viewport.y <= 1f;
                marker.Image.enabled = visible;
                if (!visible)
                    continue;

                marker.Rect.anchoredPosition = new Vector2(
                    (viewport.x - 0.5f) * mapRect.width,
                    (viewport.y - 0.5f) * mapRect.height
                );

                if (marker.Kind == MarkerKind.LocalPlayer || marker.Kind == MarkerKind.Teammate)
                {
                    Vector3 forwardPoint = minimapCamera.WorldToViewportPoint(
                        worldPosition + MarkerFacing(marker.Target)
                    );
                    Vector2 direction = new Vector2(
                        forwardPoint.x - viewport.x,
                        forwardPoint.y - viewport.y
                    );
                    if (direction.sqrMagnitude > 0.00000001f)
                    {
                        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
                        marker.Rect.localRotation = Quaternion.Euler(0f, 0f, angle);
                    }
                }
                else
                {
                    marker.Rect.localRotation = Quaternion.identity;
                }
            }
        }

        private static Vector3 MarkerFacing(Transform target)
        {
            // Sprite actors keep a fixed root rotation. Use the same facing sources
            // as their presentation, including the already replicated remote Bow state.
            PlayerBowCombat bow = target.GetComponent<PlayerBowCombat>();
            if (bow != null && bow.CanPresent && bow.IsBusy)
                return bow.Aim;

            int facing;
            if (bow != null && bow.CanPresent)
                facing = bow.Facing;
            else
            {
                PhotonView view = target.GetComponent<PhotonView>();
                PlayerActionsBehaviour movement = target.GetComponent<PlayerActionsBehaviour>();
                if (movement != null && (!PhotonNetwork.InRoom || view == null || view.IsMine))
                    return movement.LastFacingWorldDirection;
                Animator animator = target.GetComponent<Animator>();
                if (animator == null) return Vector3.back;
                facing = animator.GetInteger("facingDirection");
            }
            return facing == 1 ? Vector3.forward : facing == 2 ? Vector3.left :
                facing == 3 ? Vector3.right : Vector3.back;
        }

        private void SetMarkersVisible(bool visible)
        {
            foreach (MarkerView marker in markers.Values)
            {
                if (marker.Image != null)
                    marker.Image.enabled = visible;
            }
        }

        private static int GetNetworkOrInstanceId(GameObject target)
        {
            PhotonView view = target.GetComponent<PhotonView>();
            return view != null && view.ViewID != 0 ? view.ViewID : target.GetInstanceID();
        }

        private static MarkerKind EnemyMarker(EnemyAIController enemy)
        {
            var profile=enemy.GetComponent<EnemyBehaviorProfile>();
            var type=profile!=null?profile.Archetype:EnemyArchetype.BrownSpider;
            bool boss=type==EnemyArchetype.Cyclops||type==EnemyArchetype.SpikesDemon||type==EnemyArchetype.MotherSpider;
            if(enemy.GetComponent<EnemyLootCarrier>()?.IsEmpowered==true)return boss?MarkerKind.BossCarrier:MarkerKind.Carrier;
            return boss?MarkerKind.Boss:type==EnemyArchetype.WhiteSpider||type==EnemyArchetype.GoblinStaff?MarkerKind.SpecialEnemy:MarkerKind.Enemy;
        }

        private static Color GetMarkerColor(MarkerKind kind)
        {
            switch (kind)
            {
                case MarkerKind.LocalPlayer: return LocalPlayerColor;
                case MarkerKind.Teammate: return TeammateColor;
                case MarkerKind.Enemy: case MarkerKind.SpecialEnemy: case MarkerKind.Boss: case MarkerKind.Carrier: case MarkerKind.BossCarrier: return Color.white;
                case MarkerKind.Chest: return Color.white;
                default: return Color.white;
            }
        }

        private static Sprite GetMarkerSprite(MarkerKind kind)
        {
            if (MarkerSprites.TryGetValue(kind, out Sprite sprite) && sprite != null)
                return sprite;

            const int size = 16;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UNOTH_RadarMarker_" + kind,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            Color32[] pixels = new Color32[size * size];
            bool player=kind==MarkerKind.LocalPlayer||kind==MarkerKind.Teammate;
            string[] skull={"................","................",".....######.....","...##########...","...##########...","...##..##..##...","...##..##..##...","...##########...","....###..###....",".....######.....",".....#.#.##.....","................","................","................","................","................"};
            if(kind==MarkerKind.Boss||kind==MarkerKind.BossCarrier){skull[1]="..#..........#..";skull[2]="..##.######.##..";skull[3]="..############..";skull[8]="....##.##.##....";skull[10]=".....##..##.....";}
            string[] chest={"................","................","................","...##########...","..############..","..##........##..","..############..","..#####GG#####..","..#....GG....#..","..#..........#..","..############..","................","................","................","................","................"};
            string[] item={"................","................","....##..........","...###.....##...","....###...###...",".....###.###....","......#####.....",".......###......","......#####.....",".....###.###....","....###...###...","...###.....##...","....#...........","................","................","................"};
            string[] mechanism={"................",".......##.......","......####......",".....##..##.....","....##....##....","...##..##..##...","..##..####..##..",".##..######..##.",".##..######..##.","..##..####..##..","...##..##..##...","....##....##....",".....##..##.....","......####......",".......##.......","................"};
            var glyph=kind==MarkerKind.Mechanism?mechanism:kind==MarkerKind.Chest?chest:kind==MarkerKind.Item?item:skull;
            bool carrier=kind==MarkerKind.Carrier||kind==MarkerKind.BossCarrier;
            Color main=kind==MarkerKind.Mechanism?new Color(.78f,.7f,1):kind==MarkerKind.Chest?ChestColor:kind==MarkerKind.Item?new Color(.25f,.9f,1):carrier?new Color(.77f,.43f,1):kind==MarkerKind.SpecialEnemy?new Color(1,.58f,.2f):kind==MarkerKind.Boss?new Color(1,.3f,.2f):EnemyColor;
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                float nx=(x+.5f)/size*2-1,ny=(y+.5f)/size*2-1;
                if(player){bool inside=kind==MarkerKind.LocalPlayer?ny>=-.58f&&ny<=.78f&&Mathf.Abs(nx)<=(.78f-ny)*.62f:nx*nx+ny*ny<=.62f*.62f;if(inside)pixels[y*size+x]=Color.white;continue;}
                char pixel=glyph[15-y][x];
                if(pixel=='#')pixels[y*size+x]=main;
                if(pixel=='G'||(carrier&&((y==1&&x>=4&&x<=11)||(y==2&&(x==3||x==12)))))pixels[y*size+x]=new Color(1,.8f,.28f);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.name = "UNOTH_RadarMarker_" + kind;
            sprite.hideFlags = HideFlags.DontSave;
            MarkerSprites[kind] = sprite;
            return sprite;
        }

        private void RestoreCameraMasks()
        {
            if (changedGameplayCullingMask && gameplayCamera != null)
                gameplayCamera.cullingMask = originalGameplayCullingMask;
            if (changedMinimapCullingMask && minimapCamera != null)
                minimapCamera.cullingMask = originalMinimapCullingMask;
            changedGameplayCullingMask = false;
            changedMinimapCullingMask = false;
        }
    }
}
