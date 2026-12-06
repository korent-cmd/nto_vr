using UnityEngine;

public class SimulationManager : MonoBehaviour, ISimulationControls
{
    private float speed = 1f;
    public bool HasStarted { get; private set; } = true;
    public bool IsPaused { get; private set; }
    public float SimulationSpeed => speed;

    public int ActiveParticleCount
    {
        get
        {
            int count = 0;
            foreach (PhysicalObject item in PhysicalObject.Active)
                if (item is Emitter source && source.gameObject.scene == gameObject.scene)
                    count += source.ActiveParticleCount;
            return count;
        }
    }

    public int ActiveObjectCount
    {
        get
        {
            int count = 0;
            foreach (PhysicalObject item in PhysicalObject.Active)
            {
                if (!item || item.gameObject.scene != gameObject.scene)
                    continue;

                if (item is Emitter && item.GetComponent<GraphiteRod>())
                    continue;

                count++;
            }
            return count;
        }
    }

    public void WaitForStart()
    {
        HasStarted = false;
        PauseSimulation();
    }

    public void PauseSimulation()
    {
        IsPaused = true;
        Time.timeScale = 0f;
    }

    public void ResumeSimulation()
    {
        HasStarted = true;
        IsPaused = false;
        Time.timeScale = speed;
    }

    public void SetSimulationSpeed(float value)
    {
        if (value <= 0f)
        {
            PauseSimulation();
            return;
        }

        speed = value;
        if (!IsPaused)
            Time.timeScale = speed;
    }

    public void ResetSimulation()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            foreach (PhysicalObject item in root.GetComponentsInChildren<PhysicalObject>(true))
            {
                if (item)
                    item.ResetState();
            }
        }
    }

    private void OnDisable()
    {
        Time.timeScale = 1f;
        IsPaused = false;
        speed = 1f;
    }
}
