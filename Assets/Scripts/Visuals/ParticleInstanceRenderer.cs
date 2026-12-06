using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class ParticleInstanceRenderer : MonoBehaviour
{
    private const int BatchSize = 256;

    [SerializeField] private Mesh mesh;
    [SerializeField] private Material primaryMaterial;
    [SerializeField] private Material secondaryMaterial;
    [SerializeField, Min(0.01f)] private float diameter = 0.14f;

    private readonly Matrix4x4[] primary = new Matrix4x4[BatchSize];
    private readonly Matrix4x4[] secondary = new Matrix4x4[BatchSize];

    public int SubmittedCount { get; private set; }

    private void OnEnable()
    {
        if (mesh && primaryMaterial && primaryMaterial.enableInstancing &&
            secondaryMaterial && secondaryMaterial.enableInstancing && SystemInfo.supportsInstancing)
            return;

        Debug.LogError("Для отрисовки частиц нужны меш, два материала с GPU Instancing и поддержка инстансинга.", this);
        enabled = false;
    }

    private void OnDisable()
    {
        SubmittedCount = 0;
    }

    private void LateUpdate()
    {
        SubmittedCount = 0;
        int primaryCount = 0;
        int secondaryCount = 0;
        Vector3 size = Vector3.one * diameter;

        foreach (PhysicalObject item in PhysicalObject.Active)
        {
            if (item is not Emitter source || source.gameObject.scene != gameObject.scene)
                continue;

            bool isSecondary = source.TryGetComponent<GraphiteRod>(out _);
            Matrix4x4[] batch = isSecondary ? secondary : primary;
            Material material = isSecondary ? secondaryMaterial : primaryMaterial;
            ref int count = ref (isSecondary ? ref secondaryCount : ref primaryCount);
            int particleCount = source.ActiveParticleCount;
            for (int i = 0; i < particleCount; i++)
            {
                batch[count++] = Matrix4x4.TRS(source.GetParticlePosition(i), Quaternion.identity, size);
                if (count == BatchSize)
                {
                    Draw(batch, material, count);
                    count = 0;
                }
            }
        }

        Draw(primary, primaryMaterial, primaryCount);
        Draw(secondary, secondaryMaterial, secondaryCount);
    }

    private void Draw(Matrix4x4[] batch, Material material, int count)
    {
        if (count == 0)
            return;

        var renderParams = new RenderParams(material)
        {
            layer = gameObject.layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off
        };
        Graphics.RenderMeshInstanced(renderParams, mesh, 0, batch, count);
        SubmittedCount += count;
    }
}
