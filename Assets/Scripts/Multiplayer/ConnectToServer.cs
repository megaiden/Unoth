using Photon.Pun;
using Photon.Realtime;
using UnityEngine.SceneManagement;

namespace Multiplayer
{
    public class ConnectToServer : MonoBehaviourPunCallbacks
    {
        private void Start()
        {
            PhotonNetwork.AutomaticallySyncScene = true;

            // Good starting values for a small four-player action game.
            PhotonNetwork.SendRate = 30;
            PhotonNetwork.SerializationRate = 20;

            if (!PhotonNetwork.IsConnected)
                PhotonNetwork.ConnectUsingSettings();
        }

        public override void OnConnectedToMaster()
        {
            if (!PhotonNetwork.InLobby)
                PhotonNetwork.JoinLobby();
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            if (cause != DisconnectCause.DisconnectByClientLogic)
                PhotonNetwork.Reconnect();
        }

        public override void OnJoinedLobby()
        {
            SceneManager.LoadScene("Lobby");
        }
    }
}
