using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Interactables;
using Unoth.DemoGameplay.Core;
using Behaviors;

namespace Unoth.DemoGameplay.Player
{
    public class PlayerInteractor : MonoBehaviourPun
    {
        [Header("Interaction")]
        [SerializeField] private float interactionRadius = 1.5f;
        [SerializeField] private LayerMask interactableLayer;

        private PlayerToolHolder toolHolder;
        private GameplayInputRouter inputRouter;
        private PlayerActionsBehaviour movement;
        private readonly Collider[] candidates = new Collider[64];
        private IInteractable previousLampTarget, previousGenericTarget;

        public bool GloveHeld { get; private set; }
        private enum Context { None, Grip, World }
        private Context Resolve(GameplayAction action, out IInteractable target)
        {
            target = null;
            if (toolHolder == null || (inputRouter != null && !inputRouter.IsActionAvailable(action))) return Context.None;
            if (action == GameplayAction.Glove)
            {
                // The one-time elevator lever wins E over an adjacent pushable cube.
                // Ordinary cube grip remains unchanged everywhere else.
                if (FindClosestInteractable(GameplayAction.Interact) is DungeonElevatorLever)
                    return Context.None;
                return toolHolder.HasToolType(ToolType.Glove) && movement != null && movement.HasGripOpportunity
                    ? Context.Grip : Context.None;
            }
            if (movement != null && (movement.IsMovementLocked || movement.IsActionRecovering)) return Context.None;
            if (movement != null && movement.IsGripping) return Context.None;
            if (action != GameplayAction.Lamp && action != GameplayAction.Interact) return Context.None;
            if (action == GameplayAction.Lamp && !toolHolder.HasToolType(ToolType.Lamp)) return Context.None;
            // Normally E grips a valid cube first. The dungeon lever deliberately
            // takes priority so a single E press never both grips and activates it.
            if (action == GameplayAction.Interact && movement != null && movement.HasGripOpportunity)
            {
                IInteractable nearby = FindClosestInteractable(action);
                if (!(nearby is DungeonElevatorLever)) return Context.None;
                target = nearby;
                return Context.World;
            }
            target = FindClosestInteractable(action);
            return target != null ? Context.World : Context.None;
        }

        public bool IsItemInteractionAvailable(ToolType item)
        {
            if (toolHolder == null || !toolHolder.HasToolType(item)) return false;
            Context context = Resolve(InventoryItemCatalog.Get(item).GameplayAction, out IInteractable target);
            if (item == ToolType.Glove) return context == Context.Grip;
            return item == ToolType.Lamp && context == Context.World && target is TorchInteractable;
        }

        public bool TryGetWorldPrompt(out Component target, out GameplayAction action)
        {
            target = null; action = GameplayAction.None;
            if (movement != null && movement.IsGripping) return false;
            if (Resolve(GameplayAction.Glove, out _) == Context.Grip)
            { target = movement.GripTarget; action = GameplayAction.Glove; }
            else if (Resolve(GameplayAction.Lamp, out IInteractable lamp) == Context.World)
            { target = lamp as Component; action = GameplayAction.Lamp; }
            else if (Resolve(GameplayAction.Interact, out IInteractable generic) == Context.World)
            { target = generic as Component; action = GameplayAction.Interact; }
            return target != null;
        }

        private void Awake()
        {
            toolHolder = GetComponent<PlayerToolHolder>();
            inputRouter = GetComponent<GameplayInputRouter>();
            movement = GetComponent<PlayerActionsBehaviour>();
        }

        private void Update()
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine)
                return;

