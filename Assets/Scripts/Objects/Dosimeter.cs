using System;
using UnityEngine;

public class Dosimeter : SphereZone
{
    [SerializeField, Min(1)] private int doseForFullColor = 100;
    [SerializeField] private bool logHits = true;

    public int Dose { get; private set; }
    public float NormalizedDose => Mathf.Clamp01((float)Dose / doseForFullColor);
    public event Action<int> DoseChanged;

    public void CheckPassage(Vector3 start, Vector3 end)
    {
        if (Enters(start, end, transform.position, Radius * Radius))
            RegisterDose();
    }

    internal void RegisterDose()
    {
        if (!isActiveAndEnabled)
            return;

        Dose++;
        DoseChanged?.Invoke(Dose);

        if (logHits)
            Debug.Log($"{name}: попадание, накопленная доза = {Dose}", this);
    }

    public void ResetDose()
    {
        Dose = 0;
        DoseChanged?.Invoke(Dose);
    }

    public override void ResetState()
    {
        ResetDose();
    }
}
