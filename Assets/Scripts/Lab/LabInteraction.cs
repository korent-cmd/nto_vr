using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

public sealed class LabInteraction : MonoBehaviour
{
    [SerializeField] private Camera view;
    [SerializeField] private Transform equipment;
    [SerializeField] private LabEquipment[] prefabs;
    [SerializeField] private Material outline;
    [SerializeField] private Material previewMaterial;
    [SerializeField] private Material lineMaterial;
    [SerializeField] private Rect table = new Rect(-6f, -2f, 12f, 13f);
    [SerializeField] private float equipmentY;

    private readonly List<RaycastResult> uiHits = new();
    private readonly RaycastHit[] equipmentHits = new RaycastHit[40];
    private readonly List<LabEquipment> row = new();
    private readonly Vector3[] ringPoints = new Vector3[64];
    private readonly LineRenderer[] circles = new LineRenderer[3];
    private MeshFilter[] selectionMeshes = Array.Empty<MeshFilter>();
    private LineRenderer direction;
    private LabEquipment selected;
    private LabEquipment pending;
    private GameObject preview;
    private LabEquipment dragTarget;
    private Vector3 grabOffset;
    private Plane dragPlane;
    private Vector2 pressedAt;
    private bool moving;
    private InputAction pointerPress;
    private Vector2? pressPosition;

    public LabEquipment Selected => selected;
    public event Action<LabEquipment> SelectionChanged;
    public event Action<bool> PlacementChanged;

    private void Awake()
    {
        for (int i = 0; i < circles.Length; i++)
            circles[i] = AddLine("Граница поля", true, ringPoints.Length);
        direction = AddLine("Направление", false, 5);
    }

    private void OnEnable()
    {
        pointerPress ??= new InputAction("Equipment pointer press", InputActionType.Button, "<Mouse>/leftButton");
        pointerPress.performed += CapturePress;
        pointerPress.Enable();
    }

    private void OnDisable()
    {
        pointerPress.performed -= CapturePress;
        pointerPress.Disable();
        pressPosition = null;
        dragTarget = null;
    }

    private void OnDestroy() => pointerPress?.Dispose();

    private void CapturePress(InputAction.CallbackContext context)
    {
        if (context.control.device is Mouse mouse)
            pressPosition = mouse.position.ReadValue();
    }

    private LineRenderer AddLine(string label, bool loop, int count)
    {
        var item = new GameObject(label);
        item.transform.SetParent(transform, false);
        var line = item.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMaterial;
        line.positionCount = count;
        line.loop = loop;
        line.widthMultiplier = 0.025f;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    private void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null)
            return;

        Vector2 pointer = mouse.position.ReadValue();
        Vector2? click = pressPosition;
        pressPosition = null;
        var ray = view.ScreenPointToRay(pointer);
        var keyboard = Keyboard.current;
        if (preview)
        {
            if (mouse.rightButton.wasPressedThisFrame || keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                CancelPlacement();
                return;
            }

            var plane = new Plane(Vector3.up, Vector3.up * equipmentY);
            bool onTable = plane.Raycast(ray, out float distance);
            Vector3 point = onTable ? ray.GetPoint(distance) : Vector3.zero;
            onTable = onTable && table.Contains(new Vector2(point.x, point.z));
            preview.SetActive(onTable);
            if (onTable)
            {
                preview.transform.position = Constrain(point, pending.SelectionBounds.size * 0.5f);
                if (click is Vector2 clicked && !OverUi(clicked))
                {
                    var created = Spawn(pending.Kind, preview.transform.position, Quaternion.identity);
                    CancelPlacement();
                    Select(created);
                }
            }
            return;
        }

        if (click is Vector2 press && !OverUi(press))
        {
            Physics.SyncTransforms();
            Ray pressRay = view.ScreenPointToRay(press);
            LabEquipment hitItem = Pick(pressRay);
            Select(hitItem);
            if (hitItem && hitItem.Movable)
            {
                dragTarget = hitItem;
                pressedAt = press;
                dragPlane = new Plane(Vector3.up, hitItem.transform.position);
                dragPlane.Raycast(pressRay, out float distance);
                grabOffset = hitItem.transform.position - pressRay.GetPoint(distance);
                moving = false;
            }
        }

