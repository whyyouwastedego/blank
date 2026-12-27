using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System.Text.Json;
using System.Diagnostics;
using System.IO.Compression;
using Avalonia.Media.Imaging;
using Markdig;

partial class Shell : Window
{
    static readonly string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blank");
    static string recent => Path.Combine(home, "recent.txt");
    bool dark = File.Exists(Path.Combine(home, "dark"));
    IBrush panel => Brush.Parse(dark ? "#212328" : "#FFFFFF"); IBrush bg => Brush.Parse(dark ? "#191A1D" : "#F6F7F9"); IBrush line => Brush.Parse(dark ? "#34363E" : "#E2E4E9");
    static IBrush blue => Brush.Parse("#2964ED");
    Core db; string path = "", active = "", folder = "";
    List<Item> all = [], clip = []; List<string> tabs = [];
    Board b = new(); StackPanel tree, tbar, props, tools; TextBox search; TextBlock zoom;
    Grid layout; Border left, right; Panel center; internal Control InspectorView => right; internal Panel Surface => center;
    record Camera(double X, double Y, double Z);
    record Session(string Active, List<string> Tabs, Dictionary<string, Camera> Cameras);
    Dictionary<string, Camera> cameras = new();
    Item Find(string id) => all.FirstOrDefault(i => i.Id == id);
    List<Item> Sel() => b.Items.Where(i => b.Selected.Contains(i.Id)).ToList();
    static StackPanel Row(params Control[] cs) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 }; foreach (var c in cs) p.Children.Add(c); return p; }
    static TextBlock L(string s, double size = 13, bool bold = false) => new() { Text = s, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    Button B(string s, Action f, bool on = false, string tip = null)
    {
        return Press(Label(s, 13, on, on ? Brushes.White : Ink), f, tip, on ? blue : null, on ? Brush.Parse("#154ED6") : null, 10, 32);
    }
    void Guard(Action a) { try { a(); } catch (Exception ex) { Error(ex); } }
    void Error(Exception e) { var w = new Window { Title = "Blank.", Width = 440, Height = 180, Content = new TextBlock { Text = e.Message, Margin = new(24), TextWrapping = TextWrapping.Wrap } }; w.Show(this); }
    Border Box(Control c, int pad = 8) => new() { Child = c, Padding = new(pad), Background = panel, BorderBrush = line, BorderThickness = new(1) };
    static DockPanel ArrangeDock(Control main, params (Control c, Dock side)[] parts) { var d = new DockPanel(); foreach (var (c, side) in parts) { DockPanel.SetDock(c, side); d.Children.Add(c); } d.Children.Add(main); return d; }
    static ScrollViewer Scroll(Control c, bool horiz = false) => new() { Content = c, HorizontalScrollBarVisibility = horiz ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = horiz ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    public Shell()
    {
        using (var iconData = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Blank.Desktop/Blank.ico"))) base.Icon = new WindowIcon(iconData);
        Directory.CreateDirectory(home); ReadBindings(); Width = 1350; Height = 850; MinWidth = 1040; MinHeight = 580; FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter"); WindowDecorations = WindowDecorations.BorderOnly; FontSize = 13; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Closing += (_, e) => { try { Save(); } catch (Exception ex) { e.Cancel = true; Error(ex); } };
        Closed += (_, _) => db?.Dispose();
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        KeyUp += (_, e) => { if (e.Key == Key.Space) b.Space = false; };
        Home();
        Opened += (_, _) => { var arg = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists); if (File.Exists(arg)) Guard(() => Load(arg)); };
    }
    new void Theme() { dark = !dark; var f = Path.Combine(home, "dark"); if (dark) File.WriteAllText(f, "1"); else File.Delete(f); ApplyTheme(); if (db == null) Home(); else { Remember(); Editor(); } }
    void ApplyTheme() { RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light; Background = bg; }
    void Home()
    {
        Save(); db?.Dispose(); db = null; Title = "Blank."; ApplyTheme();
        StartPage();
    }
    IEnumerable<string> Recents() => File.Exists(recent) ? File.ReadAllLines(recent).Where(File.Exists) : [];
    async Task<string> Dest(string name) => (await StorageProvider.SaveFilePickerAsync(new() { SuggestedFileName = name, DefaultExtension = Path.GetExtension(name).TrimStart('.') }))?.TryGetLocalPath();
    async Task<string> Source() => (await StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();
    async void Pick(bool create) { try { var f = create ? await Dest("Проект.blank") : await Source(); if (f != null) { if (create && File.Exists(f)) throw new IOException("Выберите новое имя"); Load(f); } } catch (Exception e) { Error(e); } }
    internal void Load(string f, bool trackRecent = true)
    {
        var c = new Core(f); Snapshot s; try { s = c.Call(new { op = "list" }); } catch { c.Dispose(); throw; }
        clip.Clear(); db = c; path = f; Title = Path.GetFileNameWithoutExtension(f) + "   —   Blank."; all = s.Items; folder = "";
        if (trackRecent) File.WriteAllLines(recent, new[] { f }.Concat(Recents()).Distinct().Take(25).ToArray());
        Session state = null; try { state = JsonSerializer.Deserialize<Session>(s.State ?? ""); } catch (JsonException) { }
        tabs = state?.Tabs ?? []; cameras = state?.Cameras ?? []; active = state?.Active ?? ""; Editor();
    }
    void Remember() { if (b.ParentId != "" && !b.Graph) cameras[b.ParentId] = new(b.PanX, b.PanY, b.Zoom); }
    void Save() { finishTyping?.Invoke(); if (db == null) return; Remember(); db.Call(new { op = "state", value = JsonSerializer.Serialize(new Session(active, tabs, cameras)) }); }
    ContextMenu boardMenu; void Editor()
    {
        b = new Board { Dark = dark, ClipToBounds = true, Focusable = true };
        b.OpenImage = i => ResourceStream(path, i);
        b.Commit = items => Guard(() => Edit(items)); b.Failure = Error; b.Changed = BoardChanged; b.Open = i => Guard(() => Open(i));
        b.Query = (x, y, w, h) => db.Call(new { op = "visible", parent = b.ParentId, x, y, w, h }).Items.Select(i => b.Resolve(i.Id)).ToList();
        DragDrop.SetAllowDrop(b, true); b.AddHandler(DragDrop.DropEvent, (_, e) => { var p = e.GetPosition(b); foreach (var file in e.DataTransfer.TryGetFiles() ?? []) if (file.TryGetLocalPath() is string f) Guard(() => Attach(f, (p.X - b.PanX) / b.Zoom, (p.Y - b.PanY) / b.Zoom)); });
        tree = new() { Spacing = 2 }; props = new() { Spacing = 7 }; tbar = Row(); tools = Row(); zoom = L(""); center = new Grid { Background = bg, ClipToBounds = true };
        search = new(); search.TextChanged += (_, _) => Tree();
        clean = false; layers = false; autoInspector = true; tray = null;
        left = Sidebar(); right = new Border { Child = Scroll(props), Background = panel, Padding = new(18, 10), BorderBrush = line, BorderThickness = new(1, 0, 0, 0) };
        layout = new Grid { ColumnDefinitions = new("246,3,*,0"), Background = panel }; layout.ColumnDefinitions[0].MinWidth = 218; layout.ColumnDefinitions[0].MaxWidth = 380;
        var split = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };
        layout.Children.Add(left); Grid.SetColumn(split, 1); layout.Children.Add(split); Grid.SetColumn(center, 2); layout.Children.Add(center); Grid.SetColumn(right, 3); layout.Children.Add(right);
        center.SizeChanged += (_, _) => Adapt();
        Content = ArrangeDock(layout, (Header(true), Dock.Top));
        var menu = new ContextMenu(); foreach (var (s, a) in Commands()) { var m = new MenuItem { Header = s }; m.Click += (_, _) => Guard(a); menu.Items.Add(m); }
        boardMenu = menu;
        Go(active);
    }
    void Tree()
    {
        TreeHeader(); tree.Children.Clear(); var q = search.Text ?? "";
        if (layers)
        {
            foreach (var layer in b.Items.AsEnumerable().Reverse().Where(x => (x.Text + " " + Kind(x.Kind)).Contains(q, StringComparison.OrdinalIgnoreCase)))
            {
                var button = Entry(layer.Kind, string.IsNullOrWhiteSpace(layer.Text) ? Kind(layer.Kind) : layer.Text, () => { b.FocusItem(layer); b.Focus(); }, b.Selected.Contains(layer.Id));
                tree.Children.Add(button);
            }
            if (tree.Children.Count == 0) tree.Children.Add(Label(b.ParentId == "" ? "Откройте доску" : "Нет объектов", 12, false, Secondary)); return;
        }
        void Add(Item i, int depth)
        {
            var btn = Entry(i.Kind, i.Text == "" ? Kind(i.Kind) : i.Text, () => { if (b.Graph && q != "" && b.Items.FirstOrDefault(x => x.Id == i.Id) is Item node) { b.FocusItem(node); b.Focus(); return; } if (i.Kind == "folder") { folder = folder == i.Id ? "" : i.Id; Tree(); } else Jump(i); }, i.Id == active || i.Id == folder);
            btn.HorizontalAlignment = HorizontalAlignment.Stretch; btn.Margin = new(depth * 12, 0, 0, 0);
            if (i.Kind is "board" or "folder" or "note")
            {
                var menu = new ContextMenu(); void M(string title, Action a) { var m = new MenuItem { Header = title }; m.Click += (_, _) => Guard(a); menu.Items.Add(m); }
                M("Переименовать", () => Ask("Название", i.Text, t => Edit([i with { Text = t }])));
                M("В выбранную папку / корень", () => Edit([i with { Parent = folder }])); M("Удалить…", () => Ask("Для удаления введите ДА", "", t => { if (t == "ДА") Edit([], [i.Id]); })); btn.ContextMenu = menu;
            }
            tree.Children.Add(btn);
            if (q == "" && i.Kind == "folder") foreach (var child in all.Where(x => x.Parent == i.Id)) Add(child, depth + 1);
        }
        if (q == "") { foreach (var i in all.Where(i => i.Parent == "")) Add(i, 0); }
        else Guard(() =>
        {
            var results = db.Call(new { op = "search", q }).Items.Select(i => i.Id).ToHashSet(); foreach (var i in all.Where(i => results.Contains(i.Id))) Add(i, 0);
            if (results.Count == 0) tree.Children.Add(Label("Нет совпадений", 12, false, Secondary));
        });
    }
    void Ask(string title, string value, Action<string> ok)
    {
        var input = new TextBox { Text = value }; var d = new Window { RequestedThemeVariant = RequestedThemeVariant, Title = title, Width = 390, Height = 160, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        void Done() { d.Close(); Guard(() => ok(input.Text ?? "")); }
        d.Content = new StackPanel { Margin = new(18), Spacing = 10, Children = { input, B("Готово", Done, true) } }; input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Done(); }; d.Opened += (_, _) => { input.Focus(); input.SelectAll(); }; d.ShowDialog(this);
    }
    void New(string kind) => Ask("Название", kind switch { "board" => "Доска", "folder" => "Папка", _ => "Заметка" }, t => { var i = new Item { Kind = kind, Text = t, Parent = folder }; Edit([i]); if (kind == "folder") { folder = i.Id; Tree(); } else Go(i.Id); });
    internal void Jump(Item i) { if (i.Kind == "project") { Filter(""); return; } if (i.Kind == "folder") { folder = i.Id; layers = false; Tree(); return; } if (i.Kind is "note" or "board") Go(i.Id); else if (Find(i.Parent)?.Kind == "board") { Go(i.Parent); b.Selected = [i.Id]; b.FocusItem(i); Inspector(); } }
    internal void Go(string id)
    {
        finishTyping?.Invoke(); Remember(); if (id != "@" && Find(id)?.Kind is not ("note" or "board")) id = all.FirstOrDefault(i => i.Kind == "board")?.Id ?? "@";
        active = id; tabs.RemoveAll(x => Find(x) == null); if (id != "@" && !tabs.Contains(id)) tabs.Add(id);
        Tabs(); center.Children.Clear(); tools = Row(); props.Children.Clear(); noteTab = false; b.Selected.Clear(); b.ParentId = ""; b.Graph = id == "@"; b.Items = []; b.Refresh(); tray = null; scaleBar = null; Tree();
        if (autoInspector) ShowProps(b.Graph || Find(id)?.Kind == "note");
        if (Find(id)?.Kind == "note") { Note(Find(id)); return; }
        center.Children.Add(b); b.ContextMenu = b.Graph ? null : boardMenu;
        if (b.Graph) { b.Tool = "select"; b.Cursor = Cursor.Default; PlaceChrome(true); Graph(); return; }
        b.ParentId = id; b.Tool = "select"; var cam = cameras.GetValueOrDefault(id) ?? new(0, 0, 1); b.Zoom = Math.Clamp(cam.Z, .01, 16); b.PanX = cam.X; b.PanY = cam.Y;
        PlaceChrome(false); Reload(); b.Focus();
    }
    void Scale(double f) { var k = Math.Clamp(b.Zoom * f, .05, 8) / b.Zoom; b.PanX = (b.PanX - b.Bounds.Width / 2) * k + b.Bounds.Width / 2; b.PanY = (b.PanY - b.Bounds.Height / 2) * k + b.Bounds.Height / 2; b.Zoom *= k; b.Refresh(); Inspector(); }
    void Reload() { b.Items = all.Where(i => i.Parent == active).ToList(); b.Selected.RemoveWhere(x => Find(x) == null); b.Refresh(); Inspector(); }
    void History(string op) { all = db.Call(new { op }).Items; Go(active); }
    void Edit(List<Item> put, string[] del = null)
    {
        all = db.Call(new { op = "edit", put, del = del ?? [] }).Items; if (Find(folder) == null) folder = "";
        if (Find(active)?.Kind != "board" || put.Any(i => tabs.Contains(i.Id))) Go(active); else { Tree(); Reload(); }
    }
}










