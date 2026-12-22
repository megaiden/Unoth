using Behaviors;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Radar;
using Unoth.DemoGameplay.Tools;

namespace Unoth.DemoGameplay.Player
{
    public partial class PlayerMapDisplay
    {
        [Header("Authored dungeon map")]
        [SerializeField] private TextAsset dungeonMapAsset;
        private DungeonMapDefinition dungeonDefinition;
        private RectTransform expandedPanel;
        private DungeonMapGraphic smallGraphic, expandedGraphic;
        private Text roomLabel, closeLabel, smallHint;
        private ToolPickup lastMapItem;
        private float nextDiscoveryRequest;
        private float nextConnectionRequest;
        private string requestedRoom;
        private bool wasNetworkRoom;
        private bool disconnected;
        private PlayerHealth mapHealth;
        private bool healthSubscribed;
        private Canvas mapCanvas;
        private int mapCanvasSortingOrder;
        private RectTransform projectionRoot;
        private readonly System.Collections.Generic.List<Transform> projectionAncestors=new System.Collections.Generic.List<Transform>();
        private readonly System.Collections.Generic.List<RectTransform> inverseScales=new System.Collections.Generic.List<RectTransform>();
        private readonly System.Collections.Generic.List<RectTransform> inverseRotations=new System.Collections.Generic.List<RectTransform>();
        public bool IsExpanded { get; private set; }
        public string CurrentMapRoomId { get; private set; }
        public DungeonMapDefinition DungeonDefinition
        {
            get
            {
                if (dungeonDefinition == null && dungeonMapAsset != null)
                    dungeonDefinition = DungeonMapDefinition.Load(dungeonMapAsset);
                // Never apply Orgate coordinates to another dungeon.
                return dungeonDefinition != null && gameObject.scene.name == dungeonDefinition.id ? dungeonDefinition : null;
            }
        }
        public ToolPickup CarriedMapItem
        {
            get
            {
                if (toolHolder == null) toolHolder = GetComponent<PlayerToolHolder>();
                int slot = toolHolder != null ? toolHolder.FindSlotContainingTool(ToolType.Radar) : -1;
                return slot < 0 ? null : ToolPickup.FindById(toolHolder.GetPickupViewIdAtSlot(slot));
            }
        }
        public bool HasMapAccess => isActiveAndEnabled && !disconnected && IsLocalPlayer && CarriedMapItem != null && CarriedMapItem.IsTaken &&
            (GetComponent<PlayerHealth>() == null || !GetComponent<PlayerHealth>().IsDead);
        // Temporary local navigation knowledge, never stored in the Map's discovery data.
        public bool CanShowRadarBridges => HasMapAccess;
        private bool lastBridgeAccess;
        private int lastBridgeRevision = -1;
        private void RefreshBridgeGeometry()
        {
            bool access = CanShowRadarBridges;
            if (lastBridgeAccess == access && lastBridgeRevision == RadarOnlyBridge.Revision) return;
            lastBridgeAccess = access;
            lastBridgeRevision = RadarOnlyBridge.Revision;
            GeometryRevision++;
            if (smallGraphic != null) smallGraphic.SetVerticesDirty();
            if (expandedGraphic != null) expandedGraphic.SetVerticesDirty();
        }
        public bool IsRoomDiscovered(string id) => CarriedMapItem != null && DungeonDefinition != null &&
            CarriedMapItem.HasMapDiscovery(DungeonDefinition.id, id);
        public bool CanShowRoom(MapRoom room) => room != null && IsRoomDiscovered(room.id);
        private bool IsSecretHidden(MapRoom room) => room != null && room.secret && !IsRoomDiscovered(room.id);
        public bool CanShowConnection(MapConnection connection)=>
            !IsSecretHidden(DungeonDefinition.FindRoom(connection.from))&&!IsSecretHidden(DungeonDefinition.FindRoom(connection.to))&&
            (IsRoomDiscovered(DungeonMapDefinition.ConnectionId(connection))||(IsRoomDiscovered(connection.from)&&IsRoomDiscovered(connection.to)));
        public bool CanShowFloor(MapRoom room,MapShape floor)
        {
            if(!CanShowRoom(room))return false;
            Vector2 center=Vector2.zero;foreach(var p in floor.points)center+=p;center/=floor.points.Length;
            return !HiddenConnectionAt(new Vector3(center.x,floor.elevation,center.y));
        }

