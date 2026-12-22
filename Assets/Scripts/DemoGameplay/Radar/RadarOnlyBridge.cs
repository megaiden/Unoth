using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unoth.DemoGameplay.Radar
{
    /// <summary>Always invisible solid geometry. Only the existing local map draws its footprint.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class RadarOnlyBridge : MonoBehaviour
    {
        [Serializable]
        public sealed class BlockFootprint
        {
            public MeshCollider source;
            // Upward support triangles projected onto XZ; consecutive triples form triangles.
            public Vector2[] points;
        }

        [Tooltip("Always hidden in Play Mode. Colliders, materials and layers remain unchanged.")]
        [SerializeField] private MeshRenderer[] bridgeRenderers = new MeshRenderer[0];
        [Tooltip("Baked from actual MeshCollider support triangles. Rebuild after editing bridge geometry.")]
        [SerializeField] private BlockFootprint[] mapFootprints = new BlockFootprint[0];
        private static readonly HashSet<MeshRenderer> Sections = new HashSet<MeshRenderer>();
        private static readonly List<RadarOnlyBridge> Bridges = new List<RadarOnlyBridge>();
        public static IReadOnlyList<RadarOnlyBridge> ActiveBridges => Bridges;
        public static int Revision { get; private set; }
        public IReadOnlyList<BlockFootprint> MapFootprints => mapFootprints;
        public static bool IsBridgeRenderer(MeshRenderer renderer) => Sections.Contains(renderer);

        private void Awake()
        {
            foreach (MeshRenderer section in bridgeRenderers)
                if (section != null) Sections.Add(section);
            HideWorldRenderers();
        }
        private void OnEnable() { if (!Bridges.Contains(this)) { Bridges.Add(this); Revision++; } }
        // Fail closed even if another presentation script tries to enable a section.
        private void LateUpdate() => HideWorldRenderers();
        private void HideWorldRenderers()
        {
            foreach (MeshRenderer section in bridgeRenderers)
                if (section != null && section.enabled) section.enabled = false;
        }
        private void OnDisable()
        {
            HideWorldRenderers();
            if (Bridges.Remove(this)) Revision++;
        }
        private void OnDestroy()
        {
            foreach (MeshRenderer section in bridgeRenderers) Sections.Remove(section);
        }
    }
}
