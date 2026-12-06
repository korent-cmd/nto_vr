using UnityEngine;

public class GasSlowdown : BoxZone
{
    [SerializeField, Min(0f)]
    private float resistance = 1f;

    public float Resistance => resistance;
    public override float Drag => resistance;

    public void SetResistance(float value)
    {
        resistance = Mathf.Max(0f, value);
    }
}