            if (inputRouter == null) inputRouter = GetComponent<GameplayInputRouter>();
            if (inputRouter == null) { UpdateGloveHold(false); return; }
            UpdateGloveHold(inputRouter.IsHeld(GameplayAction.Glove));
            if (inputRouter.TryConsumePress(GameplayAction.Lamp)) TryInteract(GameplayAction.Lamp);
            if (inputRouter.TryConsumePress(GameplayAction.Interact)) TryInteract();
        }

        // The sole held-state entry point. Gameplay and tests use the same
        // eligibility; neither a fresh E press nor generic interaction toggles grip.
        public void UpdateGloveHold(bool held)
        {
            GloveHeld = held && (!PhotonNetwork.InRoom || photonView.IsMine) &&
                Resolve(GameplayAction.Glove, out _) == Context.Grip;
            if (movement == null) return;
            if (!GloveHeld) { if (movement.IsGripping) movement.ReleaseGrip(); }
            else if (!movement.IsGripping)
            {
                if (inputRouter != null && !inputRouter.TryPrepareAction(GameplayAction.Glove)) return;
                var presentation = GetComponent<PlayerActionPresentation>();
                if (presentation != null && presentation.IsUsingLamp) presentation.Cancel();
                movement.TryBeginGrip();
            }
        }

        private void OnDisable() => UpdateGloveHold(false);

        public bool TryInteract(GameplayAction action = GameplayAction.Interact)
        {
            if (PhotonNetwork.InRoom && !photonView.IsMine) return false;
            if (action == GameplayAction.Lamp)
            {
                if (toolHolder == null || !toolHolder.HasToolType(ToolType.Lamp) ||
                    inputRouter == null || !inputRouter.IsActionAvailable(action)) return false;
                var presentation = GetComponent<PlayerActionPresentation>();
                if (presentation == null || presentation.BlocksNewActions ||
                    (movement != null && (movement.IsGripping || movement.IsMovementLocked))) return false;
                if (!inputRouter.TryPrepareAction(action)) return false;
                // Resolve before the gesture starts its short action lock.
                Resolve(action, out IInteractable torch);
                Vector3 facing = movement != null ? movement.LastFacingWorldDirection : Vector3.back;
                if (torch is Component lampTarget) facing = lampTarget.transform.position - transform.position;
                torch?.Interact(toolHolder);
                presentation.PlayLocalLampUse(facing);
                return true;
            }
            switch (Resolve(action, out IInteractable target))
            {
                case Context.World: target.Interact(toolHolder); return true;
                default: return false;
            }
        }

        // Used by the Master to validate the same target, without applying the
        // local-input ownership gate to a remote player's replicated inventory.
        public bool IsCurrentWorldTarget(IInteractable target) =>
            movement != null && !movement.IsGripping && !movement.IsMovementLocked &&
            (!movement.IsActionRecovering || (GetComponent<PlayerActionPresentation>() != null && GetComponent<PlayerActionPresentation>().IsUsingLamp)) &&
            FindClosestInteractable(GameplayAction.Lamp) == target;

        // Used by the MasterClient to validate a remote E interaction. Unlike the
        // Lamp-specific checker above, this queries ordinary world interactables.
        public bool IsCurrentGenericTarget(IInteractable target) =>
            movement != null && !movement.IsGripping && !movement.IsMovementLocked &&
            !movement.IsActionRecovering &&
            FindClosestInteractable(GameplayAction.Interact) == target;

        private IInteractable FindClosestInteractable(GameplayAction action)
        {
            Vector3 origin = movement != null && movement.Body != null ? movement.Body.position : transform.position;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                interactionRadius,
                candidates,
                interactableLayer,
                QueryTriggerInteraction.Collide
            );

            IInteractable closestInteractable = null;
            IInteractable previous = action == GameplayAction.Lamp ? previousLampTarget : previousGenericTarget;
            IInteractable eligiblePrevious = null;
            float closestDistance = float.MaxValue;
            float previousDistance = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider hit = candidates[i];
                IInteractable interactable = hit.GetComponent<IInteractable>();
                if (interactable == null)
                    interactable = hit.GetComponentInParent<IInteractable>();

                if (interactable == null)
                    continue;

                if ((action == GameplayAction.Lamp) != (interactable is TorchInteractable)) continue;

                if (!interactable.CanInteract(toolHolder))
                    continue;

                float distance = Vector3.Distance(origin, hit.ClosestPoint(origin));
                if (interactable == previous && distance < previousDistance)
                { eligiblePrevious = interactable; previousDistance = distance; }

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestInteractable = interactable;
                }
            }

            // Small in-range hysteresis prevents toggling between adjacent
            // colliders, without extending range or preserving invalid targets.
            IInteractable chosen = eligiblePrevious != null && previousDistance <= closestDistance + .12f ? eligiblePrevious : closestInteractable;
            if (action == GameplayAction.Lamp) previousLampTarget = chosen;
            else previousGenericTarget = chosen;
            return chosen;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactionRadius);
        }
    }
}