        public float MapDetectionRadius => CarriedMapItem != null ? CarriedMapItem.MapDetectionRadius : 0f;
        public bool IsWithinMapDetection(Vector3 worldPosition)
        {
            float dx=worldPosition.x-transform.position.x, dz=worldPosition.z-transform.position.z;
            float radius=MapDetectionRadius;
            return radius>0 && dx*dx+dz*dz<=radius*radius;
        }
        public Rect MapWorldBounds(bool expanded)
        {
            // Fit the complete detection disc into the short viewport dimension, with
            // padding for icon extents. The rectangular viewport keeps uniform XZ scale.
            float radius=expanded?MapDetectionRadius*1.08f:Mathf.Min(10f,MapDetectionRadius*.5f);
            radius=Mathf.Max(.5f,radius);
            var graphic=expanded?expandedGraphic:smallGraphic;
            Vector2 size=graphic!=null?graphic.rectTransform.rect.size:Vector2.one;
            float aspect=size.x>16&&size.y>16?(size.x-16)/(size.y-16):1f;
            Vector2 extent=aspect>=1?new Vector2(radius*aspect,radius):new Vector2(radius,radius/aspect);
            return new Rect(new Vector2(transform.position.x,transform.position.z)-extent,extent*2);
        }

        public bool ToggleExpandedMap()
        {
            if(IsExpanded){CloseExpandedMap();return true;}
            var router=GetComponent<GameplayInputRouter>();
            if(!HasMapAccess || DungeonDefinition==null || (router!=null&&!router.IsActionAvailable(GameplayAction.Radar)))return false;
            EnsureDungeonUI();
            if(expandedPanel==null)return false;
            GetComponent<PlayerBowCombat>()?.InterruptForAction();
            IsExpanded=true;
            mapCanvas.sortingOrder=Mathf.Max(mapCanvasSortingOrder,100);
            GetComponent<PlayerActionsBehaviour>()?.SetMovementLock(PlayerMovementLockReason.Map,true);
            RefreshDungeonMap();
            return true;
        }

        public void CloseExpandedMap()
        {
            IsExpanded=false;
            nextMapTick=0;
            if(mapCanvas!=null)mapCanvas.sortingOrder=mapCanvasSortingOrder;
            GetComponent<PlayerActionsBehaviour>()?.SetMovementLock(PlayerMovementLockReason.Map,false);
            if(expandedPanel!=null)expandedPanel.gameObject.SetActive(false);
            if(smallGraphic!=null && markerRoot!=null) ReparentMarkers(smallGraphic.rectTransform);
            if(mapRoot!=null)mapRoot.SetActive(HasMapAccess && DungeonDefinition!=null);
        }

        private void RefreshDungeonMap()
        {
            RefreshBridgeGeometry();
            mapVisible=HasMapAccess;
            if(!mapVisible)CloseExpandedMap();
            if(minimapCamera!=null)minimapCamera.enabled=false;
            if(mapRoot!=null)mapRoot.SetActive(mapVisible&&!IsExpanded);
            if(!mapVisible){SetMarkersVisible(false);return;}
            EnsureDungeonUI();
            if(expandedPanel==null)return;
            expandedPanel.gameObject.SetActive(IsExpanded);
            ReparentMarkers((IsExpanded?expandedGraphic:smallGraphic).rectTransform);
            LayoutDungeonUI();
            nextMarkerRefresh=0;
            nextMapTick=0;
            UpdateDungeonMap();
        }

