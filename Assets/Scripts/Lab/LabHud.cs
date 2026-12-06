using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class LabHud : MonoBehaviour, ILabDeviceFields
{
    [SerializeField] private LabScene lab;
    [SerializeField] private Canvas canvas;

    private static readonly Color Ink = new Color32(231, 249, 255, 255);
    private static readonly Color Subtle = new Color32(148, 198, 226, 255);
    private static readonly Color Panel = new Color32(7, 27, 47, 244);
    private static readonly Color Control = new Color32(17, 54, 82, 255);
    private static readonly Color Active = new Color32(23, 125, 163, 255);
    private static readonly Color Field = new Color32(5, 21, 40, 255);
    private const string PointerHint = "ЛКМ — выбрать и переместить   ·   Золотой — первичный поток   ·   Бирюзовый — вторичный поток";
    private readonly List<LabelOnWorld> worldLabels = new();
    private readonly List<(InputField field, Func<float> read)> visibleFields = new();
    private readonly Button[] speedButtons = new Button[3];
    private readonly float[] speeds = { .5f, 1f, 2f };
    private Font font;
    private GameObject root;
    private RectTransform parameters;
    private RectTransform markerLayer;
    private Text selectionTitle;
    private Text selectionInfo;
    private readonly Text[] telemetry = new Text[5];
    private Button runButton;
    private Text runText;
    private Text feedback;
    private Button delete;
    private WindowsLoadCounters loadCounters;
    private bool loading;
    private bool inverseSquare;
    private int frames;
    private double sampledAt;
    private double nextLoad;
    private string cpuLoad = "н/д";
    private string gpuLoad = "н/д";
    private int rowCount = 3;
    private float rowRadius = .5f;
    private float rowStep = 2;
    private float rowX = -3.5f;
    private float rowZ = 2;
    private float rowAngle;

    private sealed class LabelOnWorld
    {
        public Transform target;
        public Func<string> value;
        public Text text;
        public RectTransform frame;
    }

    private ISimulationControls Simulation => lab.Controls;
    internal bool InterfaceVisible => root.activeSelf;

    private void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        root = Rect(canvas.transform, "Интерфейс").gameObject;
        Place((RectTransform)root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        markerLayer = Rect(root.transform, "Показания на сцене");
        Place(markerLayer, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        TopPanel();
        LeftPanel();
        RightPanel();
        BottomPanel();
        for (int i = 0; i < lab.Readings.Length; i++)
            AddMarker(lab.Readings[i], lab.ReadingLabels[i]);
    }

    private void OnEnable()
    {
        lab.Interaction.SelectionChanged += OnSelection;
        lab.Interaction.PlacementChanged += OnPlacement;
        loadCounters = new WindowsLoadCounters();
        sampledAt = Time.unscaledTimeAsDouble;
        nextLoad = sampledAt + 1;
        frames = 0;
        OnSelection(lab.Interaction.Selected);
    }

    private void OnDisable()
    {
        lab.Interaction.SelectionChanged -= OnSelection;
        lab.Interaction.PlacementChanged -= OnPlacement;
        loadCounters?.Dispose();
        loadCounters = null;
    }

    private void Update()
    {
        if (Keyboard.current?.f1Key.wasPressedThisFrame == true)
            ToggleUi();
        if (loading)
            return;

        RefreshRunButton();
        frames++;
        double now = Time.unscaledTimeAsDouble;
        double elapsed = now - sampledAt;
        if (elapsed < .25)
            return;

        if (now >= nextLoad)
        {
            var (cpu, gpu) = loadCounters.Read();
            cpuLoad = Percent(cpu);
            gpuLoad = Percent(gpu);
            nextLoad = now + 1;
        }

        for (int i = 0; i < speedButtons.Length; i++)
            speedButtons[i].image.color = speeds[i] == Simulation.SimulationSpeed ? Active : Control;
        telemetry[0].text = $"{frames / elapsed:0}";
        telemetry[1].text = cpuLoad;
        telemetry[2].text = gpuLoad;
        telemetry[3].text = Simulation.ActiveParticleCount.ToString();
        telemetry[4].text = Simulation.ActiveObjectCount.ToString();
        frames = 0;
        sampledAt = now;
        var selection = lab.Interaction.Selected;
        if (selection)
        {
            selectionInfo.text = selection.Readout();
            foreach (var (field, read) in visibleFields)
            {
                if (!field.isFocused)
                    field.SetTextWithoutNotify(Format(read()));
            }
        }

        foreach (LabelOnWorld marker in worldLabels)
        {
            if (marker.target && marker.target.gameObject.activeInHierarchy)
                marker.text.text = marker.value();
        }
    }

    private static string Percent(double? value) => value.HasValue ? $"{value.Value:0}%" : "н/д";

    private void LateUpdate()
    {
        foreach (LabelOnWorld marker in worldLabels)
        {
            if (!marker.target)
            {
                marker.frame.gameObject.SetActive(false);
                continue;
            }
            Vector3 viewport = lab.MainCamera.WorldToViewportPoint(marker.target.position + Vector3.up * .6f);
            bool visible = marker.target.gameObject.activeInHierarchy && viewport.z > 0 &&
                viewport.x is > .15f and < .80f && viewport.y is > .16f and < .86f;
            marker.frame.gameObject.SetActive(visible);
            if (visible)
            {
                var area = markerLayer.rect.size;
                float width = Mathf.Clamp(marker.text.preferredWidth + 18f, 42f, 180f);
                if (!Mathf.Approximately(marker.frame.sizeDelta.x, width))
                    marker.frame.sizeDelta = new Vector2(width, 21);
                float x = Mathf.Clamp(viewport.x * area.x, 192f + width * .5f, area.x - 252f - width * .5f);
                marker.frame.anchoredPosition = new Vector2(x, viewport.y * area.y);
            }
        }
    }

    private void AddMarker(Transform target, string label)
    {
        var device = target.GetComponent<LabEquipment>();
        var frame = Box(markerLayer, label, new Color32(9, 35, 57, 222), HudFrameStyle.Marker);
        frame.GetComponent<Image>().raycastTarget = false;
        Place(frame, Vector2.zero, Vector2.zero, new Vector2(-60,-10),new Vector2(60,11));
        var labelText = Label(frame, label, 12, Ink, TextAnchor.MiddleCenter);
        labelText.fontStyle = FontStyle.Bold;
        Place(labelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(6,0), new Vector2(-6,0));
        worldLabels.Add(new LabelOnWorld
        {
            target = target,
            text = labelText,
            frame = frame,
            value = () => device ? device.MarkerText(label) : label
        });
    }

    private void TopPanel()
    {
        var top = Box(root.transform, "Панель опыта", Panel);
        Place(top, new Vector2(0,1), Vector2.one, new Vector2(14,-102), new Vector2(-14,-14));
        var title = Label(top, lab.ExperimentName, 26, Ink);
        title.fontStyle = FontStyle.Bold;
        Place(title.rectTransform, Vector2.up, Vector2.one, new Vector2(18,-42), new Vector2(-125,-7));
        var hide = Button(top, "Скрыть · F1", ToggleUi);
        Place((RectTransform)hide.transform, Vector2.one, Vector2.one, new Vector2(-114,-38), new Vector2(-12,-9));
        var bar = Rect(top, "Действия");
        Place(bar, Vector2.zero, Vector2.right, new Vector2(14,9), new Vector2(-14,40));
        var layout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 6;
        layout.childForceExpandHeight = true;
        layout.childForceExpandWidth = false;
        string[] names = { "1 · Бетон", "2 · Зеркало и поле", "3 · Эмиссия" };
        for (int i = 0; i < lab.Scenes.Length; i++)
        {
            string scene = lab.Scenes[i];
            var next = Button(bar, names[i], () => ChangeScene(scene), 142);
            if (scene == gameObject.scene.name)
                next.image.color = Active;
        }
        runButton = Button(bar, "Начать", ToggleSimulation, 112);
        runText = runButton.GetComponentInChildren<Text>();
        RefreshRunButton();
        for (int i = 0; i < speeds.Length; i++)
        {
            float speed = speeds[i];
            speedButtons[i] = Button(bar, $"{speed:0.#}×", () => SetSpeed(speed), 52);
        }
        Button(bar, "Сбросить опыт", () => Simulation.ResetSimulation(), 118);
        Button(bar, "Вернуть расстановку", () => ChangeScene(gameObject.scene.name), 160);
    }

    private void LeftPanel()
    {
        var left = Box(root.transform, "Инструменты", Panel);
        Place(left, new Vector2(0,0), new Vector2(0,1), new Vector2(14,98),new Vector2(192,-114));
        var items = Rect(left, "Приборы");
        Place(items, Vector2.zero,Vector2.one,new Vector2(9,12),new Vector2(-9,-10));
        Vertical(items, 4);
        Layout(Label(items, "Оборудование", 17, Ink).gameObject, 26);
        foreach (LabDevice device in Enum.GetValues(typeof(LabDevice)))
        {
            var item = Button(items, LabEquipment.DisplayName(device), () => lab.Interaction.BeginPlacement(device), leftAligned: true);
            Layout(item.gameObject, 29);
        }
        Layout(Button(items, "Настроить источник", () =>
        {
            lab.Interaction.CancelPlacement();
            lab.Interaction.Select(lab.Primary);
        }).gameObject, 30);
        Layout(Button(items, "Ряд дозиметров", OpenRow).gameObject, 30);
        Layout(Button(items, "Опыт 2 / 4 / 8", ConfigureInverseSquare).gameObject, 30);
    }

    private void RightPanel()
    {
        var panel = Box(root.transform, "Параметры", Panel);
        Place(panel, new Vector2(1,0), Vector2.one,new Vector2(-252,98),new Vector2(-14,-114));
        selectionTitle = Label(panel, "", 18, Ink);
        selectionTitle.fontStyle = FontStyle.Bold;
        Place(selectionTitle.rectTransform, Vector2.up,Vector2.one,new Vector2(12,-39),new Vector2(-9,-8));
        selectionInfo = Label(panel, "", 14, Subtle, TextAnchor.UpperLeft);
        selectionInfo.verticalOverflow = VerticalWrapMode.Overflow;
        Place(selectionInfo.rectTransform, Vector2.up,Vector2.one,new Vector2(14,-120),new Vector2(-12,-43));
        var viewport = Rect(panel, "Прокрутка");
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        Place(viewport,Vector2.zero,Vector2.one,new Vector2(12,52),new Vector2(-12,-136));
        parameters = Rect(viewport, "Поля");
        Place(parameters,Vector2.up,Vector2.one,Vector2.zero,Vector2.zero);
        parameters.pivot = Vector2.up;
        Vertical(parameters,5);
        parameters.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = parameters;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 22;
        delete = Button(panel, "Удалить прибор", lab.Interaction.DeleteSelected);
        Place((RectTransform)delete.transform,Vector2.zero,Vector2.right,new Vector2(12,10),new Vector2(-12,42));
    }

    private void BottomPanel()
    {
        var bottom = Box(root.transform, "Статистика", Panel);
        Place(bottom, Vector2.zero, Vector2.right, new Vector2(14,14), new Vector2(-14,87));
        var readouts = Rect(bottom, "Телеметрия");
        Place(readouts, Vector2.zero, Vector2.right, new Vector2(15,26), new Vector2(-208,66));
        var layout = readouts.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 8;
        layout.childForceExpandHeight = true;

        string[] names = { "FPS", "CPU ПК", "GPU МАКС.", "ЧАСТИЦЫ", "ПРИБОРЫ" };
        for (int i = 0; i < names.Length; i++)
        {
            var field = Box(readouts, names[i], Field, HudFrameStyle.Field);
            var name = Label(field, names[i], 10, Subtle);
            var value = Label(field, "н/д", 19, Ink, TextAnchor.MiddleRight);
            value.fontStyle = FontStyle.Bold;
            Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(9,0), new Vector2(-60,0));
            Place(value.rectTransform, Vector2.zero, Vector2.one, new Vector2(57,0), new Vector2(-9,0));
            name.raycastTarget = false;
            telemetry[i] = value;
        }

        feedback = Label(bottom, PointerHint, 12, Subtle);
        Place(feedback.rectTransform, Vector2.zero, Vector2.right, new Vector2(17,3),new Vector2(-200,24));
        var legend = Label(bottom, "НАКОПЛЕННАЯ ДОЗА", 11, Subtle, TextAnchor.MiddleCenter);
        Place(legend.rectTransform, Vector2.right, Vector2.right, new Vector2(-195,41),new Vector2(-11,62));
        var colors = new[]
        {
            new Color32(137,146,156,255), new Color32(57,203,114,255),
            new Color32(255,213,74,255), new Color32(240,68,56,255)
        };
        for (int i = 0; i < colors.Length; i++)
        {
            var swatch = Rect(bottom, "Цвет дозы");
            var image = swatch.gameObject.AddComponent<Image>();
            image.color = colors[i];
            image.raycastTarget = false;
            float x = -173 + i * 36;
            Place(swatch, Vector2.right, Vector2.right, new Vector2(x,23), new Vector2(x + 32,33));
        }
    }
    private void ToggleSimulation()
    {
        if (Simulation.IsPaused)
            Simulation.ResumeSimulation();
        else
            Simulation.PauseSimulation();
        RefreshRunButton();
    }

    private void RefreshRunButton()
    {
        runText.text = !Simulation.HasStarted ? "Начать" : Simulation.IsPaused ? "Продолжить" : "Пауза";
        runButton.image.color = Simulation.HasStarted ? Control : Active;
        runText.color = Simulation.HasStarted && Simulation.IsPaused ? new Color32(255,212,103,255) : Ink;
    }

    private void SetSpeed(float value)
    {
        Simulation.SetSimulationSpeed(value);
        for (int i = 0; i < speedButtons.Length; i++)
            speedButtons[i].image.color = speeds[i] == value ? Active : Control;
    }

    internal void ToggleUi()
    {
        lab.Interaction.CancelPlacement();
        root.SetActive(!root.activeSelf);
    }

    private void ChangeScene(string scene)
    {
        if (loading)
            return;
        loading = true;
        lab.Interaction.CancelPlacement();
        root.SetActive(false);
        SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
    }

    private void OnPlacement(bool active)
    {
        feedback.text = active ? "ЛКМ — поставить. ПКМ или Esc — отменить." : PointerHint;
    }

    private void OnSelection(LabEquipment item)
    {
        ClearFields();
        delete.gameObject.SetActive(item && item.Movable);
        selectionTitle.text = item ? item.name : "Задача опыта";
        selectionInfo.text = item ? item.Readout() : lab.Instructions;
        if (item)
            item.Describe(this);
    }

    public void RefreshFields() => OnSelection(lab.Interaction.Selected);

    private void ClearFields()
    {
        visibleFields.Clear();
        for (int i = parameters.childCount - 1; i >= 0; i--)
        {
            var previous = parameters.GetChild(i).gameObject;
            previous.SetActive(false);
            Destroy(previous);
        }
        parameters.anchoredPosition = Vector2.zero;
    }

    private void OpenRow()
    {
        lab.Interaction.CancelPlacement();
        lab.Interaction.Select(null);
        ClearFields();
        selectionTitle.text = "Ряд дозиметров";
        selectionInfo.text = "Позиции отсчитываются от первой колбы. Сброс опыта обнуляет накопленную дозу.";
        AddNumber("Количество", () => rowCount, value => rowCount = (int)value, 0, 30, true);
        Number("Радиус, ед.", () => rowRadius, value => rowRadius = value, .01f, 5);
        Number("Шаг, ед.", () => rowStep, value => rowStep = value, .01f, 10);
        Number("Первый X, ед.", () => rowX, value => rowX = value, -20, 20);
        Number("Первый Z, ед.", () => rowZ, value => rowZ = value, -20, 20);
        Number("Направление, °", () => rowAngle, value => rowAngle = value, -360, 360);
        Action("Применить", () => feedback.text = lab.Interaction.ApplyRow(rowCount,rowRadius,rowStep,new Vector2(rowX,rowZ),rowAngle));
    }

    internal void ConfigureInverseSquare()
    {
        if (inverseSquare)
        {
            ChangeScene(gameObject.scene.name);
            return;
        }
        inverseSquare = true;
        foreach (LabEquipment sensor in lab.PrepareInverseSquare())
            AddMarker(sensor.transform,sensor.name);
        lab.Interaction.Select(lab.Primary);
        feedback.text = "Обратные квадраты: сравни дозы на 2 / 4 / 8. Вернуть расстановку — вернуть опыт.";
    }

    public void Number(string label, Func<float> get, Action<float> set, float min, float max)
        => AddNumber(label,get,set,min,max,false);

    private void AddNumber(string label, Func<float> get, Action<float> set, float min, float max, bool whole)
    {
        var line = Rect(parameters, label);
        Layout(line.gameObject, 30);
        var text = Label(line, label, 13, Ink);
        Place(text.rectTransform,Vector2.zero,Vector2.one,Vector2.zero,new Vector2(-88,0));
        var inputBox = Box(line, "Значение", Field, HudFrameStyle.Field);
        Place(inputBox,Vector2.right,Vector2.one,new Vector2(-85,0),Vector2.zero);
        var input = inputBox.gameObject.AddComponent<InputField>();
        input.targetGraphic = inputBox.GetComponent<Image>();
        input.textComponent = Label(inputBox, "", 14, Ink, TextAnchor.MiddleCenter);
        input.characterLimit = 12;
        var fieldColors = input.colors;
        fieldColors.highlightedColor = new Color32(164,224,255,255);
        fieldColors.selectedColor = new Color32(142,216,252,255);
        input.colors = fieldColors;
        input.customCaretColor = true;
        input.caretColor = new Color32(111,227,255,255);
        Place(input.textComponent.rectTransform,Vector2.zero,Vector2.one,new Vector2(4,0),new Vector2(-4,0));
        input.text = Format(get());
        input.onEndEdit.AddListener(value =>
        {
            if (float.TryParse(value.Trim().Replace(',','.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                && float.IsFinite(number) && number >= min && number <= max && (!whole || number == Mathf.Floor(number)))
                set(number);
            else
                feedback.text = $"{label}  ·  допустимо от {Format(min)} до {Format(max)}.";
            input.SetTextWithoutNotify(Format(get()));
        });
        visibleFields.Add((input, get));
    }

    public void Choice(string label, string[] values, int initial, Action<int> set)
    {
        Layout(Label(parameters,label,13,Subtle).gameObject,20);
        var line = Rect(parameters,"Режимы");
        Layout(line.gameObject,31);
        var group = line.gameObject.AddComponent<HorizontalLayoutGroup>();
        group.spacing = 4;
        for (int i = 0; i < values.Length; i++)
        {
            int choice = i;
            var button = Button(line,values[i],() => set(choice));
            if (i == initial)
                button.image.color = Active;
        }
    }

    public void Action(string label, System.Action action) => Layout(Button(parameters,label,action).gameObject,32);

    private static string Format(float value) => value.ToString("0.###", CultureInfo.GetCultureInfo("ru-RU"));

    private static void Vertical(RectTransform rect, float spacing)
    {
        var stack = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.spacing = spacing;
        stack.childForceExpandHeight = false;
        stack.childForceExpandWidth = true;
    }

    private Button Button(Transform parent, string text, Action action, float width = -1, bool leftAligned = false)
    {
        var item = Box(parent, text, Control, HudFrameStyle.Button);
        var button = item.gameObject.AddComponent<Button>();
        button.targetGraphic = item.GetComponent<Image>();
        var colors = button.colors;
        colors.highlightedColor = new Color32(162,222,255,255);
        colors.pressedColor = new Color32(103,197,229,255);
        colors.selectedColor = new Color32(189,236,255,255);
        button.colors = colors;
        var caption = Label(item, text, leftAligned ? 12 : 13, Ink,
            leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
        caption.fontStyle = leftAligned ? FontStyle.Normal : FontStyle.Bold;
        Place(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(leftAligned ? 11 : 4,0),new Vector2(-5,0));
        button.onClick.AddListener(() => action());
        if (width > 0)
            item.gameObject.AddComponent<LayoutElement>().preferredWidth = width;
        return button;
    }

    private static void Layout(GameObject item, float height) => item.AddComponent<LayoutElement>().preferredHeight = height;

    private Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        var rect = Rect(parent,"Текст");
        var label = rect.gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.text = text;
        label.alignment = anchor;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform Box(Transform parent, string name, Color color, HudFrameStyle style = HudFrameStyle.Panel)
    {
        var rect = Rect(parent,name);
        var frame = rect.gameObject.AddComponent<HudFrame>();
        frame.SetStyle(style);
        frame.color = color;
        return rect;
    }

    private static RectTransform Rect(Transform parent, string name)
    {
        var item = new GameObject(name,typeof(RectTransform));
        var rect = (RectTransform)item.transform;
        rect.SetParent(parent,false);
        return rect;
    }

    private static void Place(RectTransform rect,Vector2 min,Vector2 max,Vector2 offsetMin,Vector2 offsetMax)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
