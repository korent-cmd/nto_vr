using UnityEngine;

public class Mirror : PhysicalObject
{
    public static Vector3 ReflectHit(Vector3 velocity, RaycastHit hit)
    {
        Mirror mirror = hit.collider.GetComponentInParent<Mirror>();
        if (mirror && mirror.isActiveAndEnabled)
            return mirror.Reflect(velocity, hit.normal);

        return Vector3.Reflect(velocity, hit.normal);
    }

    public virtual Vector3 Reflect(Vector3 velocity, Vector3 normal)
    {
        return Vector3.Reflect(velocity, normal);
    }
}
