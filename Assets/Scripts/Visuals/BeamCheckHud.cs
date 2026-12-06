using UnityEngine;
using UnityEngine.UI;

public sealed class BeamCheckHud : MonoBehaviour
{
    [SerializeField] private SimulationManager simulation;
    [SerializeField] private ParticleInstanceRenderer particles;
    [SerializeField] private Dosimeter near;
    [SerializeField] private Dosimeter reference;
    [SerializeField] private Text readings;
    [SerializeField] private Text pauseLabel;

    private float nextUpdate;

    private void Update()
    {
        if (Time.unscaledTime < nextUpdate)
            return;

        nextUpdate = Time.unscaledTime + 0.25f;
        readings.text = $"Доза в луче: {near.Dose}   ·   Сбоку: {reference.Dose}   ·   Частицы: {simulation.ActiveParticleCount} / {particles.SubmittedCount}";
    }

    public void TogglePause()
    {
        if (simulation.IsPaused)
            simulation.ResumeSimulation();
        else
            simulation.PauseSimulation();

        pauseLabel.text = simulation.IsPaused ? "Продолжить" : "Пауза";
    }

    public void ResetCheck()
    {
        simulation.ResetSimulation();
        nextUpdate = 0f;
    }
}