        private void UpdateDungeonMap() { using (new Unity.Profiling.ProfilerMarker("UNOTH.Map.Update").Auto()) UpdateDungeonMapProfiled(); }
        private void UpdateDungeonMapProfiled()
        {
            RefreshBridgeGeometry();
            if(wasNetworkRoom&&!PhotonNetwork.InRoom){disconnected=true;CloseExpandedMap();if(mapRoot!=null)mapRoot.SetActive(false);mapVisible=false;return;}
            if(PhotonNetwork.InRoom)disconnected=false;
            wasNetworkRoom=PhotonNetwork.InRoom;
            if(!HasMapAccess){if(IsExpanded||mapVisible){CloseExpandedMap();mapVisible=false;if(mapRoot!=null)mapRoot.SetActive(false);SetMarkersVisible(false);}return;}
            if(smallGraphic==null || !mapVisible){RefreshDungeonMap();return;}
            var item=CarriedMapItem;
            if(item!=lastMapItem){lastMapItem=item;nextDiscoveryRequest=0;lastDiscoveryRevision=-1;}
            if(Time.unscaledTime<nextMapTick)return;
            nextMapTick=Time.unscaledTime+.05f;
            var room=DungeonDefinition.RoomAt(transform.position);
            CurrentMapRoomId=room!=null?room.id:null;
            if(requestedRoom!=CurrentMapRoomId){requestedRoom=CurrentMapRoomId;nextDiscoveryRequest=0;}
            if(room!=null&&!IsRoomDiscovered(room.id)&&Time.unscaledTime>=nextDiscoveryRequest){
                nextDiscoveryRequest=Time.unscaledTime+1;
                item.RequestMapDiscovery(toolHolder,room.id);
            }
            if(Time.unscaledTime>=nextConnectionRequest){
                nextConnectionRequest=Time.unscaledTime+1;
                var connection=DungeonDefinition.ConnectionAt(transform.position);
                if(connection!=null&&!IsRoomDiscovered(DungeonMapDefinition.ConnectionId(connection)))item.RequestMapDiscovery(toolHolder,DungeonMapDefinition.ConnectionId(connection));
            }
            var router=GetComponent<GameplayInputRouter>();
            string binding=router!=null?router.GetPrompt(GameplayAction.Radar):"T";
            if(binding!=lastMapBinding){lastMapBinding=binding;closeLabel.text=binding+" — CLOSE MAP";smallHint.text=binding+" — MAP";}
            if(roomLabel.text!=(room!=null?room.name: "PASSAGE"))roomLabel.text=room!=null?room.name:"PASSAGE";
            bool knowledgeChanged=lastDiscoveryRevision!=item.MapDiscoveryRevision||lastGeometryRoom!=CurrentMapRoomId;
            if(knowledgeChanged){GeometryRevision++;lastDiscoveryRevision=item.MapDiscoveryRevision;lastGeometryRoom=CurrentMapRoomId;smallGraphic.SetVerticesDirty();expandedGraphic.SetVerticesDirty();}
            // Reproject cached vertices on a move or configured range change, without
            // invalidating the discovered-world geometry or polygon triangulation.
            float radius=item.MapDetectionRadius;
            if((transform.position-lastSmallCenter).sqrMagnitude>.01f || radius!=lastViewRadius){
                lastSmallCenter=transform.position;lastViewRadius=radius;
                smallGraphic.SetVerticesDirty();expandedGraphic.SetVerticesDirty();
            }
            if(Time.unscaledTime>=nextMarkerRefresh){
                nextMarkerRefresh=Time.unscaledTime+Mathf.Max(.1f,markerRefreshInterval);
                RefreshWorldMarkers();
            }
            PositionDungeonMarkers();
        }
        private float nextMapTick;
        public int GeometryRevision { get; private set; }
        private int lastDiscoveryRevision=-1;
        private string lastGeometryRoom,lastMapBinding;
        private Vector3 lastSmallCenter;
        private float lastViewRadius=-1;

        public bool IsHiddenMapPosition(Vector3 position)
        {
            return HiddenConnectionAt(position)||IsSecretHidden(DungeonDefinition.RoomAt(position));
        }
        private bool HiddenConnectionAt(Vector3 position)
        {
            foreach(var connection in DungeonDefinition.connections)
            {
                if(!IsSecretHidden(DungeonDefinition.FindRoom(connection.from)) && !IsSecretHidden(DungeonDefinition.FindRoom(connection.to)))continue;
                var p=new Vector2(position.x,position.z);
                for(int i=1;i<connection.points.Length;i++){
                    Vector2 a=connection.points[i-1], segment=connection.points[i]-a;
                    float t=Mathf.Clamp01(Vector2.Dot(p-a,segment)/Mathf.Max(.001f,segment.sqrMagnitude));
                    if(Vector2.Distance(p,a+t*segment)<connection.width*.5f+1)return true;
                }
            }
            return false;
        }

