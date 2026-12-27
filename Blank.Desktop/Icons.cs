// Single line weight and a 24 unit grid for all editor pictograms.
sealed class Glyph : Control
{
    static readonly Dictionary<string, string> paths = new()
    {
        ["settings"] = "M3,7 H6 M12,7 H21 M3,17 H12 M18,17 H21 M6,7 A3,3 0 1 0 12,7 A3,3 0 1 0 6,7 M12,17 A3,3 0 1 0 18,17 A3,3 0 1 0 12,17",
        ["alert"] = "M3,12 A9,9 0 1 0 21,12 A9,9 0 1 0 3,12 M12,7 V13 M12,16 V16.5",
        ["select"] = "M4,3 L20,12 13,13 10,20 Z",
        ["hand"] = "M7,12 V6 A1.6,1.6 0 0 1 10.2,6 V11 V3.6 A1.6,1.6 0 0 1 13.4,3.6 V11 V5 A1.6,1.6 0 0 1 16.6,5 V12 V8 A1.6,1.6 0 0 1 19.8,8 V15 Q19.8,22 13,22 Q9,22 6,18 L2.5,12 Q2,9 5,10 L7,12 Z",
        ["text"] = "M4,7 V4 H20 V7 M12,4 V20 M8,20 H16",
        ["sticky"] = "M5,3 H19 Q21,3 21,5 V14 L14,21 H5 Q3,21 3,19 V5 Q3,3 5,3 Z M14,21 V16 Q14,14 16,14 H21",
        ["rect"] = "M5,4 H19 Q21,4 21,6 V18 Q21,20 19,20 H5 Q3,20 3,18 V6 Q3,4 5,4 Z",
        ["ellipse"] = "M3,12 A9,9 0 1 1 21,12 A9,9 0 1 1 3,12 Z",
        ["frame"] = "M3,7 H21 M3,17 H21 M7,3 V21 M17,3 V21",
        ["edge"] = "M4,20 L20,4 M9,4 H20 V15",
        ["line"] = "M4,20 L20,4",
        ["pen"] = "M3,21 L4,16 17,3 Q18,2 19,3 L21,5 Q22,6 21,7 L8,20 Z M14,6 L18,10",
        ["file"] = "M5,3 H19 Q21,3 21,5 V19 Q21,21 19,21 H5 Q3,21 3,19 V5 Q3,3 5,3 Z M3,17 L9,11 13,15 16,12 21,17 M13,8 A1.5,1.5 0 1 0 16,8 A1.5,1.5 0 1 0 13,8",
        ["note"] = "M6,2 H14 L20,8 V20 Q20,22 18,22 H6 Q4,22 4,20 V4 Q4,2 6,2 Z M14,2 V8 H20 M8,12 H16 M8,16 H14",
        ["url"] = "M10,8 L14,4 A4.25,4.25 0 0 1 20,10 L16,14 M8,10 L4,14 A4.25,4.25 0 0 0 10,20 L14,16 M8.5,15.5 L15.5,8.5",
        ["board"] = "M4,3 H20 Q21,3 21,4 V20 Q21,21 20,21 H4 Q3,21 3,20 V4 Q3,3 4,3 Z M10,3 V21 M10,11 H21",
        ["folder"] = "M2,7 V5 Q2,4 4,4 H9 L12,7 H20 Q22,7 22,9 V18 Q22,20 20,20 H4 Q2,20 2,18 Z",
        ["graph"] = "M2,16 A3,3 0 1 0 8,16 A3,3 0 1 0 2,16 M9,5 A3,3 0 1 0 15,5 A3,3 0 1 0 9,5 M16,17 A3,3 0 1 0 22,17 A3,3 0 1 0 16,17 M7,13 L10,8 M14,8 L17,14 M8,16 L16,17",
        ["layers"] = "M2,8 L12,3 22,8 12,13 Z M2,12 L12,17 22,12 M2,16 L12,21 22,16",
        ["undo"] = "M9,5 L3,11 9,17 M4,11 H15 Q21,11 21,19",
        ["redo"] = "M15,5 L21,11 15,17 M20,11 H9 Q3,11 3,19",
        ["plus"] = "M12,5 V19 M5,12 H19",
        ["minus"] = "M5,12 H19",
        ["close"] = "M6,6 L18,18 M6,18 L18,6",
        ["left"] = "M3,4 H21 V20 H3 Z M9,4 V20",
        ["right"] = "M3,4 H21 V20 H3 Z M15,4 V20",
        ["search"] = "M3,10 A7,7 0 1 1 17,10 A7,7 0 1 1 3,10 Z M15,15 L21,21",
        ["sun"] = "M7,12 A5,5 0 1 1 17,12 A5,5 0 1 1 7,12 M12,1 V3 M12,21 V23 M1,12 H3 M21,12 H23 M4,4 L5.5,5.5 M18.5,18.5 L20,20 M4,20 L5.5,18.5 M18.5,5.5 L20,4",
        ["moon"] = "M21,14 A9.4,9.4 0 0 1 10,3 A9.4,9.4 0 1 0 21,14 Z",
        ["fit"] = "M3,9 V4 H8 M16,4 H21 V9 M21,15 V20 H16 M8,20 H3 V15",
        ["down"] = "M6,9 L12,15 18,9",
        ["forward"] = "M9,6 L15,12 9,18",
        ["export"] = "M4,15 V20 H20 V15 M12,15 V3 M6,9 L12,3 18,9",
        ["import"] = "M4,15 V20 H20 V15 M12,3 V15 M6,9 L12,15 18,9",
        ["archive"] = "M4,9 V20 H20 V9 M3,4 H21 V9 H3 Z M10,13 H14",
        ["lock"] = "M5,10 H19 V21 H5 Z M8,10 V7 A4,4 0 0 1 16,7 V10 M12,15 V17",
        ["unlock"] = "M5,10 H19 V21 H5 Z M8,10 V7 A4,4 0 0 1 16,7 M12,15 V17",
        ["copy"] = "M9,9 H21 V21 H9 Z M15,5 V3 H3 V15 H5",
        ["front"] = "M3,16 L12,7 21,16 M3,4 H21",
        ["back"] = "M3,8 L12,17 21,8 M3,20 H21",
        ["check"] = "M4,12 L10,18 20,6",
        ["grid"] = "M4,4 H9 V9 H4 Z M15,4 H20 V9 H15 Z M4,15 H9 V20 H4 Z M15,15 H20 V20 H15 Z",
        ["map"] = "M3,5 L9,3 15,5 21,3 V19 L15,21 9,19 3,21 Z M9,3 V19 M15,5 V21",
        ["trash"] = "M3,6 H21 M9,6 V3 H15 V6 M5,6 L6,21 H18 L19,6 M10,10 V17 M14,10 V17",
        ["more"] = "M4,12 H4.5 M12,12 H12.5 M20,12 H20.5",
        ["keyboard"] = "M2,5 H22 V19 H2 Z M6,9 H6.1 M10,9 H10.1 M14,9 H14.1 M18,9 H18.1 M6,12 H6.1 M10,12 H10.1 M14,12 H14.1 M18,12 H18.1 M8,15 H16",
        ["disk"] = "M3,4 H21 V20 H3 Z M3,14 H21 M7,17 H8",
        ["rotate"] = "M4,16 A9,9 0 1 0 5,6 M5,1 V7 H11",
        ["home"] = "M3,10 L12,3 21,10 V21 H15 V14 H9 V21 H3 Z"
    };
    static readonly Dictionary<string, Geometry> cache = new();
    readonly string name;
    readonly IBrush ink;
    public Glyph(string key, IBrush brush, double size = 17)
    {
        name = key switch { "image" => "file", "card" => "note", _ => paths.ContainsKey(key) ? key : "rect" };
        ink = brush; Width = Height = size; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; IsHitTestVisible = false;
    }
    public static void Draw(DrawingContext dc, string key, IBrush ink, double size, Point p)
    {
        if (!cache.TryGetValue(key, out var geo)) cache[key] = geo = Geometry.Parse(paths[key]);
        using (dc.PushTransform(Matrix.CreateScale(size / 24, size / 24) * Matrix.CreateTranslation(p.X, p.Y)))
            dc.DrawGeometry(key == "select" ? ink : null, new Pen(ink, key == "more" ? 3.2 : Math.Max(1.65, 26 / size), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
    }
    public override void Render(DrawingContext dc) => Draw(dc, name, ink, Width, default);
}

