using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal static class LabSetup
{
    private const string Art = "Assets/LizaModels";
    private const string Lab = "Assets/Lab";
    private const string Prefabs = Lab + "/Prefabs";
    private static readonly string[] SceneNames = { "01_Concrete", "02_Deflection", "03_Secondary" };
    private static string[] ScenePaths => SceneNames.Select(name => $"Assets/Scenes/{name}.unity").ToArray();

    [MenuItem("EmitTheBreak/4. Create experiment scenes")]
    internal static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Выйди из Play Mode перед созданием сцен.");

        LizaModelMaterials.Apply();
        if (!AssetDatabase.IsValidFolder(Lab))
            AssetDatabase.CreateFolder("Assets", "Lab");
        if (!AssetDatabase.IsValidFolder(Prefabs))
            AssetDatabase.CreateFolder(Lab, "Prefabs");

        var previous = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(previous.path))
        {
            if (previous.isDirty)
                throw new InvalidOperationException("Сохрани текущую сцену.");
            previous = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        }

        Mesh particle = ParticleMesh();
        Material primary = Material("Primary", new Color32(255,203,69,255), instanced: true);
        Material secondary = Material("Secondary", new Color32(72,235,213,255), instanced: true);
        Material outline = Material("Selection", new Color32(91,245,255,255), "EmitTheBreak/Selection Outline");
        Material lines = Material("Field Lines", new Color32(91,245,255,255));
        Material ghost = Material("Placement Preview", new Color32(110,245,253,102), transparent: true);
        Material clearLid = Material("Inspection Lid", new Color32(125,186,214,62), "Universal Render Pipeline/Lit", transparent: true);

        for (int index = 0; index < SceneNames.Length; index++)
        {
            string path = ScenePaths[index];
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
                continue;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var prefabs = CreatePrefabs();
                Populate(index, prefabs, particle, primary, secondary, outline, lines, ghost, clearLid);
                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new InvalidOperationException($"Не удалось сохранить {path}");
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        EditorBuildSettings.scenes = ScenePaths.Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("Три опыта готовы в Assets/Scenes. Стартовая сцена — 01_Concrete.");
    }

    [MenuItem("EmitTheBreak/5. Build experiments (Windows)")]
    internal static void Build()
    {
        Create();
        var folder = Path.Combine("Builds", "EmitTheBreak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(folder);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = ScenePaths,
            locationPathName = Path.Combine(folder, "EmitTheBreak.exe"),
            target = BuildTarget.StandaloneWindows64
        });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new InvalidOperationException($"Сборка Windows: {report.summary.result}. Ошибок: {report.summary.totalErrors}");
        Debug.Log($"Experiments Windows Build: {Path.GetFullPath(report.summary.outputPath)}");
    }

    private static LabEquipment[] CreatePrefabs()
    {
        return new[]
        {
            Prefab("Emitter", LabDevice.Emitter, typeof(Emitter), new Vector3(1.1f,1.24f,1.15f), Quaternion.Euler(-90,90,0)),
            Prefab("Dosimeter", LabDevice.Dosimeter, typeof(Dosimeter), new Vector3(.67f,.86f,.67f), Quaternion.Euler(-90,0,0)),
            Prefab("Magnet", LabDevice.Magnet, typeof(MagneticField), new Vector3(1.24f,1.25f,.9f), Quaternion.Euler(0,45,0)),
            Prefab("Mirror", LabDevice.Mirror, typeof(Mirror), new Vector3(3,2,.1f), Quaternion.Euler(0,-90,0)),
            Prefab("SolidBarrier", LabDevice.Solid, typeof(SolidWall), new Vector3(2.1f,1.5f,.18f), Quaternion.identity),
            Prefab("ConcreteBarrier", LabDevice.Concrete, typeof(ConcreteWall), new Vector3(1.15f,2,1), Quaternion.identity),
            Prefab("Gas", LabDevice.Gas, typeof(GasSlowdown), new Vector3(2,2,2), Quaternion.Euler(90,0,0)),
            Prefab("RodWhite", LabDevice.Rod, typeof(GraphiteRod), new Vector3(1,3,1), Quaternion.identity)
        };
    }

    private static LabEquipment Prefab(string asset, LabDevice kind, Type behavior, Vector3 size, Quaternion rotation)
    {
        string path = $"{Prefabs}/{kind}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing)
            return existing.GetComponent<LabEquipment>();

        var root = new GameObject(kind.ToString());
        try
        {
            var physics = (PhysicalObject)root.AddComponent(behavior);
            if (!root.TryGetComponent<BoxCollider>(out var box))
                box = root.AddComponent<BoxCollider>();
            if (kind == LabDevice.Mirror)
                root.layer = LayerMask.NameToLayer("Mirror");
            else if (physics is not BoxZone)
                box.isTrigger = true;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform,false);
            var model = InstantiateModel(asset, visual);
            model.transform.localRotation = rotation;
            bool pointAtNozzle = kind == LabDevice.Emitter;
            Vector3 colliderCenter = Fit(model, visual, pointAtNozzle, kind == LabDevice.Mirror);
            if (kind == LabDevice.Dosimeter)
                visual.localRotation = Quaternion.Euler(0,-130,0);

            var equipment = root.AddComponent<LabEquipment>();
            equipment.Configure(kind, visual, physics, box);
            equipment.ApplySize(size);
            box.center = Vector3.Scale(colliderCenter, size);
            if (physics is Emitter source)
                ConfigureEmitter(source, Emitter.EmissionMode.Beam, 4, 20, 4.8f, 5.2f);
            if (physics is GraphiteRod rod)
            {
                ConfigureEmitter(rod.GetComponent<Emitter>(), Emitter.EmissionMode.Sphere, 1.5f, 50, 2, 3);
                ConnectRodGlow(root, rod);
            }
            if (physics is Dosimeter sensor)
            {
                var liquid = FindSlot(visual, "Dosimeter_green_");
                var view = root.AddComponent<DosimeterLiquidView>();
                Write(view, serialized =>
                {
                    Reference(serialized,"sensor",sensor);
                    Reference(serialized,"liquid",liquid.renderer);
                    serialized.FindProperty("materialSlot").intValue = liquid.index;
                });
                Write(sensor, serialized =>
                {
                    serialized.FindProperty("logHits").boolValue = false;
                    serialized.FindProperty("doseForFullColor").intValue = 80;
                });
            }

            var saved = PrefabUtility.SaveAsPrefabAsset(root,path);
            if (!saved)
                throw new InvalidOperationException("Не сохранился префаб " + path);
            return saved.GetComponent<LabEquipment>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void ConnectRodGlow(GameObject root, GraphiteRod rod)
    {
        var slot = FindSlot(root.transform, "RodWhite_light_is_green_");
        var view = root.AddComponent<RodGlowView>();
        Write(view, serialized =>
        {
            Reference(serialized,"rod",rod);
            Reference(serialized,"source",root.GetComponent<Emitter>());
            Reference(serialized,"indicator",slot.renderer);
            serialized.FindProperty("materialSlot").intValue = slot.index;
        });
    }

    private static (Renderer renderer, int index) FindSlot(Transform model, string prefix)
    {
        foreach (var renderer in model.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] && materials[i].name.StartsWith(prefix,StringComparison.Ordinal))
                    return (renderer,i);
        }
        throw new InvalidOperationException("Не найден слот материалов " + prefix);
    }

    private static GameObject InstantiateModel(string name, Transform parent)
    {
        string path = $"{Art}/{name}.fbx";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!asset)
            throw new FileNotFoundException(path);
        return (GameObject)PrefabUtility.InstantiatePrefab(asset,parent);
    }

    private static Vector3 Fit(GameObject model, Transform parent, bool nozzle, bool mirror)
    {
        var renderers = model.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        var size = bounds.size;
        var alignment = new GameObject("Model Alignment").transform;
        alignment.SetParent(parent,false);
        model.transform.SetParent(alignment,true);
        alignment.localScale = new Vector3(1 / size.x,1 / size.y,1 / size.z);
        Vector3 center = bounds.center;
        if (nozzle)
        {
            // Emitter.fbx is upright after rotation. The lens is above and ahead of the center of its stand.
            center.y = Mathf.Lerp(bounds.min.y, bounds.max.y, .6454f);
            center.z = Mathf.Lerp(bounds.min.z, bounds.max.z, .9376f);
        }
        if (mirror)
            center.z = Mathf.Lerp(bounds.min.z,bounds.max.z,.5f);
        alignment.localPosition = -Vector3.Scale(center, alignment.localScale);
        return Vector3.Scale(bounds.center - center, alignment.localScale);
    }

    private static void Populate(int index, LabEquipment[] prefabs, Mesh particle, Material primary, Material secondary,
        Material outline, Material lines, Material ghost, Material lid)
    {
        var world = new GameObject("World").transform;
        var gear = new GameObject("Equipment").transform;
        var interaction = new GameObject("Interaction").AddComponent<LabInteraction>();
        var manager = new GameObject("Simulation").AddComponent<SimulationManager>();
        var render = new GameObject("Render").AddComponent<ParticleInstanceRenderer>();
        var lab = manager.gameObject.AddComponent<LabScene>();
        Camera camera = CreateWorld(index, world);
        var source = Place(prefabs, gear, LabDevice.Emitter, "Источник", Vector3.zero);
        var sourcePhysics = (Emitter)source.Instrument;
        var markers = new List<(LabEquipment item,string label)>();
        string[] titles = { "Ослабление в бетоне", "Отражение, поле и коробка", "Газ и вторичная эмиссия" };
        string[] instructions =
        {
            "Сравни дозы перед блоками и за ними. Выдели блок и измени толщину или плотность.",
            "Луч отражается и поворачивает в поле магнита A. Сравни дозу в коробке при силе A = 2 и 0.",
            "Наблюдай, как газ замедляет луч, а стержень начинает излучать. Перемести экран в луч, чтобы прекратить подачу."
        };
        switch (index)
        {
            case 0:
                ConfigureEmitter(sourcePhysics,Emitter.EmissionMode.Cone,4,800,3.9f,4.2f);
                sourcePhysics.SetConeHalfAngle(25);
                Concrete(prefabs,gear,markers);
                break;
            case 1:
                ConfigureEmitter(sourcePhysics,Emitter.EmissionMode.Beam,4,20,4.8f,5.3f);
                Deflection(prefabs,gear,markers,lid);
                break;
            case 2:
                ConfigureEmitter(sourcePhysics,Emitter.EmissionMode.Beam,4,10,4.8f,5.2f);
                Secondary(prefabs,gear,markers);
                break;
        }
        foreach (Component component in gear.GetComponentsInChildren<Component>(true))
            if (PrefabUtility.IsPartOfPrefabInstance(component))
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);

        Write(render, serialized =>
        {
            Reference(serialized,"mesh",particle);
            Reference(serialized,"primaryMaterial",primary);
            Reference(serialized,"secondaryMaterial",secondary);
            serialized.FindProperty("diameter").floatValue = .11f;
        });
        Write(interaction, serialized =>
        {
            Reference(serialized,"view",camera);
            Reference(serialized,"equipment",gear);
            Reference(serialized,"outline",outline);
            Reference(serialized,"previewMaterial",ghost);
            Reference(serialized,"lineMaterial",lines);
            References(serialized,"prefabs",prefabs);
            serialized.FindProperty("table").rectValue = new Rect(-6.5f,-2,14.5f,13);
        });
        Write(lab, serialized =>
        {
            serialized.FindProperty("experimentName").stringValue = titles[index];
            serialized.FindProperty("instructions").stringValue = instructions[index];
            Reference(serialized,"mainCamera",camera);
            Reference(serialized,"equipment",gear);
            Reference(serialized,"controls",manager);
            Reference(serialized,"interaction",interaction);
            Reference(serialized,"render",render);
            Reference(serialized,"primary",source);
            References(serialized,"instruments",gear.GetComponentsInChildren<LabEquipment>());
            References(serialized,"readings",markers.Select(m => m.item.transform).ToArray());
            Strings(serialized,"readingLabels",markers.Select(m => m.label).ToArray());
            Strings(serialized,"scenes",SceneNames);
        });
        CreateUI(lab);
    }

    private static Camera CreateWorld(int index, Transform world)
    {
        var room = InstantiateModel("Room" + (index + 1), world);
        room.name = "Лаборатория Лизы";
        room.transform.localScale = Vector3.one * .9f;
        room.transform.localPosition = new Vector3(.6f,1.44f,3.6f);

        var camera = new GameObject("Main Camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
        camera.transform.SetParent(world,false);
        camera.tag = "MainCamera";
        Vector3 target = new Vector3(index == 1 ? 1.55f : 0,0,index == 2 ? 3 : 4.2f);
        Vector3 offset = new Vector3(5.7f,15f,-6.8f);
        camera.transform.SetPositionAndRotation(target + offset,Quaternion.LookRotation(-offset));
        camera.orthographic = true;
        camera.orthographicSize = index switch { 0 => 6.05f, 1 => 6.25f, _ => 5.45f };
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(12,23,34,255);
        camera.farClipPlane = 100f;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.60f,.68f,.77f);
        RenderSettings.reflectionIntensity = .25f;
        Light(world,"Ключевой свет",new Vector3(57,-35,0), new Color(1,.94f,.86f), 1.45f);
        Light(world,"Заполняющий свет",new Vector3(32,143,0),new Color(.58f,.79f,1),.68f);
        return camera;
    }

    private static void Light(Transform parent,string name,Vector3 angles,Color color,float intensity)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.SetParent(parent,false);
        light.transform.rotation = Quaternion.Euler(angles);
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
    }

    private static void CreateUI(LabScene lab)
    {
        var ui = new GameObject("UI");
        var canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.transform.SetParent(ui.transform,false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280,720);
        var events = new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
        events.transform.SetParent(ui.transform,false);
        events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        var hud = ui.AddComponent<LabHud>();
        Write(hud, serialized =>
        {
            Reference(serialized,"lab",lab);
            Reference(serialized,"canvas",canvas);
        });
    }

    private static void Concrete(LabEquipment[] prefabs, Transform parent, List<(LabEquipment,string)> markers)
    {
        float[] angles = { -18,0,18 };
        float[] depths = { .5f,1,2 };
        for (int i = 0; i < angles.Length; i++)
        {
            var rotation = Quaternion.Euler(0,angles[i],0);
            Vector3 direction = rotation * Vector3.forward;
            var block = Place(prefabs,parent,LabDevice.Concrete,$"Бетон {i + 1}",direction * 5,rotation);
            block.ApplySize(new Vector3(1.15f,2,depths[i]));
            markers.Add((block,$"Блок {i + 1}"));
            AddSensor(prefabs,parent,markers,$"До {i + 1}",direction * 3,.15f);
            AddSensor(prefabs,parent,markers,$"После {i + 1}",direction * 8,.4f);
        }
    }

    private static void Deflection(LabEquipment[] prefabs, Transform parent, List<(LabEquipment,string)> markers, Material glass)
    {
        Place(prefabs,parent,LabDevice.Mirror,"Зеркало",new Vector3(0,0,3),Quaternion.Euler(0,-45,0));
        var a = Place(prefabs,parent,LabDevice.Magnet,"Магнит A",new Vector3(5,0,3));
        markers.Add((a,"Магнит A"));
        var b = Place(prefabs,parent,LabDevice.Magnet,"Магнит B",new Vector3(-3,0,4));
        var c = Place(prefabs,parent,LabDevice.Magnet,"Магнит C",new Vector3(2,0,8));
        foreach (var magnet in new[] {b,c})
        {
            ((MagneticField)magnet.Instrument).SetStrength(0);
            ((MagneticField)magnet.Instrument).SetRadius(1);
            markers.Add((magnet,magnet.name));
        }

        AddSensor(prefabs,parent,markers,"Внутри коробки",new Vector3(5,0,7),.46f);
        var entry = Panel(prefabs,parent,"Входная панель",new Vector3(5,0,6),new Vector3(2.2f,1.8f,.15f),Quaternion.identity,LabDevice.Concrete);
        ((ConcreteWall)entry.Instrument).SetDensity(.55f);
        Panel(prefabs,parent,"Задняя стенка",new Vector3(5,0,8),new Vector3(2.2f,1.8f,.15f),Quaternion.identity);
        Panel(prefabs,parent,"Левая стенка",new Vector3(3.92f,0,7),new Vector3(2,1.8f,.15f),Quaternion.Euler(0,90,0));
        Panel(prefabs,parent,"Правая стенка",new Vector3(6.08f,0,7),new Vector3(2,1.8f,.15f),Quaternion.Euler(0,90,0));
        Panel(prefabs,parent,"Дно коробки",new Vector3(5,-.9f,7),new Vector3(2.2f,2.15f,.12f),Quaternion.Euler(90,0,0));
        var cover = Panel(prefabs,parent,"Прозрачная крышка",new Vector3(5,.9f,7),new Vector3(2.2f,2.15f,.12f),Quaternion.Euler(90,0,0));
        foreach (Renderer renderer in cover.Visual.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            Array.Fill(materials,glass);
            renderer.sharedMaterials = materials;
        }
    }

    private static LabEquipment Panel(LabEquipment[] prefabs, Transform parent, string name, Vector3 position,
        Vector3 size, Quaternion rotation, LabDevice kind = LabDevice.Solid)
    {
        var panel = Place(prefabs,parent,kind,name,position,rotation);
        panel.ApplySize(size);
        panel.LockInPlace();
        return panel;
    }

    private static void Secondary(LabEquipment[] prefabs, Transform parent, List<(LabEquipment,string)> markers)
    {
        var gas = Place(prefabs,parent,LabDevice.Gas,"Газовый замедлитель",new Vector3(0,0,2));
        var rod = Place(prefabs,parent,LabDevice.Rod,"Графитовый стержень",new Vector3(0,0,4));
        markers.Add((gas,"Газ"));
        markers.Add((rod,"Запас стержня"));
        AddSensor(prefabs,parent,markers,"Входная доза",new Vector3(0,0,.65f),.2f);
        AddSensor(prefabs,parent,markers,"Боковая доза",new Vector3(1.5f,0,4),.45f);
        var blocker = Place(prefabs,parent,LabDevice.Solid,"Экран перекрытия",new Vector3(-2.2f,0,.7f));
        blocker.ApplySize(new Vector3(1.3f,1.25f,.18f));
    }

    private static void AddSensor(LabEquipment[] prefabs, Transform parent, List<(LabEquipment,string)> markers,
        string label, Vector3 position, float radius)
    {
        var device = Place(prefabs,parent,LabDevice.Dosimeter,label,position);
        ((Dosimeter)device.Instrument).SetRadius(radius);
        device.ApplySize(device.Size * Mathf.Clamp(radius / .48f,.55f,1.2f));
        markers.Add((device,label));
    }

    private static LabEquipment Place(LabEquipment[] prefabs, Transform parent, LabDevice kind, string title,
        Vector3 position, Quaternion? rotation = null)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[(int)kind].gameObject,parent);
        instance.name = title;
        instance.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
        return instance.GetComponent<LabEquipment>();
    }

    private static void ConfigureEmitter(Emitter emitter,Emitter.EmissionMode mode,float speed,float rate,float min,float max)
    {
        emitter.SetEmissionMode(mode);
        emitter.SetInitialSpeed(speed);
        emitter.SetParticlesPerSecond(rate);
        emitter.SetLifetime(min,max);
        Write(emitter, serialized => serialized.FindProperty("mirrorLayers").intValue = LayerMask.GetMask("Mirror"));
    }

    private static Mesh ParticleMesh()
    {
        string path = Lab + "/Particle.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old)
            return old;
        var mesh = new Mesh
        {
            name = "Particle",
            vertices = new[] { Vector3.up*.5f,Vector3.down*.5f,Vector3.right*.5f,Vector3.forward*.5f,Vector3.left*.5f,Vector3.back*.5f },
            triangles = new[] {0,3,2,0,4,3,0,5,4,0,2,5,1,2,3,1,3,4,1,4,5,1,5,2}
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,path);
        return mesh;
    }

    private static Material Material(string name,Color color,string shader="Universal Render Pipeline/Unlit",
        bool transparent=false,bool instanced=false)
    {
        string path = $"{Lab}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material)
            return material;
        material = new Material(Shader.Find(shader)) {name=name,enableInstancing=instanced};
        material.SetColor("_BaseColor",color);
        if (transparent)
            LizaModelMaterials.MakeTransparent(material);
        AssetDatabase.CreateAsset(material,path);
        return material;
    }

    private static void Write(UnityEngine.Object value,Action<SerializedObject> configure)
    {
        var serialized = new SerializedObject(value);
        configure(serialized);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (PrefabUtility.IsPartOfPrefabInstance(value))
            PrefabUtility.RecordPrefabInstancePropertyModifications(value);
    }

    private static void Reference(SerializedObject serialized,string property,UnityEngine.Object value)
        => serialized.FindProperty(property).objectReferenceValue = value;

    private static void References(SerializedObject serialized,string property,IReadOnlyList<UnityEngine.Object> values)
    {
        var array = serialized.FindProperty(property);
        array.arraySize = values.Count;
        for (int i=0;i<values.Count;i++)
            array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void Strings(SerializedObject serialized,string property,IReadOnlyList<string> values)
    {
        var array = serialized.FindProperty(property);
        array.arraySize = values.Count;
        for (int i=0;i<values.Count;i++)
            array.GetArrayElementAtIndex(i).stringValue = values[i];
    }
}
