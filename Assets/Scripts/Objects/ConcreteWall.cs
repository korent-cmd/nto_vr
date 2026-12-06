using UnityEngine;

public class ConcreteWall : BoxZone
{
    [SerializeField, Min(0f)]
    private float density = 1f;

    [SerializeField, Min(0f)]
    private float attenuation = 0.7f;

    public float Density => density;
    public float Attenuation => attenuation;
    public override float Absorption => density * attenuation;

    public void SetDensity(float value)
    {
        density = Mathf.Max(0f, value);
    }

    public void SetAttenuation(float value)
    {
        attenuation = Mathf.Max(0f, value);
    }
}