        if (dragTarget)
        {
            moving |= (pointer - pressedAt).sqrMagnitude >= 25f;
            if (moving && dragPlane.Raycast(ray, out float distance))
                dragTarget.transform.position = Constrain(ray.GetPoint(distance) + grabOffset, dragTarget.SelectionBounds.bounds.extents);
            if (!mouse.leftButton.isPressed)
                dragTarget = null;
        }
    }
    private LabEquipment Pick(Ray ray)
    {
        int hitCount = Physics.RaycastNonAlloc(ray,equipmentHits,120f,~0,QueryTriggerInteraction.Collide);
        LabEquipment movable = null;
        LabEquipment fixedItem = null;
        float closestMovable = float.PositiveInfinity;
        float closestFixed = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = equipmentHits[i];
            var item = hit.collider.GetComponentInParent<LabEquipment>();
            if (!item)
                continue;
            if (item.Movable && hit.distance < closestMovable)
            {
                closestMovable = hit.distance;
                movable = item;
            }
            if (!item.Movable && hit.distance < closestFixed)
            {
                closestFixed = hit.distance;
                fixedItem = item;
            }
        }
        return movable ? movable : fixedItem;
    }

    private bool OverUi(Vector2 pointer)
    {
        var events = EventSystem.current;
        if (!events)
            return false;

        var data = new PointerEventData(events) { position = pointer };
        uiHits.Clear();
        events.RaycastAll(data, uiHits);
        return uiHits.Count > 0;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
            dragTarget = null;
    }

    private void LateUpdate()
    {
        foreach (LineRenderer line in circles)
            line.enabled = false;
        direction.enabled = false;
        if (!selected)
            return;

        var render = new RenderParams(outline) { camera = view, shadowCastingMode = ShadowCastingMode.Off };
        foreach (MeshFilter filter in selectionMeshes)
        {
            if (!filter || !filter.gameObject.activeInHierarchy || !filter.sharedMesh)
                continue;
            for (int submesh = 0; submesh < filter.sharedMesh.subMeshCount; submesh++)
                Graphics.RenderMesh(render, filter.sharedMesh, submesh, filter.transform.localToWorldMatrix);
        }

        if (selected.Instrument is SphereZone sphere)
            DrawSphere(sphere.transform.position, sphere.Radius);

        if (selected.Instrument is MagneticField field && field.Strength != 0)
            Arrow(field.transform.position, field.transform.up * Mathf.Sign(field.Strength), field.Radius);
        if (selected.Kind is LabDevice.Emitter or LabDevice.Mirror)
            Arrow(selected.transform.position, selected.transform.forward, 1.35f);
    }

    private void DrawSphere(Vector3 center, float radius)
    {
        for (int axis = 0; axis < circles.Length; axis++)
        {
            for (int i = 0; i < ringPoints.Length; i++)
            {
                float a = i * Mathf.PI * 2f / ringPoints.Length;
                Vector3 offset = Vector3.zero;
                offset[(axis + 1) % 3] = Mathf.Cos(a) * radius;
                offset[(axis + 2) % 3] = Mathf.Sin(a) * radius;
                ringPoints[i] = center + offset;
            }
            circles[axis].enabled = true;
            circles[axis].SetPositions(ringPoints);
        }
    }

    private void Arrow(Vector3 start, Vector3 heading, float length)
    {
        Vector3 end = start + heading * length;
        Vector3 perpendicular = Vector3.Cross(heading, view.transform.forward).normalized * .13f;
        direction.enabled = true;
        direction.SetPosition(0, start);
        direction.SetPosition(1, end);
        direction.SetPosition(2, end - heading * .23f + perpendicular);
        direction.SetPosition(3, end);
        direction.SetPosition(4, end - heading * .23f - perpendicular);
    }

    public void Select(LabEquipment item)
    {
        if (selected == item)
            return;
        selected = item;
        selectionMeshes = item ? item.Visual.GetComponentsInChildren<MeshFilter>() : Array.Empty<MeshFilter>();
        SelectionChanged?.Invoke(selected);
    }

    public void BeginPlacement(LabDevice device)
    {
        CancelPlacement();
        pending = prefabs[(int)device];
        preview = Instantiate(pending.Visual.gameObject, transform);
        foreach (Renderer renderer in preview.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            Array.Fill(materials, previewMaterial);
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        preview.SetActive(false);
        PlacementChanged?.Invoke(true);
    }

    public void CancelPlacement()
    {
        dragTarget = null;
        if (!preview)
            return;
        preview.SetActive(false);
        Destroy(preview);
        preview = null;
        pending = null;
        PlacementChanged?.Invoke(false);
    }
    public void DeleteSelected()
    {
        if (!selected || !selected.Movable)
            return;
        var item = selected;
        Select(null);
        row.Remove(item);
        Delete(item);
    }

    private static void Delete(LabEquipment item)
    {
        item.gameObject.SetActive(false);
        Destroy(item.gameObject);
    }

    internal LabEquipment Spawn(LabDevice kind, Vector3 position, Quaternion rotation)
    {
        var item = Instantiate(prefabs[(int)kind], position, rotation, equipment);
        item.name = LabEquipment.DisplayName(kind);
        return item;
    }

    public string ApplyRow(int count, float radius, float step, Vector2 start, float angle)
    {
        float theta = angle * Mathf.Deg2Rad;
        var heading = new Vector2(Mathf.Sin(theta), Mathf.Cos(theta));
        Vector2 end = start + heading * step * (count - 1);
        if (count > 0 && (!ContainsCircle(start, radius) || !ContainsCircle(end, radius)))
            return "Ряд выходит за стол.";

        while (row.Count > count)
        {
            var last = row[^1];
            if (last == selected)
                Select(null);
            row.RemoveAt(row.Count - 1);
            Delete(last);
        }

        for (int i = 0; i < count; i++)
        {
            var point = start + heading * step * i;
            var position = new Vector3(point.x, equipmentY, point.y);
            if (i == row.Count)
                row.Add(Spawn(LabDevice.Dosimeter, position, Quaternion.identity));
            var item = row[i];
            item.name = $"Ряд · {i + 1}";
            item.transform.position = position;
            ((Dosimeter)item.Instrument).SetRadius(radius);
        }

        return count > 1 && step < 2 * radius ? "Ряд готов. Зоны пересекаются." : $"Дозиметров в ряду: {count}";
    }

    private bool ContainsCircle(Vector2 position, float radius)
    {
        return table.Contains(position - Vector2.one * radius) && table.Contains(position + Vector2.one * radius);
    }

    private Vector3 Constrain(Vector3 position, Vector3 extents)
    {
        float dx = Mathf.Min(extents.x, table.width * .5f);
        float dz = Mathf.Min(extents.z, table.height * .5f);
        position.x = Mathf.Clamp(position.x, table.xMin + dx, table.xMax - dx);
        position.z = Mathf.Clamp(position.z, table.yMin + dz, table.yMax - dz);
        return position;
    }
}
