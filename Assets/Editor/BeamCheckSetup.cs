using System;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal static class BeamCheckSetup
{
    private const string ScenePath = "Assets/Scenes/BeamCheck.unity";
    private const string ArtPath = "Assets/BeamCheck";
    private static readonly Color Ink = new Color32(224, 240, 244, 255);
    private static readonly Color Panel = new Color32(17, 33, 46, 255);
    private static readonly Color Teal = new Color32(26, 94, 100, 255);

    [MenuItem("EmitTheBreak/1. Create Beam Check")]
    private static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Выйди из Play Mode перед созданием сцены.");

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
        {
            Debug.Log($"Контрольная сцена уже создана: {ScenePath}");
            return;
        }

        if (!AssetDatabase.IsValidFolder(ArtPath))
            AssetDatabase.CreateFolder("Assets", "BeamCheck");

        var previous = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(previous.path))
        {
            if (previous.isDirty)
                throw new InvalidOperationException("Сохрани текущую сцену перед созданием контрольной.");
            previous = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        }
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            Populate();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Не удалось сохранить {ScenePath}.");
            AssetDatabase.SaveAssets();
            Debug.Log($"Контрольная сцена сохранена: {ScenePath}");
        }
        finally
        {
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    [MenuItem("EmitTheBreak/2. Build Beam Check (Windows)")]
    internal static void Build()
    {
        Create();
        var folder = Path.Combine("Builds", "BeamCheck-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(folder);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.Combine(folder, "EmitTheBreak.exe"),
            target = BuildTarget.StandaloneWindows64
        });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new InvalidOperationException($"Windows Build: {report.summary.result}. Ошибок: {report.summary.totalErrors}.");
        Debug.Log($"Windows Build: {Path.GetFullPath(report.summary.outputPath)}");
    }

    private static void Populate()
    {
        var world = new GameObject("World").transform;
        var equipment = new GameObject("Equipment").transform;
        var manager = new GameObject("Simulation").AddComponent<SimulationManager>();
        var render = new GameObject("Render").AddComponent<ParticleInstanceRenderer>();
        new GameObject("Interaction");

        var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        camera.tag = "MainCamera";
        camera.transform.SetParent(world);
        camera.transform.SetPositionAndRotation(new Vector3(7, 12, 0), Quaternion.LookRotation(new Vector3(0, 0, 3.5f) - new Vector3(7, 12, 0)));
        camera.orthographic = true;
        camera.orthographicSize = 4.8f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(9, 20, 33, 255);

        var floor = Material("Table", new Color32(35, 62, 78, 255));
        var hardware = Material("Hardware", new Color32(52, 124, 132, 255));
        var dark = Material("Mount", new Color32(20, 37, 51, 255));
        var bulb = Material("Liquid", Color.white);
        var primary = Material("Primary Particles", new Color32(255, 201, 60, 255), true);
        var secondary = Material("Secondary Particles", new Color32(89, 231, 211, 255), true);

        Shape(PrimitiveType.Cube, world, "Table", new Vector3(0, -0.75f, 3.5f), new Vector3(8, 0.3f, 11), floor);

        var emitterRoot = new GameObject("Emitter").transform;
        emitterRoot.SetParent(equipment, false);
        var emitter = emitterRoot.gameObject.AddComponent<Emitter>();
        emitter.SetEmissionMode(Emitter.EmissionMode.Beam);
        emitter.SetInitialSpeed(4f);
        emitter.SetParticlesPerSecond(16f);
        emitter.SetLifetime(2.4f, 2.4f);
        Shape(PrimitiveType.Cube, emitterRoot, "Body", new Vector3(0, 0, -0.65f), new Vector3(0.9f, 0.6f, 1.15f), hardware);
        Shape(PrimitiveType.Cylinder, emitterRoot, "Nozzle", new Vector3(0, 0, -0.15f), new Vector3(0.45f, 0.18f, 0.45f), dark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        Dosimeter inBeam = Sensor(equipment, "Dosimeter — в луче", new Vector3(0, 0, 3.1f), dark, bulb);
        Dosimeter reference = Sensor(equipment, "Dosimeter — сбоку", new Vector3(1.7f, 0, 3.1f), dark, bulb, false);
        var preview = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var mesh = preview.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(preview);
        SetReferences(render, ("mesh", mesh), ("primaryMaterial", primary), ("secondaryMaterial", secondary));

        var root = new GameObject("UI").transform;
        var canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas.transform.SetParent(root, false);
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).transform.SetParent(root, false);
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
        header.transform.SetParent(canvas.transform, false);
        Place(header.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -98), new Vector2(-24, -24));
        header.GetComponent<Image>().color = Panel;
        var title = Label(header.transform, font, "EmitTheBreak  /  Проверка луча", 24);
        Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -40), new Vector2(-350, -6));
        var readings = Label(header.transform, font, "", 17);
        Place(readings.rectTransform, Vector2.zero, Vector2.right, new Vector2(20, 6), new Vector2(-350, 34));
        var (pause, pauseLabel) = Control(header.transform, font, "Пауза", 324);
        var (reset, _) = Control(header.transform, font, "Сброс дозы и луча", 168);

        var hud = root.gameObject.AddComponent<BeamCheckHud>();
        SetReferences(hud, ("simulation", manager), ("particles", render), ("near", inBeam), ("reference", reference),
            ("readings", readings), ("pauseLabel", pauseLabel));
        UnityEventTools.AddPersistentListener(pause.onClick, hud.TogglePause);
        UnityEventTools.AddPersistentListener(reset.onClick, hud.ResetCheck);
    }

    private static Dosimeter Sensor(Transform parent, string name, Vector3 position, Material mount, Material bulb, bool savePrefab = true)
    {
        var path = ArtPath + "/Diagnostic Dosimeter.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!savePrefab && prefab)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.localPosition = position;
            return instance.GetComponent<Dosimeter>();
        }

        var root = new GameObject(name).transform;
        root.SetParent(parent, false);
        root.localPosition = position;
        var sensor = root.gameObject.AddComponent<Dosimeter>();
        sensor.SetRadius(0.5f);
        var settings = new SerializedObject(sensor);
        settings.FindProperty("logHits").boolValue = false;
        settings.FindProperty("doseForFullColor").intValue = 80;
        settings.ApplyModifiedPropertiesWithoutUndo();
        Shape(PrimitiveType.Cylinder, root, "Mount", new Vector3(0, -0.48f, 0), new Vector3(0.85f, 0.1f, 0.85f), mount);
        var liquid = Shape(PrimitiveType.Sphere, root, "Bulb", Vector3.zero, new Vector3(0.60f, 0.82f, 0.60f), bulb);
        var view = root.gameObject.AddComponent<DosimeterLiquidView>();
        SetReferences(view, ("sensor", sensor), ("liquid", liquid));
        if (savePrefab)
            PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject, path, InteractionMode.AutomatedAction);
        return sensor;
    }

    private static Material Material(string name, Color color, bool instance = false)
    {
        var path = $"{ArtPath}/{name}.mat";
        var asset = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (asset)
            return asset;

        asset = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name, enableInstancing = instance };
        asset.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static Renderer Shape(PrimitiveType kind, Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var shape = GameObject.CreatePrimitive(kind);
        shape.name = name;
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = position;
        shape.transform.localScale = scale;
        UnityEngine.Object.DestroyImmediate(shape.GetComponent<Collider>());
        var renderer = shape.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static void SetReferences(UnityEngine.Object target, params (string name, UnityEngine.Object value)[] references)
    {
        var serialized = new SerializedObject(target);
        foreach (var (name, value) in references)
            serialized.FindProperty(name).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Text Label(Transform parent, Font font, string value, int size)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        label.transform.SetParent(parent, false);
        label.font = font;
        label.fontSize = size;
        label.text = value;
        label.color = Ink;
        label.alignment = TextAnchor.MiddleLeft;
        label.raycastTarget = false;
        return label;
    }

    private static (Button button, Text label) Control(Transform parent, Font font, string value, float offset)
    {
        var control = new GameObject(value, typeof(RectTransform), typeof(Image), typeof(Button));
        control.transform.SetParent(parent, false);
        var image = control.GetComponent<Image>();
        image.color = Teal;
        var button = control.GetComponent<Button>();
        button.targetGraphic = image;
        Place(control.GetComponent<RectTransform>(), Vector2.one, Vector2.one, new Vector2(-offset, -56), new Vector2(-offset + 146, -17));
        var label = Label(control.transform, font, value, 15);
        label.alignment = TextAnchor.MiddleCenter;
        Place(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return (button, label);
    }

    private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}


