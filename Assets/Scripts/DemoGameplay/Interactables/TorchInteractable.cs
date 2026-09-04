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

            return playerToolHolder.HasToolType(ToolType.Lamp);
        }

        public void Interact(PlayerToolHolder playerToolHolder)
        {
            if (!CanInteract(playerToolHolder))
                return;

            photonView.RPC(nameof(RPC_LightTorch), RpcTarget.AllBuffered);
        }

        [PunRPC]
        private void RPC_LightTorch()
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
