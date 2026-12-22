using UnityEngine;

/// <summary>
/// Positions the player's minimap camera directly above the player and keeps
/// the map north-up. The map camera renders a cached, simplified floor mesh;
/// dynamic gameplay objects are drawn by PlayerMapDisplay as UI markers.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(400)]
public class Minimap : MonoBehaviour
{
    [SerializeField] public Transform _player;
    [Header("Top-down map camera")]
    [Min(4f)] [SerializeField] private float heightAbovePlayer = 18f;
    [Min(2f)] [SerializeField] private float orthographicSize = 5.38f;
    [Min(20f)] [SerializeField] private float farClipDistance = 80f;
    [SerializeField] private bool northUp = true;

    private Camera mapCamera;

    private void Awake()
    {
        mapCamera = GetComponent<Camera>();
    }

    private void LateUpdate()
    {
        if (_player == null)
            return;

        Vector3 position = _player.position;
        position.y += heightAbovePlayer;
        transform.position = position;
        if (transform.localScale != Vector3.one)
            transform.localScale = Vector3.one;

        if (northUp)
            transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        if (mapCamera == null)
            mapCamera = GetComponent<Camera>();

        if (mapCamera == null)
            return;

        mapCamera.orthographic = true;
        mapCamera.orthographicSize = orthographicSize;
        mapCamera.nearClipPlane = 0.1f;
        mapCamera.farClipPlane = farClipDistance;
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.backgroundColor = new Color(0.035f, 0.05f, 0.07f, 1f);

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer >= 0)
            mapCamera.cullingMask &= ~(1 << uiLayer);
    }
}
