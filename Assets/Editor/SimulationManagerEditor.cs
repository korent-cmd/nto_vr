#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SimulationManager))]
public class SimulationManagerEditor : Editor
{
    public override bool RequiresConstantRepaint()
    {
        return Application.isPlaying;
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Для проверки запусти Play Mode.", MessageType.Info);
            return;
        }

        var manager = (SimulationManager)target;
        EditorGUILayout.LabelField("Частицы", manager.ActiveParticleCount.ToString());
        EditorGUILayout.LabelField("Объекты", manager.ActiveObjectCount.ToString());
        EditorGUILayout.LabelField("Скорость", manager.SimulationSpeed.ToString("0.##") + "×");

        if (GUILayout.Button(manager.IsPaused ? "Продолжить" : "Пауза"))
        {
            if (manager.IsPaused)
                manager.ResumeSimulation();
            else
                manager.PauseSimulation();
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("0.5×"))
            manager.SetSimulationSpeed(0.5f);
        if (GUILayout.Button("1×"))
            manager.SetSimulationSpeed(1f);
        if (GUILayout.Button("2×"))
            manager.SetSimulationSpeed(2f);
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Сбросить эксперимент"))
            manager.ResetSimulation();

        EditorGUILayout.Space();
        foreach (PhysicalObject item in PhysicalObject.Active)
        {
            if (!item || item.gameObject.scene != manager.gameObject.scene)
                continue;

            if (item is Dosimeter sensor)
                EditorGUILayout.LabelField(sensor.name, "Доза: " + sensor.Dose);
            else if (item is GraphiteRod rod)
                EditorGUILayout.LabelField(rod.name, rod.IsActivated ? "Активен" : "Ожидание");
        }
    }
}
#endif