        private System.Collections.Generic.IEnumerable<Unoth.DemoGameplay.Interactables.ChestInteractable> DungeonChests()=>DungeonMapSceneIndex.For(gameObject.scene).Chests;
        private bool CanShowMapMarker(Transform target, MarkerKind kind) =>
            IsEligibleMapMarker(target,kind) && (kind==MarkerKind.LocalPlayer || IsWithinMapDetection(target.position));

        // Registry membership is independent of range. Crossing the radius only hides
        // an existing Image; it never forgets identity or churns pooled marker objects.
        private bool IsEligibleMapMarker(Transform target, MarkerKind kind)
        {
            // Information overlay is independent of explored geometry, elevation and scans.
            if(target==null||target.gameObject.scene!=gameObject.scene)return false;
            if(kind==MarkerKind.Chest){var chest=target.GetComponent<Unoth.DemoGameplay.Interactables.ChestInteractable>();return chest!=null&&!chest.IsOpen;}
            if(!target.gameObject.activeInHierarchy)return false;
            if(kind==MarkerKind.Item)return target.GetComponent<ToolPickup>()?.IsAvailable==true;
            if(kind==MarkerKind.LocalPlayer||kind==MarkerKind.Teammate)return target.GetComponent<PlayerHealth>()?.IsDead!=true;
            if(kind==MarkerKind.Mechanism)return true;
            return target.GetComponent<Unoth.DemoGameplay.Enemies.EnemyAIController>()?.IsAlive==true;
        }

        private void PositionDungeonMarkers() { using (new Unity.Profiling.ProfilerMarker("UNOTH.Map.Positions").Auto()) PositionDungeonMarkersProfiled(); }
        private readonly System.Collections.Generic.List<Vector2> placedMarkers=new System.Collections.Generic.List<Vector2>();
        private readonly System.Collections.Generic.List<MarkerView> orderedMarkers=new System.Collections.Generic.List<MarkerView>();
        private static int MarkerPriority(MarkerKind kind)=>kind==MarkerKind.LocalPlayer?0:kind==MarkerKind.Teammate?1:kind==MarkerKind.Chest?2:kind==MarkerKind.Carrier||kind==MarkerKind.BossCarrier?3:kind==MarkerKind.Item?4:kind==MarkerKind.Boss?5:kind==MarkerKind.SpecialEnemy?6:kind==MarkerKind.Mechanism?8:7;
        private static int CompareMarkers(MarkerView a,MarkerView b){int p=MarkerPriority(a.Kind).CompareTo(MarkerPriority(b.Kind));return p!=0?p:a.Target.GetInstanceID().CompareTo(b.Target.GetInstanceID());}
        private void PositionDungeonMarkersProfiled()
        {
            var graphic=IsExpanded?expandedGraphic:smallGraphic;
            if(graphic==null)return;
            placedMarkers.Clear();
            foreach(var marker in orderedMarkers){
                bool visible=HasMapAccess&&marker.Target!=null&&CanShowMapMarker(marker.Target,marker.Kind);
                Vector2 projected=visible?graphic.Project(new Vector2(marker.Target.position.x,marker.Target.position.z)):Vector2.zero;
                visible &= graphic.rectTransform.rect.Contains(projected);
                if(marker.Image.enabled!=visible)marker.Image.enabled=visible;
                if(!visible){if(marker.Elevation!=null)marker.Elevation.enabled=false;continue;}
                Vector2 position=projected;
                float spacing=IsExpanded?18:12;
                // Stable priority order, bounded offsets; shared XZ at different heights stays distinguishable.
                for(int attempt=0;attempt<16;attempt++){
                    bool overlap=false;foreach(var other in placedMarkers)if((position-other).sqrMagnitude<spacing*spacing){overlap=true;break;}
                    if(!overlap)break;
                    float angle=attempt*Mathf.PI*.75f;float radius=spacing*(1+attempt/8);
                    position=projected+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                }
                var bounds=graphic.rectTransform.rect;position.x=Mathf.Clamp(position.x,bounds.xMin+10,bounds.xMax-10);position.y=Mathf.Clamp(position.y,bounds.yMin+10,bounds.yMax-10);
                placedMarkers.Add(position);
                marker.Rect.anchoredPosition=position;
                marker.Rect.sizeDelta=Vector2.one*(IsExpanded?(marker.Kind==MarkerKind.LocalPlayer?20:18):(marker.Kind==MarkerKind.LocalPlayer?16:14));
                bool player=marker.Kind==MarkerKind.LocalPlayer||marker.Kind==MarkerKind.Teammate;
                if(player){Vector3 facing=MarkerFacing(marker.Target);marker.Rect.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(facing.z,facing.x)*Mathf.Rad2Deg-90);}
                else marker.Rect.localRotation=Quaternion.identity;
                if(marker.Elevation!=null){float dy=marker.Target.position.y-transform.position.y;string hint=dy>1.25f?"↑":dy< -1.25f?"↓":"";
                    marker.Elevation.enabled=IsExpanded&&!player&&hint.Length>0;if(marker.Elevation.text!=hint)marker.Elevation.text=hint;}
            }
        }

