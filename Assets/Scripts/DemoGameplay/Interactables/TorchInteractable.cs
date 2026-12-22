using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Player;
using Unoth.DemoGameplay.World;

namespace Unoth.DemoGameplay.Interactables
{
    public class TorchInteractable : MonoBehaviourPun, IInteractable
    {
        [Header("Torch State")]
        [SerializeField] private bool isLit;

        [Header("Visuals")]
        [SerializeField] private GameObject fireVisual;
        [SerializeField] private Light torchLight;
        [SerializeField] private FireLightSource fireLightSource;

        [Header("Puzzle")]
        [SerializeField] private TorchPuzzleController puzzleController;

        public bool IsLit => isLit;

        private void Awake()
        {
            if (fireLightSource == null)
                fireLightSource = GetComponent<FireLightSource>();
            if (fireLightSource == null)
                fireLightSource = gameObject.AddComponent<FireLightSource>();
            fireLightSource.Configure(4.5f, 360f);
        }

        private void Start()
        {
            UpdateVisuals();
        }

        public bool CanInteract(PlayerToolHolder playerToolHolder)
        {
            if (playerToolHolder == null)
                return false;

            if (isLit)
                return false;

            var statuses = playerToolHolder.GetComponent<PlayerStatusController>();
            var health = playerToolHolder.GetComponent<PlayerHealth>();
            return playerToolHolder.HasToolType(ToolType.Lamp) &&
                (statuses == null || !statuses.BlocksActions) && (health == null || !health.IsDead);
        }

        public void Interact(PlayerToolHolder playerToolHolder)
        {
            if (!CanInteract(playerToolHolder))
                return;

            if (!PhotonNetwork.InRoom)
            {
                ApplyLitState();
            }
            else if (playerToolHolder.photonView.IsMine)
                photonView.RPC(nameof(RPC_RequestLight), RpcTarget.MasterClient, playerToolHolder.photonView.ViewID);
        }

        [PunRPC]
        private void RPC_RequestLight(int playerId, PhotonMessageInfo info)
        {
            if (!PhotonNetwork.IsMasterClient || isLit) return;
            PhotonView view = PhotonView.Find(playerId);
            if (view == null || view.Owner != info.Sender) return;
            var holder = view.GetComponent<PlayerToolHolder>();
            var interactor = view.GetComponent<PlayerInteractor>();
            if (!CanInteract(holder) || interactor == null || !interactor.IsCurrentWorldTarget(this)) return;
            photonView.RPC(nameof(RPC_LightTorch), RpcTarget.AllBuffered);
            // Free owner gesture is independent of once-only master ignition.
        }

        [PunRPC]
        private void RPC_LightTorch(PhotonMessageInfo info)
        {
            if (info.Sender != PhotonNetwork.MasterClient) return;
            ApplyLitState();
        }

        private void ApplyLitState()
        {
            if (isLit)
                return;

            isLit = true;
            UpdateVisuals();

            if (puzzleController != null)
                puzzleController.CheckPuzzleState();
        }

        private void UpdateVisuals()
        {
            if (fireVisual != null)
                fireVisual.SetActive(isLit);

            if (torchLight != null)
                torchLight.enabled = isLit;
            if (fireLightSource != null)
                fireLightSource.SetGameplayActive(isLit);
        }
    }
}
