using UnityEngine;

public sealed class RodGlowView : MonoBehaviour
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

    [SerializeField] private GraphiteRod rod;
    [SerializeField] private Emitter source;
    [SerializeField] private Renderer indicator;
    [SerializeField] private int materialSlot;

    private MaterialPropertyBlock values;
    private float previous = -1f;

    private void OnEnable()
    {
        values ??= new MaterialPropertyBlock();
        previous = -1f;
    }

    private void LateUpdate()
    {
        float strength = rod.DynamicEmission
            ? Mathf.Clamp01(rod.CurrentEmissionRate / Mathf.Max(source.ParticlesPerSecond,.001f))
            : rod.IsActivated ? 1f : 0f;
        if (strength == previous)
            return;
        previous = strength;
        var glow = new Color(.12f,.95f,.76f);
        indicator.GetPropertyBlock(values,materialSlot);
        values.SetColor(BaseColor,Color.Lerp(new Color(.12f,.22f,.23f),glow,Mathf.Sqrt(strength)));
        values.SetColor(Emission,glow * strength * 3f);
        indicator.SetPropertyBlock(values,materialSlot);
    }
}