        private void ReparentMarkers(RectTransform parent)
        {
            if(markerRoot.parent==parent)return;
            markerRoot.SetParent(parent,false);
            markerRoot.anchorMin=Vector2.zero;markerRoot.anchorMax=Vector2.one;
            markerRoot.offsetMin=markerRoot.offsetMax=Vector2.zero;
            markerRoot.localRotation=Quaternion.identity;markerRoot.localScale=Vector3.one;
        }

        private void EnsureDungeonUI()
        {
            if(smallGraphic!=null)return;
            EnsureMarkerOverlay();
            if(mapImage==null||markerRoot==null)return;
            Canvas canvas=mapRoot.GetComponentInParent<Canvas>();
            if(canvas==null)return;
            mapCanvas=canvas;mapCanvasSortingOrder=canvas.sortingOrder;
            // Cancel inherited scale AND rotation in reverse order. A single inverse
            // scale cannot cancel the shear caused by Naika's non-uniform ancestors.
            Transform projectionParent=canvas.transform;
            for(Transform ancestor=canvas.transform;ancestor!=null;ancestor=ancestor.parent){
                projectionAncestors.Add(ancestor);
                var inverseScale=MakeRect(projectionParent,"MapInverseScale");inverseScales.Add(inverseScale);
                var inverseRotation=MakeRect(inverseScale,"MapInverseRotation");inverseRotations.Add(inverseRotation);
                projectionParent=inverseRotation;
            }
            projectionRoot=(RectTransform)projectionParent;
            if(!healthSubscribed){mapHealth=GetComponent<PlayerHealth>();if(mapHealth!=null){mapHealth.Died+=CloseExpandedMap;healthSubscribed=true;}}
            mapImage.enabled=false;
            // Existing minimap used a tiny, tilted, inherited transform. Normalize only its UI root.
            var root=(RectTransform)mapRoot.transform;
            root.SetParent(projectionRoot,false);
            root.anchorMin=root.anchorMax=new Vector2(1,1);root.pivot=new Vector2(1,1);
            root.localScale=Vector3.one;root.localRotation=Quaternion.identity;
            root.sizeDelta=new Vector2(190,210);root.anchoredPosition=new Vector2(-24,-24);
            var border=mapRoot.GetComponent<Image>();if(border!=null){border.sprite=null;border.color=new Color(.09f,.10f,.10f,.96f);}
            var rect=mapImage.rectTransform;rect.localRotation=Quaternion.identity;rect.localScale=Vector3.one;
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=new Vector2(8,30);rect.offsetMax=new Vector2(-8,-8);
            smallGraphic=MakeGraphic(rect,"DungeonSmall",false);
            smallHint=MakeText(root,"MapHint",13,TextAnchor.MiddleCenter,new Color(.80f,.74f,.57f));
            Place(smallHint.rectTransform,new Vector2(0,0),new Vector2(1,0),new Vector2(0,0),new Vector2(0,28));

            expandedPanel=MakeRect(projectionRoot,"DungeonMapExpanded");
            expandedPanel.anchorMin=new Vector2(.12f,.12f);expandedPanel.anchorMax=new Vector2(.88f,.88f);
            expandedPanel.offsetMin=expandedPanel.offsetMax=Vector2.zero;
            var background=expandedPanel.gameObject.AddComponent<Image>();background.color=new Color(.055f,.065f,.065f,.98f);
            background.raycastTarget=true;
            var edge=expandedPanel.gameObject.AddComponent<Outline>();edge.effectColor=new Color(.66f,.55f,.32f);edge.effectDistance=new Vector2(2,-2);
            var title=MakeText(expandedPanel,"Title",25,TextAnchor.MiddleLeft,new Color(.87f,.79f,.59f));
            title.text=DungeonDefinition.title.ToUpperInvariant();
            Place(title.rectTransform,new Vector2(0,1),new Vector2(.5f,1),new Vector2(24,-52),new Vector2(0,-8));
            roomLabel=MakeText(expandedPanel,"Room",14,TextAnchor.MiddleRight,new Color(.63f,.78f,.72f));
            Place(roomLabel.rectTransform,new Vector2(.5f,1),Vector2.one,new Vector2(0,-52),new Vector2(-24,-8));
            var field=MakeRect(expandedPanel,"Floorplan");field.anchorMin=Vector2.zero;field.anchorMax=Vector2.one;
            field.offsetMin=new Vector2(24,76);field.offsetMax=new Vector2(-24,-60);
            expandedGraphic=MakeGraphic(field,"DungeonPlan",true);
            var legend=MakeText(expandedPanel,"Legend",13,TextAnchor.MiddleCenter,new Color(.75f,.72f,.63f));
            legend.text="<color=#50CDFF>▲ YOU</color>     <color=#41DC9B>● ALLY</color>     <color=#F55055>ENEMY</color>     <color=#F5BE41>CHEST</color>     <color=#50DFFF>ITEM</color>     <color=#C570FF>LOOT CARRIER</color>     <color=#C8B4FF>◇ MECHANISM</color>";
            Place(legend.rectTransform,Vector2.zero,new Vector2(1,0),new Vector2(20,38),new Vector2(-20,66));
            closeLabel=MakeText(expandedPanel,"Close",14,TextAnchor.MiddleCenter,new Color(.87f,.79f,.59f));
            Place(closeLabel.rectTransform,Vector2.zero,new Vector2(1,0),new Vector2(20,8),new Vector2(-20,36));
            expandedPanel.gameObject.SetActive(false);
            ReparentMarkers(smallGraphic.rectTransform);
            LayoutDungeonUI();
            Canvas.preWillRenderCanvases+=SyncDungeonCanvas;
        }

