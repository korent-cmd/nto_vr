using UnityEngine;

[DisallowMultipleComponent]
public sealed class DosimeterLiquidView : MonoBehaviour
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    [SerializeField] private Dosimeter sensor;
    [SerializeField] private Renderer liquid;
    [SerializeField, Min(0)] private int materialSlot;
    [SerializeField] private Gradient doseColors = new Gradient
    {
        colorKeys = new[]
        {
            new GradientColorKey(new Color32(137, 146, 156, 255), 0f),
            new GradientColorKey(new Color32(57, 203, 114, 255), 0.25f),
            new GradientColorKey(new Color32(255, 213, 74, 255), 0.65f),
            new GradientColorKey(new Color32(240, 68, 56, 255), 1f)
        },
        alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
    };

    private MaterialPropertyBlock properties;
    private bool dirty;

    private void OnEnable()
    {
        var materials = liquid ? liquid.sharedMaterials : null;
        if (!sensor || materials == null || materialSlot < 0 || materialSlot >= materials.Length ||
            !materials[materialSlot] || !materials[materialSlot].HasProperty(BaseColor))
        {
            Debug.LogError("Назначь Dosimeter и Renderer. Слот жидкости должен содержать материал со свойством _BaseColor.", this);
            enabled = false;
            return;
        }

        properties ??= new MaterialPropertyBlock();
        sensor.DoseChanged += OnDoseChanged;
        ApplyColor();
    }

    private void OnDisable()
    {
        if (sensor)
            sensor.DoseChanged -= OnDoseChanged;
    }

    private void OnDoseChanged(int dose)
    {
        dirty = true;
    }

    private void LateUpdate()
    {
        if (dirty)
            ApplyColor();
    }

    private void ApplyColor()
    {
        liquid.GetPropertyBlock(properties, materialSlot);
        properties.SetColor(BaseColor, doseColors.Evaluate(sensor.NormalizedDose));
        liquid.SetPropertyBlock(properties, materialSlot);
        dirty = false;
    }
}
