using UnityEngine;

public abstract class SphereZone : PhysicalObject
{
    [SerializeField, Min(0.01f)] protected float radius = 0.5f;
    public float Radius => radius;

    public void SetRadius(float value)
    {
        radius = Mathf.Max(0.01f, value);
    }

    protected bool Contains(Vector3 point)
    {
        return (point - transform.position).sqrMagnitude <= radius * radius;
    }

    protected bool Enters(Vector3 start, Vector3 end) => Enters(start, end, transform.position, radius * radius);

    internal static bool Enters(Vector3 start, Vector3 end, Vector3 center, float radiusSquared)
    {
        Vector3 origin = center - start;
        if (origin.sqrMagnitude <= radiusSquared)
            return false;

        Vector3 segment = end - start;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared == 0f)
            return false;

        float t = Mathf.Clamp01(Vector3.Dot(origin, segment) / lengthSquared);
        return (origin - segment * t).sqrMagnitude <= radiusSquared;
    }
    protected virtual void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
