using UnityEngine;

[RequireComponent(typeof(Emitter), typeof(BoxCollider))]
[DisallowMultipleComponent]
public class GraphiteRod : BoxZone
{
    [SerializeField, Min(1)] private int activationThreshold = 10;

    [Tooltip("Поглощать входящие частицы. Если выключено, засчитываются сквозные проходы.")]
    [SerializeField] private bool absorbIncoming = true;

    [Tooltip("Выпуск за счёт запаса. Смена режима начинает новый цикл накопления.")]
    [SerializeField] private bool dynamicEmission = true;

    [Tooltip("Частота в секунду на единицу запаса. Верхний предел задаёт Emitter.")]
    [SerializeField, Min(0f)] private float emissionCoefficient = 0.5f;

    private Emitter source;
    private bool previousMode;

    public override bool Blocks => absorbIncoming;
    public bool DynamicEmission => dynamicEmission;
    public int ActivationThreshold => activationThreshold;
    public float EmissionCoefficient => emissionCoefficient;
    public int CurrentHits { get; private set; }
    public int StoredEnergy { get; private set; }
    public bool IsActivated { get; private set; }
    public event System.Action<int, bool> StateChanged;
    public event System.Action<int> EnergyChanged;

    public float CurrentEmissionRate
    {
        get
        {
            if (!IsActivated || !isActiveAndEnabled || !source || !source.isActiveAndEnabled)
                return 0f;

            if (!dynamicEmission)
                return source.ParticlesPerSecond;

            return Mathf.Min(source.ParticlesPerSecond, emissionCoefficient * StoredEnergy);
        }
    }

    protected override void Awake()
    {
        base.Awake();
        source = GetComponent<Emitter>();
        source.BindRod(this);
        previousMode = dynamicEmission;
    }

    public void SetDynamicEmission(bool value)
    {
        dynamicEmission = value;
        SyncMode();
    }

    public void SetEmissionCoefficient(float value)
    {
        emissionCoefficient = Mathf.Max(0f, value);
    }

    internal void SyncMode()
    {
        if (previousMode != dynamicEmission)
            ResetState();
    }

    public void CheckPassage(Vector3 start, Vector3 end)
    {
        if (Inside(start))
            return;

        Vector3 segment = end - start;
        float length = segment.magnitude;
        if (length <= 0f || !GetIntersection(start, segment / length, length, out _, out _))
            return;

        RegisterHit();
    }

    internal void RegisterHit()
    {
        SyncMode();
        if (IsActivated && !dynamicEmission)
            return;

        if (dynamicEmission)
            StoredEnergy++;

        if (!IsActivated)
        {
            CurrentHits++;
            IsActivated = CurrentHits >= activationThreshold;
            StateChanged?.Invoke(CurrentHits, IsActivated);
        }

        if (dynamicEmission)
            EnergyChanged?.Invoke(StoredEnergy);
    }

    internal void OnSecondaryEmitted()
    {
        StoredEnergy--;
        if (StoredEnergy == 0)
        {
            CurrentHits = 0;
            IsActivated = false;
            StateChanged?.Invoke(0, false);
        }

        EnergyChanged?.Invoke(StoredEnergy);
    }

    public override void ResetState()
    {
        previousMode = dynamicEmission;
        CurrentHits = 0;
        StoredEnergy = 0;
        IsActivated = false;
        if (source)
            source.ResetEmissionClock();

        StateChanged?.Invoke(0, false);
        EnergyChanged?.Invoke(0);
    }

}
