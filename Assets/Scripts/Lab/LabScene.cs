using UnityEngine;

public sealed class LabScene : MonoBehaviour
{
    [SerializeField] private string experimentName;
    [SerializeField, TextArea] private string instructions;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform equipment;
    [SerializeField] private MonoBehaviour controls;
    [SerializeField] private LabInteraction interaction;
    [SerializeField] private ParticleInstanceRenderer render;
    [SerializeField] private string[] scenes;
    [SerializeField] private LabEquipment primary;
    [SerializeField] private LabEquipment[] instruments;
    [SerializeField] private Transform[] readings;
    [SerializeField] private string[] readingLabels;

    public string ExperimentName => experimentName;
    public string Instructions => instructions;
    public Camera MainCamera => mainCamera;
    public Transform Equipment => equipment;
    public ISimulationControls Controls => (ISimulationControls)controls;
    public LabInteraction Interaction => interaction;
    public ParticleInstanceRenderer ParticleRender => render;
    public string[] Scenes => scenes;
    public LabEquipment Primary => primary;
    public LabEquipment[] Instruments => instruments;
    public Transform[] Readings => readings;
    public string[] ReadingLabels => readingLabels;

    public LabEquipment[] PrepareInverseSquare()
    {
        interaction.CancelPlacement();
        interaction.Select(null);
        for (int i = 0; i < equipment.childCount; i++)
            equipment.GetChild(i).gameObject.SetActive(false);
        if (!primary)
            primary = interaction.Spawn(LabDevice.Emitter, Vector3.zero, Quaternion.identity);
        primary.gameObject.SetActive(true);
        primary.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var emitter = (Emitter)primary.Instrument;
        emitter.SetEmissionMode(Emitter.EmissionMode.Sphere);
        emitter.SetInitialSpeed(4);
        emitter.SetParticlesPerSecond(1000);
        emitter.SetLifetime(3,3.05f);
        int[] distances = { 2,4,8 };
        var sensors = new LabEquipment[distances.Length];
        for (int i = 0; i < distances.Length; i++)
        {
            int distance = distances[i];
            sensors[i] = Interaction.Spawn(LabDevice.Dosimeter,new Vector3(0,0,distance),Quaternion.identity);
            sensors[i].name = $"r = {distance}";
        }
        Controls.ResetSimulation();
        return sensors;
    }

    private void Awake()
    {
        Controls.WaitForStart();
    }
}
