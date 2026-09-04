using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Interactables
{
    public interface IInteractable
    {
        bool CanInteract(PlayerToolHolder playerToolHolder);
        void Interact(PlayerToolHolder playerToolHolder);
    }
}