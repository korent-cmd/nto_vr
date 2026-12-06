using UnityEngine;

public class MagneticField : SphereZone
{
    [SerializeField] private float strength = 2f;

    public float Strength => strength;

    private void Reset()
    {
        radius = 2f;
    }

    public void SetStrength(float value)
    {
        strength = value;
    }

    public Vector3 GetFieldAt(Vector3 position)
    {
        return Contains(position) ? transform.up * strength : Vector3.zero;
    }

    protected override void OnDrawGizmos()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawLine(
            transform.position,
            transform.position + transform.up * Mathf.Sign(strength) * radius
        );
    }
}
