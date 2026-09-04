using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Player
{
    public class PlayerInteractor : MonoBehaviourPun
    {
        [Header("Interaction")]
        [SerializeField] private KeyCode interactKey = KeyCode.E;
        [SerializeField] private float interactionRadius = 1.5f;
        [SerializeField] private LayerMask interactableLayer;

        private PlayerToolHolder toolHolder;
        private GameplayInputRouter inputRouter;

        private void Awake()
        {
            toolHolder = GetComponent<PlayerToolHolder>();
            inputRouter = GetComponent<GameplayInputRouter>();
        }

        private void Update()
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine)
                return;

            bool pressed = inputRouter != null
                ? inputRouter.WasPressed(GameplayAction.Interact)
                : Input.GetKeyDown(interactKey);

            if (pressed)
            {
                TryInteract();
            }
        }

        private void TryInteract()
        {
            Collider[] hits = Physics.OverlapSphere(
                transform.position,
                interactionRadius,
                interactableLayer
            );

            IInteractable closestInteractable = null;
            float closestDistance = float.MaxValue;

            foreach (Collider hit in hits)
            {
                IInteractable interactable = hit.GetComponent<IInteractable>();
                if (interactable == null)
                    interactable = hit.GetComponentInParent<IInteractable>();

                if (interactable == null)
                    continue;

                if (!interactable.CanInteract(toolHolder))
                    continue;

                float distance = Vector3.Distance(transform.position, hit.transform.position);

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestInteractable = interactable;
                }
            }

            if (closestInteractable != null)
            {
                closestInteractable.Interact(toolHolder);
            }
            else
            {
                Debug.Log("No valid interactable nearby.");
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactionRadius);
        }
    }
}
