using System.Collections;
using Photon.Pun;
using UnityEngine;
using Random = UnityEngine.Random;

public class SpawnPlayersManager : MonoBehaviourPunCallbacks
{
    [SerializeField] private float minX;
    [SerializeField] private float maxX;
    [SerializeField] private float minZ;
    [SerializeField] private float maxZ;

    [SerializeField]
    private SkinsCharacterScriptableObject
        _skinsCharacterScriptableObject;

    private IEnumerator Start()
    {
        yield return new WaitUntil(
            () => PhotonNetwork.InRoom
        );

        Vector3 spawnPosition = new Vector3(
            Random.Range(minX, maxX),
            1f,
            Random.Range(minZ, maxZ)
        );

        Quaternion spawnRotation =
            Quaternion.Euler(60f, 0f, 0f);

        GameObject selectedPrefab =
            _skinsCharacterScriptableObject.playerToload[
                _skinsCharacterScriptableObject.selectedPlayer
            ];

        PhotonNetwork.Instantiate(
            selectedPrefab.name,
            spawnPosition,
            spawnRotation
        );
    }
}