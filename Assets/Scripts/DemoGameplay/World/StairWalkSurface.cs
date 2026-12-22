using UnityEngine;

namespace Unoth.DemoGameplay.World
{
    /// <summary>Marks an authored stair collision ramp. Visual geometry is independent.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MeshCollider))]
    public sealed class StairWalkSurface : MonoBehaviour
    {
    }
}
