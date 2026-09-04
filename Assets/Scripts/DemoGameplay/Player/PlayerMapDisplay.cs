using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerToolHolder))]
    public class PlayerMapDisplay : MonoBehaviourPun
    {
        [SerializeField] private PlayerToolHolder toolHolder;
        [SerializeField] private GameObject mapRoot;
        [SerializeField] private Camera minimapCamera;
        [SerializeField] private bool disableCameraWhenMapHidden = true;

        private bool isSubscribed;

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            if (toolHolder == null)
                toolHolder = GetComponent<PlayerToolHolder>();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void Start()
        {
            RefreshDisplay();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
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
            bool shouldShowMap =
                IsLocalPlayer &&
                toolHolder != null &&
                toolHolder.HasToolType(ToolType.Radar);

            if (mapRoot != null && mapRoot.activeSelf != shouldShowMap)
                mapRoot.SetActive(shouldShowMap);

            if (
                disableCameraWhenMapHidden &&
                minimapCamera != null &&
                minimapCamera.enabled != shouldShowMap
            )
            {
                minimapCamera.enabled = shouldShowMap;
            }
        }
    }
}
