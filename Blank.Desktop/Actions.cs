using Avalonia.Layout;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Interactivity;
partial class Shell
{
    static readonly (string id, string glyph, string tip)[] modes = [
    ("select","↖","Выбор V"),("hand","✋︎","Рука H"),("text","T","Текст T"),("sticky","◩","Стикер S"),("rect","□","Прямоугольник R"),("ellipse","○","Эллипс"),("frame","▥","Рамка"),("edge","↗","Связать два объекта"),("line","╱","Линия"),("pen","✎","Перо"),("file","⊞","Файл"),("note","M↓","Заметка"),("url","∞","Ссылка")];
    void Tool(string id)
    {
        if (id == "code") { var c = Place("code", "Фрагмент кода") with { W = 240, H = 96 }; Edit([c]); CodeWindow(c); return; }
        if (id == "file") { FileIn(); return; }
        if (id == "note") { Ask("Заметка", "Заметка", s => { var n = new Item { Kind = "note", Text = s }; Edit([n, Place("card", s) with { Note = n.Id }]); }); return; }
        if (id == "url") { Ask("Адрес страницы", "https://", s => { Web(s); Edit([Place("url", s)]); }); return; }
        b.Tool = id; b.Focus(); Inspector();
    }
    Item Place(string kind, string text) => new() { Parent = active, Kind = kind, Text = text, X = (b.Bounds.Width / 2 - b.PanX) / b.Zoom - 90, Y = (b.Bounds.Height / 2 - b.PanY) / b.Zoom - 55 };
    string lastSelection = "", lastTool = "", filterKind = "";
    void BoardChanged()
    {
        zoom.Text = $"{b.Zoom * 100:0}%";
        var key = string.Join(',', b.Selected);
        if (lastSelection != key || lastTool != b.Tool) Inspector();
    }
    void Inspector()
    {
        if (lastSelection != string.Join(',', b.Selected)) noteTab = false;
        lastSelection = string.Join(',', b.Selected); lastTool = b.Tool;
        zoom.Text = $"{b.Zoom * 100:0}%";
        if (layers) Tree();
        var set = Sel(); props.Children.Clear(); props.Spacing = 8;
        void Add(Control c) => props.Children.Add(c);
        void Section(string s) { Add(Rule()); Add(Label(s, 12, true, Secondary)); }
        if (autoInspector) ShowProps(set.Count > 0 || b.Graph);
        if (b.Graph)
        {
            Add(Line(9, new Glyph("graph", Accent, 18), Label("Граф проекта", 15, true)));
            Add(Label($"{graphItems.Count} узлов   ·   {b.Edges.Count} связей", 12, false, Secondary));
            Section("Тип узла");
            Add(Entry("layers", "Все типы", () => Filter(""), filterKind == ""));
            foreach (var k in graphItems.Select(i => i.Kind).Distinct()) Add(Entry(k, Kind(k), () => Filter(k), k == filterKind));
            if (set.FirstOrDefault() is Item node) { Section("Выбрано"); Add(Entry(node.Kind, node.Text == "" ? Kind(node.Kind) : node.Text, () => Open(node), true)); }
            Add(Rule()); Add(Entry("fit", "Во весь экран", Full)); return;
        }
        DockTools();
        if (set.Count == 0)
        {
            Add(Line(9, new Glyph("board", Secondary), Label("Параметры доски", 14, true)));
            Add(Label($"{b.Items.Count} объектов", 12, false, Secondary));
            Section("Вид");
            Add(Entry("grid", "Привязка к сетке", () => { b.Snap = !b.Snap; Inspector(); }, b.Snap));
            Add(Entry("map", "Мини-карта", () => { b.Map = !b.Map; b.InvalidateVisual(); Inspector(); }, b.Map));
            Add(Entry("fit", "Показать всё", b.Fit)); Add(Entry("left", "Чистый холст    Tab", Clean)); Add(Entry("keyboard", "Команды    Ctrl K", Palette)); return;
        }
        InspectObjects(set);
    }
    void Group() { var id = Guid.NewGuid().ToString(); Edit(Sel().Select(x => x with { Group = id }).ToList()); }
    void Copy() { clip = Sel(); clip.AddRange(b.Items.Where(x => x.Kind == "edge" && b.Selected.Contains(x.A) && b.Selected.Contains(x.B) && !b.Selected.Contains(x.Id))); }
    void Paste()
    {
        var map = clip.ToDictionary(i => i.Id, i => Guid.NewGuid().ToString());
        var list = clip.Where(i => i.Kind != "edge" || map.ContainsKey(i.A) && map.ContainsKey(i.B)).Select(i => i with { Id = map[i.Id], X = i.X + 25, Y = i.Y + 25, Parent = active, Group = "", A = map.GetValueOrDefault(i.A, ""), B = map.GetValueOrDefault(i.B, ""), Note = Find(i.Note)?.Id ?? "" }).ToList();
        if (list.Count > 0) { b.Selected = list.Select(i => i.Id).ToHashSet(); Edit(list); }
    }
    void Duplicate() { Copy(); Paste(); }
    void Full() { WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen; Clean(); }
    (string, Action)[] Commands() => [("Выделить всё", () => { b.Selected = b.Items.Select(i => i.Id).ToHashSet(); b.InvalidateVisual(); Inspector(); }), ("Показать всё", b.Fit), ("Копировать", Copy), ("Вставить", Paste), ("Дублировать", Duplicate), ("Сгруппировать", Group), ("Удалить", () => Edit([], Sel().Where(i => !i.Locked).Select(i => i.Id).ToArray())), ("Чистый холст", Clean)];
    void Palette()
    {
        var win = new Window { RequestedThemeVariant = RequestedThemeVariant, Title = "Команды", Width = 390, Height = 480, WindowStartupLocation = WindowStartupLocation.CenterOwner }; var q = new TextBox { PlaceholderText = "Поиск команд" }; var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear(); void Add(string s, Action a) { if (s.Contains(q.Text ?? "", StringComparison.OrdinalIgnoreCase)) list.Children.Add(B(s, () => { win.Close(); a(); })); }
            Add("Новая доска", () => New("board")); Add("Новая заметка", () => New("note")); Add("Граф", () => Go("@")); Add("Настройки · Discord и сочетания клавиш", Preferences); Add("Тема", Theme); Add("Сохранить", Save);
            if (b.ParentId != "") { Add("Фрагмент кода", () => Tool("code")); foreach (var (s, a) in Commands()) Add(s, a); foreach (var (id, g, t) in modes) Add(ToolTipText(id, t), () => Tool(id)); }
        }
        q.TextChanged += (_, _) => Fill(); Fill(); win.Content = Box(ArrangeDock(Scroll(list), (q, Dock.Top))); win.Opened += (_, _) => q.Focus(); win.ShowDialog(this);
    }
    void Keys(object sender, KeyEventArgs e)
    {
        if (db == null) return;
        string chord = Chord(e);
        if (chord == bindings["Сохранить"] && chord.Contains("Ctrl+")) { Guard(Save); e.Handled = true; return; }
        if (e.Source is TextBox || FocusManager?.GetFocusedElement() is TextBox) return;
        if (e.Key == Key.F11 || e.Key == Key.Escape && WindowState == WindowState.FullScreen) { Full(); e.Handled = true; return; }
        var key = bindings.FirstOrDefault(p => p.Value == chord).Key;
        Action action = key switch { "Сохранить" => Save, "Команды" => Palette, "Чистый холст" => Clean, _ => null };
        if (action == null && b.ParentId != "")
        {
            int tool = Array.IndexOf(shortcuts.Keys.ToArray(), key);
            action = tool >= 0 && tool < 10 ? () => Tool(modes[tool].id) : key switch
            {
                "Отмена" => () => History("undo"),
                "Повтор" => () => History("redo"),
                "Копировать" => Copy,
                "Вставить" => Paste,
                "Дублировать" => Duplicate,
                "Группа" => Group,
                "Выделить всё" => Commands()[0].Item2,
                "Удалить" => Commands()[6].Item2,
                _ => e.Key switch { Key.Escape => () => Tool("select"), Key.Space => () => b.Space = true, _ => null }
            };
        }
        if (action != null) { Guard(action); e.Handled = true; }
    }
    List<Item> graphItems = []; int generation;
    async void Graph() { try { var c = db; var g = ++generation; var s = await Task.Run(() => c.Call(new { op = "graph" })); if (c != db || !b.Graph || g != generation) return; graphItems = s.Items.Select(i => i.Kind == "project" ? i with { Text = Path.GetFileNameWithoutExtension(path) } : i).ToList(); b.Edges = s.Edges; Filter(""); } catch (Exception e) { if (db != null) Error(e); } }
    void Filter(string k) { filterKind = k; b.Items = graphItems.Where(i => k == "" || i.Kind == k).ToList(); b.Refresh(); Inspector(); Dispatcher.UIThread.Post(() => { if (b.Graph) b.Fit(); }, DispatcherPriority.Loaded); }
}



