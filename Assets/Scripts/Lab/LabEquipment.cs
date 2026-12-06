using System;
using UnityEngine;

public enum LabDevice { Emitter, Dosimeter, Magnet, Mirror, Solid, Concrete, Gas, Rod }

public sealed class LabEquipment : MonoBehaviour
{
    [SerializeField] private LabDevice kind;
    [SerializeField] private Transform visual;
    [SerializeField] private PhysicalObject instrument;
    [SerializeField] private BoxCollider bounds;
    [SerializeField] private bool movable = true;

    public LabDevice Kind => kind;
    public Transform Visual => visual;
    public PhysicalObject Instrument => instrument;
    public BoxCollider SelectionBounds => bounds;
    public bool Movable => movable;

    public static string DisplayName(LabDevice device) => device switch
    {
        LabDevice.Emitter => "Источник",
        LabDevice.Dosimeter => "Дозиметр",
        LabDevice.Magnet => "Магнит",
        LabDevice.Mirror => "Зеркало",
        LabDevice.Solid => "Глухая стенка",
        LabDevice.Concrete => "Бетонный блок",
        LabDevice.Gas => "Газовый замедлитель",
        LabDevice.Rod => "Графитовый стержень",
        _ => throw new ArgumentOutOfRangeException(nameof(device))
    };

    public void Configure(LabDevice device, Transform model, PhysicalObject physicalObject, BoxCollider selectionBounds)
    {
        kind = device;
        visual = model;
        instrument = physicalObject;
        bounds = selectionBounds;
    }

    public Vector3 Size => bounds.size;

    public void SetSize(int axis, float value)
    {
        var size = bounds.size;
        size[axis] = value;
        ApplySize(size);
    }

    public void SetPosition(int axis, float value)
    {
        var position = transform.position;
        position[axis] = value;
        transform.position = position;
    }

    public void SetRotation(int axis, float value)
    {
        var angles = transform.eulerAngles;
        angles[axis] = value;
        transform.rotation = Quaternion.Euler(angles);
    }

    public void ApplySize(Vector3 size)
    {
        visual.localScale = size;
        bounds.size = size;
    }

    public void LockInPlace()
    {
        movable = false;
    }

    public void Describe(ILabDeviceFields fields)
    {
        if (movable)
        {
            fields.Number("X, ед.", () => transform.position.x, value => SetPosition(0, value), -20f, 20f);
            fields.Number("Z, ед.", () => transform.position.z, value => SetPosition(2, value), -20f, 20f);
            fields.Number("Поворот Y, °", () => transform.eulerAngles.y, value => SetRotation(1, value), -360f, 360f);
        }

        switch (instrument)
        {
            case Dosimeter sensor:
                fields.Number("Радиус, ед.", () => sensor.Radius, sensor.SetRadius, 0.01f, 5f);
                fields.Action("Обнулить дозу", sensor.ResetDose);
                break;
            case MagneticField magnet:
                fields.Number("Сила поля", () => magnet.Strength, magnet.SetStrength, -30f, 30f);
                fields.Number("Радиус, ед.", () => magnet.Radius, magnet.SetRadius, 0.01f, 10f);
                break;
            case ConcreteWall wall:
                AddDimensions(fields, "Толщина, ед.");
                fields.Number("Плотность", () => wall.Density, wall.SetDensity, 0, 50);
                fields.Number("Коэфф. ослабления", () => wall.Attenuation, wall.SetAttenuation, 0, 50);
                break;
            case GasSlowdown gas:
                AddDimensions(fields, "Длина, ед.");
                fields.Number("Сопротивление", () => gas.Resistance, gas.SetResistance, 0, 30);
                break;
            case Mirror:
            case SolidWall:
                if (movable)
                    AddDimensions(fields, "Толщина, ед.");
                break;
            case GraphiteRod rod:
                fields.Number("Коэфф. эмиссии", () => rod.EmissionCoefficient, rod.SetEmissionCoefficient, 0, 20);
                fields.Action("Сменить режим и сбросить цикл", () =>
                {
                    GetComponent<Emitter>().ResetState();
                    rod.SetDynamicEmission(!rod.DynamicEmission);
                });
                AddEmitter(fields, GetComponent<Emitter>(), true);
                break;
            case Emitter emitter:
                AddEmitter(fields, emitter, false);
                break;
        }
    }

    public string Readout()
    {
        if (instrument is Dosimeter sensor)
            return $"Доза  {sensor.Dose} усл. ед.";
        if (instrument is GraphiteRod rod)
            return $"{(rod.IsActivated ? "Активен" : "Накопление")}  {rod.CurrentHits}/{rod.ActivationThreshold}\nЗапас  {rod.StoredEnergy}    Частиц/с  {rod.CurrentEmissionRate:0.0}\nРежим  {(rod.DynamicEmission ? "динамический" : "постоянный")}";
        if (instrument is ConcreteWall wall)
            return $"Нормальное падение  {Mathf.Exp(-wall.Density * wall.Attenuation * Size.z):P1}";
        return string.Empty;
    }

    public string MarkerText(string caption)
    {
        if (instrument is Dosimeter sensor)
            return $"{caption} · {sensor.Dose}";
        if (instrument is ConcreteWall)
            return $"{caption} · {Size.z:0.##} ед.";
        if (instrument is GraphiteRod rod)
            return $"{caption} · {rod.StoredEnergy}";
        return caption;
    }

    private void AddDimensions(ILabDeviceFields fields, string depth)
    {
        fields.Number("Ширина, ед.", () => Size.x, value => SetSize(0, value), 0.04f, 8);
        fields.Number("Высота, ед.", () => Size.y, value => SetSize(1, value), 0.04f, 8);
        fields.Number(depth, () => Size.z, value => SetSize(2, value), 0.04f, 8);
    }

    private void AddEmitter(ILabDeviceFields fields, Emitter source, bool secondary)
    {
        if (!secondary)
        {
            fields.Choice("Форма потока", new[] { "Луч", "Конус", "Сфера" }, (int)source.Mode, value =>
            {
                source.SetEmissionMode((Emitter.EmissionMode)value);
                fields.RefreshFields();
            });
            if (source.Mode == Emitter.EmissionMode.Cone)
                fields.Number("Полуугол, °", () => source.ConeHalfAngle, source.SetConeHalfAngle, 0, 90);
            if (source.Mode != Emitter.EmissionMode.Sphere)
                fields.Number("Наклон X, °", () => Mathf.DeltaAngle(0f, transform.eulerAngles.x), value => SetRotation(0, value), -89, 89);
        }

        fields.Number("Скорость, ед./с", () => source.InitialSpeed, source.SetInitialSpeed, 0, 40);
        fields.Number(secondary ? "Предел частиц/с" : "Частиц/с", () => source.ParticlesPerSecond, source.SetParticlesPerSecond, 0, 3000);
        fields.Number("Жизнь от, с", () => source.MinLifetime, value => source.SetLifetime(value, source.MaxLifetime), 0.01f, 30);
        fields.Number("Жизнь до, с", () => source.MaxLifetime, value => source.SetLifetime(source.MinLifetime, value), 0.01f, 30);
    }
}

public interface ILabDeviceFields
{
    void Number(string label, Func<float> get, Action<float> set, float min, float max);
    void Choice(string label, string[] values, int initial, Action<int> set);
    void Action(string label, System.Action action);
    void RefreshFields();
}
