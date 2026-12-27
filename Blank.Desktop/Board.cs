using System.Globalization;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

#nullable enable annotations
sealed class Board : Control
{
    public string Tool = "select", ParentId = "";
    public bool Map, Space, Dark, Graph, Snap;
    public double Zoom = 1, PanX, PanY;
    public List<Item> Items = [];
    public List<string[]> Edges = [];
    public HashSet<string> Selected = [];
    public Action<List<Item>> Commit = null!;
    public Item? Editing;
    public Action Changed = null!;
    public Action<Item> Open = null!;
    public Func<double, double, double, double, List<Item>> Query = null!;

    public Func<Item, Stream> OpenImage = null!;
    readonly Dictionary<string, Bitmap> images = new();
    Dictionary<string, Item> index = new(), preview = new();
    List<Item>? visible;
    Rect last;
    Point start, now, origin, opposite;
    string drag = "", source = "";
    Item? draft;
    List<Point> ink = [];
    double? guide, guideY;
    Rect mapArea;
    void Navigate(Point at)
    {
        double k = Math.Min(128 / mapArea.Width, 82 / mapArea.Height);
        Center(new(mapArea.X + Math.Clamp((at.X - 18) / k, 0, mapArea.Width),
            mapArea.Y + Math.Clamp((at.Y - Bounds.Height + 104) / k, 0, mapArea.Height)));
    }
    static readonly IBrush blue = Brush.Parse("#3672FF");
    IBrush fg => Dark ? Brushes.WhiteSmoke : Brush.Parse("#24252A");
    public Board() { ClipToBounds = true; Focusable = true; }
    void ClearImages() { foreach (var i in images.Values) i.Dispose(); images.Clear(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ClearImages(); base.OnDetachedFromVisualTree(e);
    }
    void Reset() { preview.Clear(); drag = ""; draft = null; guide = guideY = null; InvalidateVisual(); }
    public Action<Exception> Failure; public Item Resolve(string id) => index[id]; public void Refresh()
    {
        Reset(); visible = null;
        if (!Graph) for (var n = 0; n < Items.Count; n++)
            if (Items[n] is { Kind: "text", WrapWidth: < 0 }) Items[n] = BoardGeometry.Measure(Items[n]);
        index = Items.ToDictionary(i => i.Id);
        Selected.IntersectWith(index.Keys);
        foreach (var id in images.Keys.ToArray())
            if (!index.ContainsKey(id)) { images[id].Dispose(); images.Remove(id); }
    }
    Point Screen(Point p) => new(p.X * Zoom + PanX, p.Y * Zoom + PanY);
    Point World(Point p) => new((p.X - PanX) / Zoom, (p.Y - PanY) / Zoom);
    Rect View => new(World(default), World(new(Bounds.Width, Bounds.Height)));
    Rect Box(Item i) => Graph ? new(i.X - 16, i.Y - 16, 32, 32) : new(i.X, i.Y, i.W, i.H);
    Rect Extent()
    {
        var boxes = Items.Where(i => Graph || i.Kind != "edge").Select(i => Graph ? Box(i) : BoardGeometry.Bounds(i));
        return boxes.DefaultIfEmpty(new Rect(0, 0, 1, 1)).Aggregate((a, b) => a.Union(b));
    }
    public void FocusItem(Item i)
    {
        Selected = [i.Id]; Center(Box(index.GetValueOrDefault(i.Id, i)).Center);
    }
    void Center(Point p)
    {
        PanX = Bounds.Width / 2 - p.X * Zoom; PanY = Bounds.Height / 2 - p.Y * Zoom;
        InvalidateVisual(); Changed?.Invoke();
    }
    public void Fit()
    {
        var r = Extent().Inflate(70);
        Zoom = Math.Clamp(Math.Min(Bounds.Width / r.Width, Bounds.Height / r.Height), .01, 1.5);
        Center(r.Center);
    }
    List<Item> Visible()
    {
        if (Graph || Query == null) return Items;
        if (visible == null || last != View)
        {
            last = View;
            var r = last.Inflate(40 / Zoom);
            try { visible = Query(r.X, r.Y, r.Width, r.Height); } catch (Exception ex) { visible = []; Avalonia.Threading.Dispatcher.UIThread.Post(() => Failure(ex)); }
        }
        return visible;
    }
    Item Live(Item i) => Editing?.Id == i.Id ? Editing : preview.GetValueOrDefault(i.Id, i);
    static IBrush Paint(string s, IBrush fallback)
    {
        return Color.TryParse(s, out var c) ? new SolidColorBrush(c) : fallback;
    }
    static void Label(DrawingContext d, Point p, string s, double size, IBrush c, double width = 0)
    {
        if (string.IsNullOrEmpty(s)) return;
        var t = new FormattedText(s.Length > 3000 ? s[..3000] : s, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")), size, c);
        if (width > 0) t.MaxTextWidth = width;
        d.DrawText(t, p);
    }
    public override void Render(DrawingContext d)
    {
        var bounds = new Rect(Bounds.Size);
        d.DrawRectangle(Brush.Parse(Dark ? "#181A1E" : "#F7F8FA"), null, bounds);
        double step = 24 * Zoom;
        if (!Graph && step > 0)
        {
            while (step < 13) step *= 2;
            var dot = Brush.Parse(Dark ? "#373A42" : "#CDD1D9");
            for (double x = PanX % step; x < bounds.Width; x += step)
                for (double y = PanY % step; y < bounds.Height; y += step)
                    d.DrawEllipse(dot, null, new Point(x, y), .85, .85);
        }
        var rows = Visible();
        var hi = new Pen(blue, 1.4 / Zoom);
        using (d.PushTransform(Matrix.CreateScale(Zoom, Zoom) * Matrix.CreateTranslation(PanX, PanY)))
        {
            if (Graph)
            {
                HashSet<string> near = [];
                var dim = new Pen(Brush.Parse(Dark ? "#434956" : "#C1C9D9"), 1.35 / Zoom);
                foreach (var e in Edges)
                    if (index.TryGetValue(e[0], out var a) && index.TryGetValue(e[1], out var b))
                    {
                        bool lit = Selected.Contains(a.Id) || Selected.Contains(b.Id);
                        if (lit) { near.Add(a.Id); near.Add(b.Id); }
                        var src = Box(a).Center; var dst = Box(b).Center;
                        var edge = new StreamGeometry(); using (var g = edge.Open())
                        {
                            g.BeginFigure(src, false);
                            var bend = (dst.X - src.X) * .5;
                            g.CubicBezierTo(src + new Point(bend, 0), dst - new Point(bend, 0), dst); g.EndFigure(false);
                        }
                        d.DrawGeometry(null, lit ? hi : dim, edge);
                    }
                foreach (var i in rows)
                {
                    if (!View.Inflate(180).Contains(Box(i).Center)) continue;
                    double r = i.Kind == "project" ? 26 : i.Kind == "board" ? 22 : i.Kind == "note" ? 18 : 15;
                    var p = Box(i).Center; bool focus = Selected.Contains(i.Id) || near.Contains(i.Id);
                    var accent = Brush.Parse(Dark ? "#8EB6FF" : "#295BE2"); var surface = Brush.Parse(Dark ? "#272A31" : "#FFFFFF");
                    d.DrawEllipse(focus || i.Kind == "board" ? blue : surface, new Pen(focus ? blue : dim.Brush, 1 / Zoom), p, r, r);
                    var key = i.Kind switch { "project" => "home", "card" => "note", "image" => "file", "board" or "folder" or "sticky" or "note" or "url" or "text" or "frame" or "ellipse" or "pen" or "file" => i.Kind, _ => "rect" };
                    Glyph.Draw(d, key, focus || i.Kind == "board" ? Brushes.White : accent, 18, new Point(p.X - 9, p.Y - 9));
                    var s = string.IsNullOrWhiteSpace(i.Text) ? Shell.Kind(i.Kind) : i.Text;
                    if (Zoom > .32 || focus)
                    {
                        var text = s[..Math.Min(25, s.Length)].Replace('\n', ' ') + (s.Length > 25 ? "…" : "");
                        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, fg);
                        var pos = new Point(p.X - label.Width / 2, p.Y + r + 5);
                        d.DrawRectangle(Brush.Parse(Dark ? "#181A1E" : "#F7F8FA"), null, new Rect(pos, new Size(label.Width + 2, label.Height))); d.DrawText(label, pos);
                    }
                }
                return;
            }
            List<(Point tip, Point from, IBrush ink)> arrows = [];
            foreach (var i in rows.Where(i => i.Kind == "edge"))
                if (index.TryGetValue(i.A, out var a) && index.TryGetValue(i.B, out var b))
                {
                    var path = Connector(i, Live(a), Live(b), out var p, out var q);
                    var pen = new Pen(Selected.Contains(i.Id) ? blue : Paint(i.Stroke, fg), 2);
                    double m = (p.X + q.X) / 2;
                    Point u = new(m, p.Y), v = new(m, q.Y);
                    d.DrawGeometry(null, pen, path);
                    bool bent = i.Route is "curve" or "elbow" && Math.Abs(m - q.X) > 1;
                    if (i.Arrow is "start" or "both") arrows.Add((p, bent ? u : q, pen.Brush!));
                    if (i.Arrow is "end" or "both" or "") arrows.Add((q, bent ? v : p, pen.Brush!));
                    Label(d, new(m, (p.Y + q.Y) / 2 - 22), i.Text, 14, fg);
                }
            foreach (var i in rows.Where(i => i.Kind != "edge")) Draw(d, Live(i), hi);
            foreach (var arrow in arrows) ArrowHead(d, arrow.tip, arrow.from, arrow.ink);
            if (draft != null) Draw(d, draft, hi);
            if (drag == "pen") for (int n = 1; n < ink.Count; n++) d.DrawLine(new Pen(fg, 2), ink[n - 1], ink[n]);
            LinkOverlay(d);
            if (drag == "box") d.DrawRectangle(Brush.Parse("#183975FF"), hi, new Rect(start, now).Normalize());
            if (guide is double x) d.DrawLine(hi, new(x, View.Top), new(x, View.Bottom));
            if (guideY is double gy) d.DrawLine(hi, new(View.Left, gy), new(View.Right, gy));
        }
        if (Map && Items.Count > 0 && bounds.Width > 500)
        {
            var all = drag == "map" ? mapArea : Extent().Union(View);
            double k = Math.Min(128 / all.Width, 82 / all.Height);
            Point map(Point p) => new(18 + (p.X - all.X) * k, bounds.Height - 104 + (p.Y - all.Y) * k);
            d.DrawRectangle(Brush.Parse(Dark ? "#26272B" : "White"), new Pen(Brushes.LightGray, .6), new Rect(12, bounds.Height - 110, 140, 94), 6, 6);
            using var mapClip = d.PushClip(new Rect(12, bounds.Height - 110, 140, 94));
            foreach (var i in Items.Where(i => i.Kind != "edge").Take(3000)) d.DrawEllipse(Brushes.Gray, null, map(Box(i).Center), 2, 2);
            d.DrawRectangle(null, new Pen(blue), new Rect(map(View.TopLeft), map(View.BottomRight)));
        }
    }
    StreamGeometry Connector(Item i, Item a, Item b, out Point p, out Point q)
    {
        p = BoardGeometry.Port(a, b, i.StartPort);
        q = BoardGeometry.Port(b, a, i.EndPort);
        double m = (p.X + q.X) / 2;
        Point u = new(m, p.Y), v = new(m, q.Y);
        var path = new StreamGeometry();
        using var g = path.Open();
        g.BeginFigure(p, false);
        if (i.Route == "curve") g.CubicBezierTo(u, v, q);
        else { if (i.Route == "elbow") { g.LineTo(u); g.LineTo(v); } g.LineTo(q); }
        g.EndFigure(false);
        return path;
    }
    IBrush Fill(Item i) => Paint(i.Color, i.Kind switch
    {
        "text" or "frame" => Brushes.Transparent,
        "sticky" => Brush.Parse("#FFE595"),
        _ => Dark ? Brush.Parse("#303036") : Brushes.White
    });
    public IBrush TextColor(Item i)
    {
        if (Fill(i) is ISolidColorBrush solid && solid.Color.A > 100)
            return solid.Color.R * .3 + solid.Color.G * .6 + solid.Color.B * .1 > 155 ? Brush.Parse("#202531") : Brushes.White;
        return fg;
    }
    void Draw(DrawingContext d, Item i, Pen hi)
    {
        var r = Box(i);
        var p = r.Center;
        using var rotation = d.PushTransform(Matrix.CreateTranslation(-p.X, -p.Y) * Matrix.CreateRotation(i.Angle * Math.PI / 180) * Matrix.CreateTranslation(p.X, p.Y));
        using (d.PushOpacity(Math.Clamp(i.Opacity, 0, 1)))
        {
            var fill = Fill(i);
            var pen = new Pen(Paint(i.Stroke, i.Kind is "pen" or "line" ? fg : Brush.Parse(Dark ? "#626B7D" : "#A5AFBF")), i.Kind is "pen" or "line" ? 2 : 1);
            if (i.Kind == "ellipse") d.DrawEllipse(fill, pen, r);
            else if (i.Kind == "line") d.DrawLine(pen, i.Points == "up" ? r.BottomLeft : r.TopLeft, i.Points == "up" ? r.TopRight : r.BottomRight);
            else if (i.Kind == "pen")
            {
                Point? prev = null;
                foreach (var pair in i.Points.Split(' '))
                {
                    var xy = pair.Split(',');
                    if (xy.Length != 2 || !double.TryParse(xy[0], CultureInfo.InvariantCulture, out var x) || !double.TryParse(xy[1], CultureInfo.InvariantCulture, out var y)) continue;
                    Point pt = new(r.X + r.Width * x, r.Y + r.Height * y);
                    if (prev is Point a) d.DrawLine(pen, a, pt);
                    prev = pt;
                }
            }
            else if (i.Kind == "image")
            {
                try
                {
                    if (!images.TryGetValue(i.Id, out var bitmap))
                    { using var data = OpenImage(i); images[i.Id] = bitmap = new Bitmap(data); }
                    d.DrawImage(bitmap, r);
                }
                catch { Label(d, r.TopLeft, "×", 18, fg); }
            }
            else if (i.Kind == "sticky")
            {
                d.DrawRectangle(Brush.Parse("#14000000"), null, new Rect(r.X, r.Y + 3, r.Width, r.Height), 5, 5);
                d.DrawRectangle(fill, null, r, 5, 5);
                if (r.Width > 56 && r.Height > 48)
                {
                    var fold = new StreamGeometry(); using (var g = fold.Open()) { g.BeginFigure(new(r.Right - 18, r.Bottom), true); g.LineTo(new(r.Right - 18, r.Bottom - 18)); g.LineTo(new(r.Right, r.Bottom - 18)); g.EndFigure(true); }
                    d.DrawGeometry(Brush.Parse("#12000000"), null, fold);
                }
            }
            else d.DrawRectangle(fill, i.Kind == "text" ? null : pen, r, 8, 8);
            if (i.Kind != "image" && i.Id != Editing?.Id)
            {
                using var clip = d.PushClip(r);
                var ink = TextColor(i);
                bool material = i.Kind is "file" or "card" or "url" or "code";
                if (material)
                {
                    var scale = BoardGeometry.BadgeScale(i); var inset = BoardGeometry.Pad(i);
                    Glyph.Draw(d, i.Kind is "card" or "code" ? "note" : i.Kind, ink, 16 * scale, new Point(r.X + inset, r.Y + inset));
                    Label(d, new(r.X + inset + 23 * scale, r.Y + inset), i.Kind switch { "file" => "Вложение", "card" => "Markdown", "code" => "Код", _ => "Веб-страница" }, 12 * scale, ink);
                }
                var padding = BoardGeometry.Pad(i);
                using var layout = BoardGeometry.Layout(i, ink, r.Width - padding * 2);
                layout.Draw(d, new Point(r.X + padding, r.Y + BoardGeometry.TextTop(i)));
            }
        }
        if (Selected.Contains(i.Id) && Editing?.Id != i.Id)
        {
            d.DrawRectangle(null, hi, r);
            if (!i.Locked && Selected.Count == 1)
            {
                d.DrawLine(hi, new(r.Center.X, r.Top), RotateHandle(r));
                d.DrawEllipse(Brushes.White, hi, RotateHandle(r), 4 / Zoom, 4 / Zoom);
            }
            if (!i.Locked) foreach (var corner in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight })
                d.DrawRectangle(Brushes.White, hi, new Rect(corner.X - 4 / Zoom, corner.Y - 4 / Zoom, 8 / Zoom, 8 / Zoom), 1 / Zoom, 1 / Zoom);
        }
    }
    Item? Hit(Point p) => Visible().LastOrDefault(i => Graph ? Box(i).Inflate(6 / Zoom).Contains(p) :
        i.Kind == "edge" ? index.TryGetValue(i.A, out var a) && index.TryGetValue(i.B, out var b) &&
        Connector(i, a, b, out _, out _).StrokeContains(new Pen(blue, Math.Max(3, 14 / Zoom)), p) :
        Inside(i, p));
    bool Inside(Item i, Point p)
    {
        var b = Box(i);
        var v = p - b.Center;
        double a = i.Angle * Math.PI / 180;
        if (i.Kind == "line")
        {
            var local = new Point(v.X * Math.Cos(a) + v.Y * Math.Sin(a), v.Y * Math.Cos(a) - v.X * Math.Sin(a));
            var axis = new Point(i.W, i.Points == "up" ? -i.H : i.H);
            var t = Math.Clamp((local.X * axis.X + local.Y * axis.Y) / Math.Max(.001, i.W * i.W + i.H * i.H), -.5, .5);
            return ((Vector)(local - axis * t)).Length < 7 / Zoom;
        }
        return Math.Abs(v.X * Math.Cos(a) + v.Y * Math.Sin(a)) <= b.Width / 2 &&
               Math.Abs(v.Y * Math.Cos(a) - v.X * Math.Sin(a)) <= b.Height / 2;
    }
    IEnumerable<Item> Group(Item i) => !Graph && !string.IsNullOrEmpty(i.Group) ? Items.Where(j => j.Group == i.Group) : new[] { i };
    static readonly string[] Sides = ["top", "right", "bottom", "left"];
    readonly Cursor cross = new(StandardCursorType.Cross);
    string hovered = "", startPort = "auto";
    // Handle positions are extended slightly in screen space, including at low zoom.
    Point Dot(Item i, string side)
    {
        var p = BoardGeometry.Port(i, i, side);
        var offset = side switch { "top" => new Point(0, -1), "bottom" => new Point(0, 1), "left" => new Point(-1, 0), _ => new Point(1, 0) };
        return p + BoardGeometry.Turn(offset * 6 / Zoom, i.Angle);
    }
    bool CanLink(Item i) => !Graph && Tool == "select" && Editing == null && i.Kind != "edge" && !i.Locked;
    Item? LinkHandle(Point p, out string port)
    {
        port = "auto";
        foreach (var i in Visible().AsEnumerable().Reverse())
        {
            if (!CanLink(i) || !BoardGeometry.Bounds(i).Inflate(14 / Zoom).Contains(p)) continue;
            foreach (var side in Sides)
                if (((Vector)(Dot(i, side) - p)).Length < 7 / Zoom) { port = side; return i; }
        }
        return null;
    }
    Item? Target(Point pos) => Visible().LastOrDefault(i => i.Kind != "edge" && i.Id != source &&
        (Inside(i, pos) || Sides.Any(side => ((Vector)(Dot(i, side) - pos)).Length <= 10 / Zoom)));
    string DropSide(Item item, Point pos) => Sides.FirstOrDefault(side => ((Vector)(Dot(item, side) - pos)).Length <= 10 / Zoom) ?? "auto";
    void ArrowHead(DrawingContext d, Point tip, Point from, IBrush ink)
    {
        var delta = tip - from; var length = ((Vector)delta).Length;
        if (length < .01) return;
        var axis = delta / length;
        var size = Math.Min(Math.Max(13, 9 / Zoom), length * .75);
        var tail = tip - axis * size;
        var normal = new Point(-axis.Y, axis.X) * (size * .41);
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(tip, true); g.LineTo(tail + normal); g.LineTo(tail + axis * (size * .19)); g.LineTo(tail - normal); g.EndFigure(true);
        }
        d.DrawGeometry(ink, null, head);
    }
    void LinkOverlay(DrawingContext d)
    {
        if (Graph || Editing != null) return;
        if (drag == "edge" && index.TryGetValue(source, out var src))
        {
            var dst = Target(now);
            var from = BoardGeometry.Port(src, dst ?? new Item { X = now.X, Y = now.Y, W = 0, H = 0 }, startPort);
            var to = dst == null ? now : BoardGeometry.Port(dst, src, DropSide(dst, now));
            d.DrawLine(new Pen(blue, 1.7 / Zoom), from, to); ArrowHead(d, to, from, blue);
            d.DrawEllipse(blue, null, from, 3 / Zoom, 3 / Zoom);
            if (dst != null)
            {

                var mid = Box(dst).Center;
                using var tr = d.PushTransform(Matrix.CreateTranslation(-mid.X, -mid.Y) * Matrix.CreateRotation(dst.Angle * Math.PI / 180) * Matrix.CreateTranslation(mid.X, mid.Y));
                d.DrawRectangle(null, new Pen(blue, 1 / Zoom), Box(dst));
            }
            return;
        }
        if (drag != "" || Tool != "select" || Selected.Count > 1) return;
        foreach (var key in Selected.Append(hovered).Distinct())
        {
            if (!index.TryGetValue(key, out var i) || !CanLink(i)) continue;
            foreach (var side in Sides) d.DrawEllipse(blue, new Pen(Brushes.White, 1.2 / Zoom), Dot(i, side), 3.6 / Zoom, 3.6 / Zoom);
        }
    }
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e); hovered = ""; InvalidateVisual();
    }
    Point RotateHandle(Rect r) => new(r.Center.X, r.Top - 24 / Zoom);
    Item? ResizeHit()
    {
        foreach (var id in Selected)
        {
            var i = index[id]; if (i.Locked || i.Kind == "edge") continue;
            var r = Box(i);
            foreach (var corner in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight })
                if (((Vector)(BoardGeometry.Rotate(i, corner) - start)).Length < 8 / Zoom) { opposite = BoardGeometry.Rotate(i, r.Center * 2 - corner); return i; }
        }
        return null;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus(); Reset(); origin = e.GetPosition(this); start = now = World(origin);
        var props = e.GetCurrentPoint(this).Properties;
        var hit = Hit(start);
        if (props.IsRightButtonPressed)
        {
            if (hit != null && !Selected.Contains(hit.Id)) Selected = [hit.Id];
            Changed(); return;
        }
        e.Pointer.Capture(this);
        if (!Graph && Map && Items.Count > 0 && Bounds.Width > 500 && new Rect(12, Bounds.Height - 110, 140, 94).Contains(origin))
        {
            mapArea = Extent().Union(View); drag = "map"; Navigate(origin); return;
        }
        if (Space || Tool == "hand" || props.IsMiddleButtonPressed) { drag = "pan"; return; }
        if (!Graph && Tool == "select" && Selected.Count <= 1 && LinkHandle(start, out var port) is Item originItem)
        {
            source = originItem.Id; startPort = port; drag = "edge"; InvalidateVisual(); return;
        }
        if (hit != null && e.ClickCount == 2 && Tool == "select") { e.Pointer.Capture(null); Open(hit); return; }
        if (Graph) { Selected = hit == null ? [] : [hit.Id]; drag = "pan"; }
        else if (Tool == "edge") { if (hit != null && hit.Kind != "edge") { source = hit.Id; startPort = "auto"; drag = "edge"; } }
        else if (Tool == "pen") { ink = [start]; drag = "pen"; }
        else if (Tool != "select")
        {
            draft = new Item
            {
                Kind = Tool,
                Parent = ParentId,
                X = start.X,
                Y = start.Y,
                W = 180,
                H = Tool == "text" ? 58 : 145,
                WrapWidth = 0,
                Text = Tool == "text" ? "Текст" : ""
            }; draft = BoardGeometry.Measure(draft); drag = "create";
        }
        else if (Selected.Count == 1 && index[Selected.First()] is { Locked: false, Kind: not "edge" } rot &&
                ((Vector)(start - BoardGeometry.Rotate(rot, RotateHandle(Box(rot))))).Length < 9 / Zoom)
        {
            drag = "rotate"; source = rot.Id;
        }
        else if (ResizeHit() is Item resize)
        {
            drag = "size"; source = resize.Id;
        }
        else
        {
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (hit == null) { if (!shift) Selected.Clear(); drag = "box"; }
            else
            {
                if (!shift && !Selected.Contains(hit.Id)) Selected.Clear();
                var ids = Group(hit).Select(i => i.Id);
                if (shift && Selected.Contains(hit.Id)) Selected.ExceptWith(ids);
                else Selected.UnionWith(ids);
                drag = "move";
            }
        }
        Changed();
    }
    static Item Stretch(Item i, Rect r) => i with { X = r.X, Y = r.Y, W = Math.Max(1, r.Width), H = Math.Max(1, r.Height) };
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (drag == "")
        {
            if (Tool != "select" || Graph || Editing != null || Selected.Count > 1) return;
            var pos = World(e.GetPosition(this));
            var handle = LinkHandle(pos, out _);
            var item = handle ?? Visible().LastOrDefault(i => CanLink(i) && Inside(i, pos));
            var next = item?.Id ?? "";
            if (next != hovered) { hovered = next; InvalidateVisual(); }
            if (handle != null) { if (Cursor != cross) Cursor = cross; }
            else if (Cursor == cross) Cursor = Cursor.Default;
            return;
        }
        var screen = e.GetPosition(this); now = World(screen);
        var v = now - start;
        if (drag == "pan")
        {
            PanX += screen.X - origin.X; PanY += screen.Y - origin.Y; origin = screen;
        }
        else if (drag == "map") Navigate(screen);
        else if (drag == "rotate")
        {
            var i = index[source];
            var delta = now - Box(i).Center;
            var initial = start - Box(i).Center;
            double degrees = i.Angle + (Math.Atan2(delta.Y, delta.X) - Math.Atan2(initial.Y, initial.X)) * 180 / Math.PI;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) degrees = Math.Round(degrees / 15) * 15;
            preview[source] = i with { Angle = (degrees % 360 + 360) % 360 };
        }
        else if (drag == "pen") ink.Add(now);
        else if (drag == "create" && draft != null && ((Vector)v).Length * Zoom > 4)
        {
            var r = new Rect(start, now).Normalize();
            draft = draft.Kind == "text" ? BoardGeometry.Measure(draft with { X = r.X, Y = r.Y, WrapWidth = Math.Max(32, r.Width - 10) }) :
              Stretch(draft, r) with { Points = v.X * v.Y < 0 ? "up" : "" };
        }
        else if (drag == "size")
        {
            var i = index[source];
            preview[source] = BoardGeometry.Resize(i, opposite, now, e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        }
        else if (drag == "move" && Selected.Count > 0 && ((Vector)v).Length * Zoom > 2)
        {
            var first = index[Selected.First()];
            guide = guideY = null;
            if (Snap)
            {
                double Align(bool horizontal, double pos, double size, double delta, out double? mark)
                {
                    mark = null;
                    double best = 5 / Zoom, result = Math.Round((pos + delta) / 24) * 24 - pos;
                    foreach (var other in Visible())
                    {
                        if (other.Kind == "edge" || Selected.Contains(other.Id)) continue;
                        double edge = horizontal ? other.X : other.Y, length = horizontal ? other.W : other.H;
                        for (int j = 0; j < 3; j++)
                            for (int k = 0; k < 3; k++)
                            {
                                double target = edge + j * length * .5;
                                double offset = target - pos - k * size * .5;
                                double dist = Math.Abs(offset - delta);
                                if (dist < best) { best = dist; mark = target; result = offset; }
                            }
                    }
                    return result;
                }
                v = new(Align(true, first.X, first.W, v.X, out guide), Align(false, first.Y, first.H, v.Y, out guideY));
            }
            foreach (var id in Selected)
            {
                var i = index[id];
                if (!i.Locked && i.Kind != "edge") preview[id] = i with { X = i.X + v.X, Y = i.Y + v.Y };
            }
        }
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (drag == "edge")
        {
            var pos = World(e.GetPosition(this));
            if (Target(pos) is Item end)
                draft = new Item { Parent = ParentId, Kind = "edge", A = source, B = end.Id, StartPort = startPort, EndPort = DropSide(end, pos), Arrow = "end" };
        }
        if (drag == "pen" && ink.Count > 1)
        {
            var i = Stretch(new Item { Parent = ParentId, Kind = "pen" }, new Rect(ink.Min(a => a.X), ink.Min(a => a.Y),
                ink.Max(a => a.X) - ink.Min(a => a.X), ink.Max(a => a.Y) - ink.Min(a => a.Y)));
            draft = i with { Points = string.Join(" ", ink.Select(p => FormattableString.Invariant($"{(p.X - i.X) / i.W:F5},{(p.Y - i.Y) / i.H:F5}"))) };
        }
        if (drag == "box")
        {
            var r = new Rect(start, now).Normalize();
            Selected.UnionWith(Items.Where(i => i.Kind != "edge" && r.Intersects(BoardGeometry.Bounds(i))).SelectMany(Group).Select(i => i.Id));
        }
        var add = draft;
        if (add != null) { preview[add.Id] = add; Tool = "select"; Selected = [add.Id]; }
        var changes = preview.Values.ToList(); Reset(); e.Pointer.Capture(null);
        if (changes.Count > 0) Commit(changes);
        Changed();
        if (add?.Kind is "text" or "sticky" && index.TryGetValue(add.Id, out var placed)) Open(placed);
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => Reset();
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this); var w = World(p);
        Zoom = Math.Clamp(Zoom * Math.Pow(1.14, e.Delta.Y), .01, 16);
        PanX = p.X - w.X * Zoom; PanY = p.Y - w.Y * Zoom;
        e.Handled = true; InvalidateVisual(); Changed();
    }
}





