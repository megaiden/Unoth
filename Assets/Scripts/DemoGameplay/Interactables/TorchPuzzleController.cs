using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Dungeon;

namespace Unoth.DemoGameplay.Interactables
{
    public class TorchPuzzleController : MonoBehaviour
    {
        [Header("Torches")]
        [SerializeField] private TorchInteractable[] torches;

        [Header("Result")]
        [SerializeField] private DoorController doorToOpen;

        private bool completed;

        public void CheckPuzzleState()
        {
            if (completed)
                return;

            if (torches == null || torches.Length == 0)
            {
                Debug.LogError(
                    "TorchPuzzleController: No torches assigned."
                );

                return;
            }

            int litCount = 0;

            foreach (TorchInteractable torch in torches)
            {
                if (torch != null && torch.IsLit)
                    litCount++;
            }

            Debug.Log(
                $"Torch puzzle progress: {litCount}/{torches.Length}"
            );

            if (litCount < torches.Length)
                return;

            // Online: only the MasterClient sends the door RPC.
            // Offline/local: continue normally.
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            completed = true;

            Debug.Log("Torch puzzle completed.");

            if (doorToOpen == null)
            {
                Debug.LogError(
                    "TorchPuzzleController: Door To Open is missing."
                );

                return;
            }

            doorToOpen.OpenDoor();
        }
    }
}