        private void SyncDungeonCanvas(){if(isActiveAndEnabled&&HasMapAccess&&expandedPanel!=null)LayoutDungeonUI();}

        private void LayoutDungeonUI() { using (new Unity.Profiling.ProfilerMarker("UNOTH.Map.Layout").Auto()) LayoutDungeonUIProfiled(); }
        private Matrix4x4 lastProjectionMatrix;
        private Vector3 lastCameraPosition;
        private Quaternion lastCameraRotation;
        private Vector2 lastScreenSize;
        private float lastCameraFov,lastPlaneDistance;
        private bool layoutInitialized;
        private void LayoutDungeonUIProfiled()
        {
            if(expandedPanel==null)return;
            var canvas=mapCanvas;
            for(int i=0;i<projectionAncestors.Count;i++){
                Vector3 s=projectionAncestors[i].localScale;
                inverseScales[i].localScale=new Vector3(Mathf.Abs(s.x)>.000001f?1/s.x:1,Mathf.Abs(s.y)>.000001f?1/s.y:1,Mathf.Abs(s.z)>.000001f?1/s.z:1);
                inverseRotations[i].localRotation=Quaternion.Inverse(projectionAncestors[i].localRotation);
            }
            var parent=projectionRoot;
            Camera uiCamera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            float width=uiCamera!=null?uiCamera.pixelWidth:Screen.width,height=uiCamera!=null?uiCamera.pixelHeight:Screen.height;
            Vector2 screenSize=new Vector2(width,height);Vector3 cameraPosition=uiCamera!=null?uiCamera.transform.position:Vector3.zero;
            Quaternion cameraRotation=uiCamera!=null?uiCamera.transform.rotation:Quaternion.identity;float fov=uiCamera!=null?uiCamera.fieldOfView:0;
            var matrix=parent.localToWorldMatrix;
            if(layoutInitialized&&lastScreenSize==screenSize&&lastProjectionMatrix==matrix&&lastCameraPosition==cameraPosition&&lastCameraRotation==cameraRotation&&lastCameraFov==fov&&lastPlaneDistance==canvas.planeDistance)return;
            layoutInitialized=true;lastScreenSize=screenSize;lastProjectionMatrix=matrix;lastCameraPosition=cameraPosition;lastCameraRotation=cameraRotation;lastCameraFov=fov;lastPlaneDistance=canvas.planeDistance;
            float scale=Mathf.Clamp(height/1080f,.65f,1.5f);
            expandedPanel.anchorMin=expandedPanel.anchorMax=new Vector2(.5f,.5f);
            expandedPanel.pivot=new Vector2(.5f,.5f);
            expandedPanel.sizeDelta=new Vector2(width*.76f/scale,height*.76f/scale);
            AlignMapRect(expandedPanel,parent,uiCamera,new Vector2(width*.5f,height*.5f),scale,canvas.planeDistance);
            var small=(RectTransform)mapRoot.transform;
            small.anchorMin=small.anchorMax=new Vector2(.5f,.5f);small.pivot=new Vector2(1,1);
            AlignMapRect(small,parent,uiCamera,new Vector2(width-24*scale,height-24*scale),scale,canvas.planeDistance);
        }

