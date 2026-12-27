using Avalonia.Layout;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Automation;
using Avalonia.Threading;
using H = Avalonia.Layout.HorizontalAlignment;
using V = Avalonia.Layout.VerticalAlignment;
partial class Shell
{
    IBrush Ink => Brush.Parse(dark ? "#F0F1F4" : "#20232A");
    IBrush Secondary => Brush.Parse(dark ? "#A6ABB7" : "#666D7A");
    IBrush Tint => Brush.Parse(dark ? "#30333B" : "#F3F4F7");
    IBrush Hover => Brush.Parse(dark ? "#393C45" : "#EDEFF3");
    IBrush Active => Brush.Parse(dark ? "#24365F" : "#E9F0FF");
    IBrush Accent => Brush.Parse(dark ? "#91B4FF" : "#215BE5");
    TextBlock Label(string s, double size = 13, bool bold = false, IBrush ink = null)
    {
        var t = L(s, size, bold); t.Foreground = ink ?? Ink; return t;
    }
    static StackPanel Line(double gap, params Control[] c) { var p = Row(c); p.Spacing = gap; p.VerticalAlignment = V.Center; return p; }
    Border Rule(bool vertical = false) => new() { Background = line, Width = vertical ? 1 : double.NaN, Height = vertical ? 20 : 1, Margin = vertical ? new(5, 0) : new(0, 8), VerticalAlignment = V.Center };
    Button Press(Control content, Action action, string tip = null, IBrush rest = null, IBrush hover = null, int pad = 8, int height = 32)
    {
        var btn = new Button { Content = content, Background = rest ?? Brushes.Transparent, BorderThickness = new(0), CornerRadius = new(7), Padding = new(pad, 0), Height = height, MinHeight = 0, MinWidth = 0, VerticalAlignment = V.Center, HorizontalContentAlignment = H.Center, VerticalContentAlignment = V.Center, Cursor = new Cursor(StandardCursorType.Hand) };
        btn.Template = new FuncControlTemplate<Button>((owner, ns) =>
        {
            var p = new ContentPresenter { Name = "PART_ContentPresenter", Content = owner.Content, HorizontalContentAlignment = owner.HorizontalContentAlignment, VerticalContentAlignment = V.Center, Background = owner.Background, CornerRadius = owner.CornerRadius, Padding = owner.Padding };
            ns.Register(p.Name, p);
            p.PointerEntered += (_, _) => p.Background = hover ?? Hover;
            p.PointerExited += (_, _) => p.Background = rest ?? Brushes.Transparent;
            return p;
        });
        if (tip != null) { ToolTip.SetTip(btn, tip); AutomationProperties.SetName(btn, tip); }
        btn.Click += (_, _) => Guard(action); return btn;
    }
    new Button Icon(string icon, string tip, Action action, bool selected = false, int side = 32, double size = 17)
    {
        var c = Press(new Glyph(icon, selected ? Accent : Secondary, size), action, tip, selected ? Active : null, null, 0, side); c.Width = side; return c;
    }
    Button Entry(string key, string text, Action action, bool on = false, string tip = null, int height = 34)
    {
        var mark = new Glyph(key, on ? Accent : Secondary, 16) { Margin = new(0, 0, 10, 0) };
        var c = Press(ArrangeDock(Label(text, 13, on, on ? Accent : Ink), (mark, Dock.Left)), action, tip, on ? Active : null, on ? Active : null, 10, height);
        c.HorizontalAlignment = c.HorizontalContentAlignment = H.Stretch; return c;
    }
    Button Primary(string icon, string text, Action a)
    {
        var c = Press(Line(8, new Glyph(icon, Brushes.White), Label(text, 13, true, Brushes.White)), a, null, blue, Brush.Parse("#154ED6"), 14, 36); return c;
    }
    Border Field(TextBox t, string icon, string hint)
    {
        t.PlaceholderText = hint; t.Padding = new(2, 0); t.MinHeight = 0; t.Height = 30; t.Background = Brushes.Transparent; t.VerticalContentAlignment = V.Center; t.BorderThickness = new(0); t.FontSize = 13; t.Foreground = Ink;
        var prefix = new Glyph(icon, Secondary, 16) { Margin = new(9, 0, 5, 0) };
        var f = new Border { CornerRadius = new(7), BorderThickness = new(1), BorderBrush = Tint, Background = Tint, Child = ArrangeDock(t, (prefix, Dock.Left)) };
        t.GotFocus += (_, _) => f.BorderBrush = Accent; t.LostFocus += (_, _) => f.BorderBrush = Tint; return f;
    }
    Control Wordmark(double size)
    {
        var word = Label("Blank", size, true); word.FontWeight = FontWeight.ExtraBold; word.LetterSpacing = -size * .055;
        var dot = new Border { Background = blue, Width = size * .205, Height = size * .205, CornerRadius = new(10), Margin = new(1, size * .54, 0, 0) };
        var symbol = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M2 1 H59 C78 1 89 12 89 26 C89 36 84 43 76 46 C88 49 94 58 94 70 C94 87 81 99 61 99 H2 V76 H55 V63 H2 V40 H55 V27 H2 Z"), Width = size * .86, Height = size * .9, Stretch = Stretch.Uniform, Fill = blue, Margin = new(0, 0, size * .18, 0) };
        return Line(0, symbol, word, dot);
    }
    Button ThemeButton() => Icon(dark ? "sun" : "moon", dark ? "Светлая тема" : "Тёмная тема", Theme);
    Border Header(bool editor)
    {
        var min = Icon("minus", "Свернуть", () => WindowState = WindowState.Minimized, false, 36, 16);
        void Maximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var max = Icon("rect", "Размер окна", Maximize, false, 36, 13);
        var close = Press(new Glyph("close", Secondary, 17), Close, "Закрыть", null, Brush.Parse(dark ? "#782E3D" : "#FFE0E0"), 0, 36); close.Width = 36;
        var actions = Line(2, Icon("keyboard", "Сочетания клавиш", Preferences), ThemeButton(), Rule(true), min, max, close);
        var first = Line(5); if (editor) first.Children.Add(Press(Wordmark(21), Home, "К проектам")); else first.Children.Add(Label("   Библиотека", 12, true, Secondary));
        Control middle = new Border();
        if (editor)
        {
            first.Children.Add(Icon("left", "Панель проекта", () => Toggle(true)));
            first.Children.Add(Rule(true));
            var name = Label(Path.GetFileNameWithoutExtension(path), 13, true); name.MaxWidth = 155;
            first.Children.Add(Press(Line(8, name, new Glyph("down", Secondary, 13)), ProjectMenu, "Меню проекта"));
            first.Children.Add(Rule(true));
            actions.Children.Insert(0, Press(Line(7, new Glyph("search", Secondary, 15), Label(bindings["Команды"], 11, true, Secondary)), Palette, "Команды", Tint, null, 10, 29));
            actions.Children.Insert(1, Icon("right", "Свойства", () => Toggle(false)));
            middle = Scroll(tbar, true); middle.MaxWidth = 560; middle.HorizontalAlignment = H.Left;
        }
        var header = new Border { Background = panel, BorderBrush = line, BorderThickness = new(0, 0, 0, 1), Height = 51, Padding = new(10, 0, 6, 0), Child = ArrangeDock(middle, (first, Dock.Left), (actions, Dock.Right)) };
        header.PointerPressed += (_, e) => { if (!e.Handled && e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) { if (e.ClickCount == 2) Maximize(); else BeginMoveDrag(e); } };
        return header;
    }
    void Menu(Control anchor, params (string key, string name, Action a)[] options)
    {
        var menu = new ContextMenu();
        foreach (var (key, name, action) in options)
        {
            var m = new MenuItem { Header = name, Icon = new Glyph(key, Secondary, 16) }; m.Click += (_, _) => Guard(action); menu.Items.Add(m);
        }
        menu.Open(anchor);
    }
    void ProjectMenu() => Menu(tbar, ("home", "Все проекты", Home), ("disk", "Сохранить   Ctrl S", Save), ("archive", "Создать архив", Archive), ("import", "Добавить файл", FileIn), ("export", "Экспорт доски", Export));
    void CreateMenu(Control c) { if (b.ParentId != "") Menu(c, ("board", "Новая доска", () => New("board")), ("note", "Заметка Markdown", () => New("note")), ("folder", "Новая папка", () => New("folder")), ("text", "Фрагмент кода", () => Tool("code"))); else Menu(c, ("board", "Новая доска", () => New("board")), ("note", "Заметка Markdown", () => New("note")), ("folder", "Новая папка", () => New("folder"))); }
    void Tabs()
    {
        tbar.Children.Clear();
        foreach (var id in tabs.ToArray())
        {
            var doc = Find(id); if (doc == null) continue;
            bool on = active == id;
            var label = Label(doc.Text, 13, on, on ? Ink : Secondary); label.MaxWidth = 132;
            var tab = Press(Line(8, new Glyph(doc.Kind, on ? Accent : Secondary, 16), label), () => Go(id), doc.Text, null, null, 7, 30);
            var remove = Icon("close", "Закрыть вкладку", () => { tabs.Remove(id); Go(active == id ? tabs.LastOrDefault() ?? "@" : active); }, false, 22, 14);
            tbar.Children.Add(new Border { BorderBrush = on ? blue : Brushes.Transparent, BorderThickness = new(0, 2, 0, 0), Child = Line(0, tab, remove), Height = 50, Padding = new(3, 0, 5, 0), Background = on ? Tint : Brushes.Transparent });
        }
        var plus = Icon("plus", "Создать", () => CreateMenu(tbar)); tbar.Children.Add(plus);
    }
    StackPanel sidebarTabs; Button graphLink; bool layers;
    internal static string Kind(string k) => k switch { "project" => "Проект", "code" => "Код", "board" => "Доска", "folder" => "Папка", "note" => "Заметка", "edge" => "Связь", "sticky" => "Стикер", "pen" => "Рисунок", "url" => "Ссылка", "rect" => "Прямоугольник", "ellipse" => "Эллипс", "frame" => "Рамка", "image" => "Изображение", "line" => "Линия", "text" => "Текст", "file" => "Файл", "card" => "Карточка", _ => "Объект" };
    Border Sidebar()
    {
        var head = new StackPanel { Spacing = 14, Margin = new(0, 3, 0, 14) };
        head.Children.Add(Field(search, "search", "Поиск по проекту"));
        sidebarTabs = Line(2); var add = Icon("plus", "Добавить доску, заметку или папку", () => CreateMenu(sidebarTabs), false, 28);
        head.Children.Add(ArrangeDock(sidebarTabs, (add, Dock.Right)));
        var footer = new StackPanel { Spacing = 3 }; footer.Children.Add(Rule());
        graphLink = Entry("graph", "Граф проекта", () => Go("@")); footer.Children.Add(graphLink);
        footer.Children.Add(Entry("import", "Добавить файл", FileIn));
        footer.Children.Add(Entry("archive", "Сохранить архив", Archive));
        return new Border { Child = ArrangeDock(Scroll(tree), (head, Dock.Top), (footer, Dock.Bottom)), Background = panel, BorderBrush = line, BorderThickness = new(0, 0, 1, 0), Padding = new(12, 13, 9, 12) };
    }
    void TreeHeader()
    {
        sidebarTabs.Children.Clear();
        foreach (bool showLayers in new[] { false, true })
        {
            bool current = layers == showLayers;
            sidebarTabs.Children.Add(Press(Label(showLayers ? "Слои" : "Файлы", 13, true, current ? Ink : Secondary), () => { layers = showLayers; Tree(); }, null, current ? Tint : null, null, 10, 28));
        }
        graphLink.Opacity = b.Graph ? 1 : .85;
    }
    static LinearGradientBrush Glaze(string a, string b, string c, bool diagonal = false) => new()
    {
        StartPoint = new(0, 0, RelativeUnit.Relative),
        EndPoint = new(diagonal ? 1 : 0, 1, RelativeUnit.Relative),
        GradientStops = new() { new(Color.Parse(a), 0), new(Color.Parse(b), .55), new(Color.Parse(c), 1) }
    };
    Border Float(Control content, int pad = 4, int radius = 10)
    {
        var corner = new CornerRadius(radius + 5);
        var light = new RadialGradientBrush
        {
            RadiusX = new RelativeScalar(110, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(49, RelativeUnit.Absolute),
            GradientStops = new() { new(Color.Parse(dark ? "#22FFFFFF" : "#ADFFFFFF"), 0), new(Color.Parse("#00FFFFFF"), 1) }
        };
        var sheen = new Border
        {
            IsHitTestVisible = false,
            Background = light,
            CornerRadius = corner,
            Opacity = 0,
            Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(130) } }
        };
        var body = new Border
        {
            CornerRadius = corner,
            ClipToBounds = true,
            BackdropEffect = new BlurEffect { Radius = 13 },
            Background = dark ? Glaze("#CE41454D", "#C5282B32", "#D3292D35") : Glaze("#EFFFFFFF", "#C7F6F9FF", "#E4FFFFFF"),
            BorderThickness = new(1),
            BorderBrush = dark ? Glaze("#81FFFFFF", "#16FFFFFF", "#47D3E1FF", true) : Glaze("#FFFFFFFF", "#99B9C7DB", "#FFFFFFFF", true),
            Child = new Grid { Children = { sheen, new Border { Padding = new(pad), Child = content } } }
        };
        var outer = new Border { Child = body, CornerRadius = corner, BoxShadow = BoxShadows.Parse(dark ? "0 6 16 0 #47000000, 0 1 3 0 #38000000" : "0 5 16 0 #17233855, 0 1 3 0 #1F263B5B") };
        outer.PointerMoved += (_, e) => { var p = e.GetPosition(body); light.Center = light.GradientOrigin = new RelativePoint(p.X, p.Y * .27, RelativeUnit.Absolute); sheen.Opacity = 1; };
        outer.PointerExited += (_, _) => sheen.Opacity = 0;
        return outer;
    }
    Border tray, scaleBar;
    void PlaceChrome(bool graph)
    {
        void Mount(Control c, H horizontal, V vertical, double x, double y)
        {
            c.HorizontalAlignment = horizontal; c.VerticalAlignment = vertical; c.Margin = new(x, y); center.Children.Add(c);
        }
        if (!graph)
        {
            Mount(Float(Line(1, Icon("undo", "Отменить   " + bindings["Отмена"], () => History("undo")), Icon("redo", "Повторить   " + bindings["Повтор"], () => History("redo"))), 3), H.Left, V.Top, 18, 16);
            tray = Float(tools, 6, 13); Mount(tray, H.Center, V.Bottom, 0, 24);
            var export = Primary("export", "Экспорт", Export); Mount(export, H.Right, V.Top, 18, 17);
        }
        zoom = Label("", 12, true); zoom.TextAlignment = TextAlignment.Center; zoom.Width = 47;
        var reset = Press(zoom, () => Scale(1 / b.Zoom), "Масштаб 100%", null, null, 0, 30);
        scaleBar = Float(Line(0, Icon("minus", "Уменьшить", () => Scale(.8), false, 28), reset, Icon("plus", "Увеличить", () => Scale(1.25), false, 28), Rule(true), Icon("fit", "Показать всё", b.Fit, false, 30)), 3);
        Mount(scaleBar, H.Right, V.Bottom, 18, 32);
        Adapt();
    }
    void Adapt()
    {
        if (scaleBar == null) return;
        var width = center.Bounds.Width;
        scaleBar.Margin = new Thickness(16, 0, 16, !b.Graph && width < 1040 ? 96 : 32);
        if (tray == null) return; var size = Math.Clamp((int)((width - 94) / 13), 27, 39);
        foreach (var btn in tools.Children.OfType<Button>()) { btn.Width = btn.Height = size; }
    }
    void DockTools()
    {
        tools.Children.Clear(); tools.Spacing = 2;
        foreach (var (id, _, tip) in modes)
        {
            if (id is "text" or "edge" or "file") tools.Children.Add(Rule(true));
            var on = id == b.Tool; var btn = Press(new Glyph(id, on ? Brushes.White : Ink, 20), () => Tool(id), ToolTipText(id, tip), on ? Glaze("#568CFF", "#2867F0", "#1854DA") : null, on ? blue : null, 0, 39);
            btn.Width = 39; btn.CornerRadius = new(12); tools.Children.Add(btn);
        }
        b.Cursor = new Cursor(b.Tool switch { "hand" => StandardCursorType.Hand, "select" => StandardCursorType.Arrow, "text" => StandardCursorType.Ibeam, _ => StandardCursorType.Cross }); Adapt();
    }
    double sidebarWidth = 246;
    bool autoInspector = true, clean;
    void ShowProps(bool show)
    {
        right.IsVisible = show && !clean;
        layout.ColumnDefinitions[3].Width = new(right.IsVisible ? 270 : 0);
    }
    void Toggle(bool l)
    {
        clean = false;
        if (l)
        {
            if (left.IsVisible) sidebarWidth = Math.Clamp(left.Bounds.Width, 218, 380);
            left.IsVisible = !left.IsVisible; var col = layout.ColumnDefinitions[0];
            col.MinWidth = left.IsVisible ? 218 : 0; col.Width = new(left.IsVisible ? sidebarWidth : 0); layout.ColumnDefinitions[1].Width = new(left.IsVisible ? 3 : 0);
        }
        else { autoInspector = false; ShowProps(!right.IsVisible); }
    }
    void Clean()
    {
        if (clean) { clean = false; if (!left.IsVisible) Toggle(true); ShowProps(!autoInspector || b.Graph || b.Selected.Count > 0 || b.ParentId == ""); }
        else { if (left.IsVisible) Toggle(true); clean = true; ShowProps(false); }
    }
}



