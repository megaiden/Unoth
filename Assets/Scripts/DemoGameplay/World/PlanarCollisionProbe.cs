using UnityEngine;

namespace Unoth.DemoGameplay.World
{
    /// <summary>Reusable, allocation-free sweeps for coupled XZ movement.</summary>
    public sealed class PlanarCollisionProbe
    {
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] overlaps = new Collider[64];

        public bool CanMove(Collider shape, Vector3 delta, Transform ignoreA,
            Transform ignoreB, int mask = Physics.AllLayers, float skin = 0.02f)
        {
            if (shape == null || !shape.enabled) return false;
            float distance = delta.magnitude;
            if (distance < 0.00001f) return true;
            Vector3 direction = delta / distance;
            GetPhysicsPose(shape, out Vector3 position, out Quaternion rotation);
            int count;
            BoxCollider box = shape as BoxCollider;
            CapsuleCollider capsule = shape as CapsuleCollider;
            if (box != null)
            {
                Vector3 size = Vector3.Scale(box.size * 0.5f, Abs(box.transform.lossyScale));
                size = Vector3.Max(Vector3.one * 0.01f, size - Vector3.one * 0.01f);
                count = Physics.BoxCastNonAlloc(position + rotation * Vector3.Scale(box.center, box.transform.lossyScale), size,
                    direction, hits, rotation, distance + skin, mask, QueryTriggerInteraction.Ignore);
            }
            else if (capsule != null)
            {
                Vector3 scale = Abs(capsule.transform.lossyScale);
                int axis = capsule.direction;
                Vector3 localAxis = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
                float radialScale = axis == 0 ? Mathf.Max(scale.y, scale.z) :
                    axis == 1 ? Mathf.Max(scale.x, scale.z) : Mathf.Max(scale.x, scale.y);
                float radius = capsule.radius * radialScale;
                float halfLine = Mathf.Max(0f, capsule.height * scale[axis] * 0.5f - radius);
                Vector3 center = position + rotation * Vector3.Scale(capsule.center, capsule.transform.lossyScale);
                Vector3 offset = rotation * localAxis * halfLine;
                count = Physics.CapsuleCastNonAlloc(center - offset, center + offset,
                    Mathf.Max(0.01f, radius - 0.01f), direction, hits, distance + skin,
                    mask, QueryTriggerInteraction.Ignore);
            }
            else
            {
                count = Physics.BoxCastNonAlloc(shape.bounds.center,
                    Vector3.Max(Vector3.one * 0.01f, shape.bounds.extents - Vector3.one * 0.01f),
                    direction, hits, Quaternion.identity, distance + skin, mask, QueryTriggerInteraction.Ignore);
            }
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                if (Ignore(hits[i].collider, shape, ignoreA, ignoreB)) continue;
                GetPhysicsPose(hits[i].collider, out Vector3 hitPosition, out Quaternion hitRotation);
                // PhysX gives an artificial -direction normal for an initial
                // overlap. Resolve the REAL contact instead (not a floor-wall).
                if (hits[i].distance <= 0.0001f &&
                    Physics.ComputePenetration(shape, position, rotation,
                        hits[i].collider, hitPosition, hitRotation,
                        out Vector3 initialEscape, out float initialDepth))
                {
                    if (initialEscape.y > 0.65f || Vector3.Dot(initialEscape, direction) >= -0.001f)
                        continue;
                    return false;
                }
                if (hits[i].normal.y > 0.65f) continue; // walkable support, not a wall
                // Casts starting at a touching surface can report distance zero
                // while moving away. Penetration at the destination is checked below.
                if (hits[i].distance > 0.0001f || Vector3.Dot(hits[i].normal, direction) < -0.05f)
                    return false;
            }
            Bounds bounds = PhysicsBounds(shape);
            count = Physics.OverlapBoxNonAlloc(bounds.center + delta,
                bounds.extents, overlaps, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider other = overlaps[i];
                if (Ignore(other, shape, ignoreA, ignoreB)) continue;
                GetPhysicsPose(other, out Vector3 otherPosition, out Quaternion otherRotation);
                if (Physics.ComputePenetration(shape, position + delta, rotation,
                    other, otherPosition, otherRotation, out Vector3 escape, out float depth) &&
                    depth > 0.005f && escape.y < 0.65f)
                {
                    // Permit escaping/sliding along an existing contact, never
                    // increasing penetration. This also handles tiled floors.
                    bool existing = Physics.ComputePenetration(shape, position, rotation,
                        other, otherPosition, otherRotation, out Vector3 oldEscape, out float oldDepth);
                    if (!existing || depth > oldDepth + 0.0001f || Vector3.Dot(oldEscape, direction) < -0.001f)
                        return false;
                }
            }
            return true;
        }

        // Interpolated transforms are render poses, one physics tick behind.
        // Never mix their origins with current Collider.bounds/Rigidbody steps.
        public static void GetPhysicsPose(Collider shape, out Vector3 position, out Quaternion rotation)
        {
            Transform t = shape.transform;
            Rigidbody body = shape.attachedRigidbody;
            if (body == null) { position = t.position; rotation = t.rotation; return; }
            Quaternion correction = body.rotation * Quaternion.Inverse(body.transform.rotation);
            position = body.position + correction * (t.position - body.transform.position);
            rotation = correction * t.rotation;
        }

        public static Vector3 ClosestPoint(Collider shape, Vector3 point)
        {
            GetPhysicsPose(shape, out Vector3 position, out Quaternion rotation);
            return Physics.ClosestPoint(point, shape, position, rotation);
        }

        public static Bounds PhysicsBounds(Collider shape)
        {
            GetPhysicsPose(shape, out Vector3 position, out Quaternion rotation);
            Vector3 scale = Abs(shape.transform.lossyScale);
            if (shape is BoxCollider box)
            {
                Vector3 half = Vector3.Scale(box.size * .5f, scale);
                Vector3 extent = Abs(rotation * Vector3.right) * half.x +
                    Abs(rotation * Vector3.up) * half.y + Abs(rotation * Vector3.forward) * half.z;
                return new Bounds(position + rotation * Vector3.Scale(box.center, shape.transform.lossyScale), extent * 2f);
            }
            if (shape is CapsuleCollider capsule)
            {
                int axis = capsule.direction;
                float radius = capsule.radius * (axis == 0 ? Mathf.Max(scale.y, scale.z) :
                    axis == 1 ? Mathf.Max(scale.x, scale.z) : Mathf.Max(scale.x, scale.y));
                Vector3 line = (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward) *
                    Mathf.Max(0f, capsule.height * scale[axis] * .5f - radius);
                return new Bounds(position + rotation * Vector3.Scale(capsule.center, shape.transform.lossyScale),
                    (Abs(rotation * line) + Vector3.one * radius) * 2f);
            }
            Bounds bounds = shape.bounds;
            bounds.center += position - shape.transform.position;
            return bounds;
        }

        private static bool Ignore(Collider other, Collider shape, Transform a, Transform b)
        {
            return other == null || other == shape || other.isTrigger ||
                Physics.GetIgnoreLayerCollision(shape.gameObject.layer, other.gameObject.layer) ||
                Physics.GetIgnoreCollision(shape, other) ||
                (a != null && other.transform.IsChildOf(a)) ||
                (b != null && other.transform.IsChildOf(b));
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