        private static void AlignMapRect(RectTransform rect,RectTransform parent,Camera camera,Vector2 screen,float scale,float depth)
        {
            Vector3 priorScale=rect.localScale;
            if(camera!=null){
                rect.rotation=camera.transform.rotation;
                rect.position=camera.ScreenToWorldPoint(new Vector3(screen.x,screen.y,Mathf.Max(depth,camera.nearClipPlane+.01f)));
            }else{
                rect.localRotation=Quaternion.identity;
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,screen,null,out Vector2 local))rect.anchoredPosition=local;
            }
            Vector2 origin=RectTransformUtility.WorldToScreenPoint(camera,rect.position);
            float x=Vector2.Distance(origin,RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(Vector3.right)));
            float y=Vector2.Distance(origin,RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(Vector3.up)));
            if(x>.0001f&&y>.0001f)rect.localScale=new Vector3(priorScale.x*scale/x,priorScale.y*scale/y,1);
        }

        private DungeonMapGraphic MakeGraphic(RectTransform parent,string label,bool expanded)
        {
            if(parent.GetComponent<RectMask2D>()==null)parent.gameObject.AddComponent<RectMask2D>();
            var rect=MakeRect(parent,label);rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            rect.gameObject.SetActive(false);
            rect.gameObject.AddComponent<RectMask2D>();
            var graphic=rect.gameObject.AddComponent<DungeonMapGraphic>();graphic.Owner=this;graphic.Expanded=expanded;graphic.raycastTarget=false;
            rect.gameObject.SetActive(true);
            return graphic;
        }
        private static RectTransform MakeRect(Transform parent,string label){var rect=new GameObject(label,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);rect.gameObject.layer=parent.gameObject.layer;return rect;}
        private static Text MakeText(Transform parent,string label,int size,TextAnchor alignment,Color color){var rect=MakeRect(parent,label);var text=rect.gameObject.AddComponent<Text>();text.font=Resources.GetBuiltinResource<Font>("Arial.ttf");text.fontSize=size;text.alignment=alignment;text.color=color;text.raycastTarget=false;return text;}
        private static void Place(RectTransform rect,Vector2 min,Vector2 max,Vector2 offsetMin,Vector2 offsetMax){rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=offsetMin;rect.offsetMax=offsetMax;}
    }
}
