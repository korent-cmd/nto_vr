using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public abstract class BoxZone : PhysicalObject
{
    private BoxCollider box;

    public virtual bool Blocks => false;
    public virtual float Absorption => 0f;
    public virtual float Drag => 0f;

    protected virtual void Awake()
    {
        box = GetComponent<BoxCollider>();
    }

    protected bool Inside(Vector3 point)
    {
        Vector3 local = transform.InverseTransformPoint(point) - box.center;
        Vector3 half = box.size * 0.5f;
        return Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y &&
               Mathf.Abs(local.z) < half.z;
    }

    internal readonly struct Geometry
    {
        private readonly Matrix4x4 worldToLocal;
        private readonly Vector3 center;
        private readonly Vector3 halfSize;
        private readonly Vector3 minimum;
        private readonly Vector3 maximum;

        public Geometry(Matrix4x4 worldToLocal, Vector3 center, Vector3 size, Bounds worldBounds)
        {
            this.worldToLocal = worldToLocal;
            this.center = center;
            halfSize = size * 0.5f;
            Vector3 margin = Vector3.one * 0.0001f;
            minimum = worldBounds.min - margin;
            maximum = worldBounds.max + margin;
        }

        public bool Intersect(Vector3 position, Vector3 direction, float distance, out float entry, out float exit)
        {
            entry = 0f;
            exit = distance;
            Vector3 end = position + direction * distance;
            if (distance <= 0f ||
                (position.x < minimum.x && end.x < minimum.x) || (position.x > maximum.x && end.x > maximum.x) ||
                (position.y < minimum.y && end.y < minimum.y) || (position.y > maximum.y && end.y > maximum.y) ||
                (position.z < minimum.z && end.z < minimum.z) || (position.z > maximum.z && end.z > maximum.z))
                return false;

            Vector3 localPosition = worldToLocal.MultiplyPoint3x4(position) - center;
            Vector3 localDirection = worldToLocal.MultiplyVector(direction);
            for (int i = 0; i < 3; i++)
            {
                if (localDirection[i] == 0f)
                {
                    if (Mathf.Abs(localPosition[i]) >= halfSize[i])
                        return false;
                    continue;
                }

                float first = (-halfSize[i] - localPosition[i]) / localDirection[i];
                float second = (halfSize[i] - localPosition[i]) / localDirection[i];
                entry = Mathf.Max(entry, Mathf.Min(first, second));
                exit = Mathf.Min(exit, Mathf.Max(first, second));
                if (entry >= exit)
                    return false;
            }

            return true;
        }
    }

    internal bool TryGetGeometry(out Geometry geometry)
    {
        geometry = default;
        if (!box || !box.enabled)
            return false;

        var matrix = transform.localToWorldMatrix;
        var half = box.size * .5f;
        var center = box.center;
        var extents = new Vector3(
            Mathf.Abs(matrix.m00)*half.x + Mathf.Abs(matrix.m01)*half.y + Mathf.Abs(matrix.m02)*half.z,
            Mathf.Abs(matrix.m10)*half.x + Mathf.Abs(matrix.m11)*half.y + Mathf.Abs(matrix.m12)*half.z,
            Mathf.Abs(matrix.m20)*half.x + Mathf.Abs(matrix.m21)*half.y + Mathf.Abs(matrix.m22)*half.z);
        var worldBounds = new Bounds(matrix.MultiplyPoint3x4(center), extents * 2f);
        geometry = new Geometry(transform.worldToLocalMatrix, center, half * 2f, worldBounds);
        return true;
    }

    public bool GetIntersection(
        Vector3 position, Vector3 direction, float distance, out float entry, out float exit)
    {
        entry = 0f;
        exit = distance;
        return TryGetGeometry(out var geometry) && geometry.Intersect(position, direction, distance, out entry, out exit);
    }
}