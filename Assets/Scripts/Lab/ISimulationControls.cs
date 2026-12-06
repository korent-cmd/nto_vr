public interface ISimulationControls
{
    bool HasStarted { get; }
    bool IsPaused { get; }
    float SimulationSpeed { get; }
    int ActiveParticleCount { get; }
    int ActiveObjectCount { get; }
    void WaitForStart();
    void PauseSimulation();
    void ResumeSimulation();
    void SetSimulationSpeed(float value);
    void ResetSimulation();
}
