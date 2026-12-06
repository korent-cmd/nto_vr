using UnityEngine;
using UnityEngine.UI;

internal enum HudFrameStyle { Panel, Button, Field, Marker }

[AddComponentMenu("")]
internal sealed class HudFrame : Image
{
    private static readonly Color Cyan = new Color32(117, 222, 255, 255);
    private static readonly Color Edge = new Color32(68, 157, 201, 255);
    private readonly Vector2[] outline = new Vector2[8];
    private readonly Vector2[] inset = new Vector2[8];
    private HudFrameStyle style;

    public void SetStyle(HudFrameStyle value)
    {
        style = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = GetPixelAdjustedRect();
        if (bounds.width < 4 || bounds.height < 4)
            return;

        bool panel = style == HudFrameStyle.Panel;
        float chamfer = Mathf.Min(panel ? 15f : 6f, Mathf.Min(bounds.width, bounds.height) * .25f);
        MakeOutline(outline, bounds, chamfer);
        MakeOutline(inset, new Rect(bounds.x + 1, bounds.y + 1, bounds.width - 2, bounds.height - 2), chamfer - .5f);

        Color lower = Color.Lerp(color, new Color(.012f, .035f, .072f, color.a), panel ? .53f : .28f);
        Color upper = Color.Lerp(color, new Color(.12f, .39f, .62f, color.a), panel ? .1f : .08f);
        Color border = Edge;
        border.a = panel ? .67f : style == HudFrameStyle.Marker ? .68f : .48f;

        for (int i = 0; i < inset.Length; i++)
            Put(mesh, inset[i], Color.Lerp(lower, upper, Mathf.InverseLerp(bounds.yMin, bounds.yMax, inset[i].y)));
        for (int i = 1; i < inset.Length - 1; i++)
            mesh.AddTriangle(0, i, i + 1);

        for (int i = 0; i < outline.Length; i++)
        {
            int next = (i + 1) % outline.Length;
            Quad(mesh, outline[i], outline[next], inset[next], inset[i], border);
        }

        Color accent = Cyan;
        accent.a = panel ? .88f : .72f;
        float length = Mathf.Min(bounds.width * .26f, panel ? 66 : 17);
        float thickness = panel ? 2f : 1.25f;
        float x = bounds.xMin + chamfer;
        float y = bounds.yMax;
        Quad(mesh, new Vector2(x, y), new Vector2(x + length, y),
            new Vector2(x + length - thickness * 2, y - thickness), new Vector2(x - thickness, y - thickness), accent);
        if (panel)
        {
            x = bounds.xMax - chamfer;
            y = bounds.yMin;
            Quad(mesh, new Vector2(x, y), new Vector2(x - length, y),
                new Vector2(x - length + 4, y + 2), new Vector2(x + 2, y + 2), accent);
        }
    }

    private static void MakeOutline(Vector2[] points, Rect r, float cut)
    {
        points[0] = new Vector2(r.xMin + cut, r.yMin);
        points[1] = new Vector2(r.xMax - cut, r.yMin);
        points[2] = new Vector2(r.xMax, r.yMin + cut);
        points[3] = new Vector2(r.xMax, r.yMax - cut);
        points[4] = new Vector2(r.xMax - cut, r.yMax);
        points[5] = new Vector2(r.xMin + cut, r.yMax);
        points[6] = new Vector2(r.xMin, r.yMax - cut);
        points[7] = new Vector2(r.xMin, r.yMin + cut);
    }

    private static void Put(VertexHelper mesh, Vector2 point, Color color)
        => mesh.AddVert(point, color, Vector2.zero);

    private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        int start = mesh.currentVertCount;
        Put(mesh, a, color);
        Put(mesh, b, color);
        Put(mesh, c, color);
        Put(mesh, d, color);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start, start + 2, start + 3);
    }
}
