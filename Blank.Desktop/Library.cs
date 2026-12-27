using Avalonia.Layout;
using Avalonia.Platform.Storage;
partial class Shell
{
    bool firstLibrary = true;
    internal void StartPage(IEnumerable<string> files = null)
    {
        var grid = new Grid { ColumnDefinitions = new("312,*"), Background = panel, ClipToBounds = true };
        var side = new StackPanel { Spacing = 7, Margin = new(32, 94, 32, 32) };
        var create = Primary("plus", "Новый проект", () => Pick(true)); create.HorizontalAlignment = HorizontalAlignment.Stretch; side.Children.Add(create);
        side.Children.Add(Entry("folder", "Открыть проект", () => Pick(false), height: 38));
        side.Children.Add(Entry("archive", "Распаковать архив", Import, height: 38));
        side.Children.Add(Rule()); side.Children.Add(Entry("board", "Создать учебную доску", Tutorial));
        grid.Children.Add(new Border { Child = side, Background = bg, BorderBrush = line, BorderThickness = new(0, 0, 1, 0) });
        var main = new StackPanel { Spacing = 17, MaxWidth = 860, Margin = new(54, 34) };
        var q = new TextBox(); var searchBox = Field(q, "search", "Найти проект"); searchBox.Width = 214;
        main.Children.Add(ArrangeDock(Label("Недавние проекты", 22, true), (searchBox, Dock.Right)));
        var list = new StackPanel { Spacing = 0 }; main.Children.Add(list);
        void Recent()
        {
            list.Children.Clear();
            foreach (var f in (files ?? Recents()).Where(x => Path.GetFileNameWithoutExtension(x).Contains(q.Text ?? "", StringComparison.OrdinalIgnoreCase)))
            {
                var info = new FileInfo(f); var icon = new Border { CornerRadius = new(9), Width = 38, Height = 38, Background = Active, Child = new Glyph("board", Accent, 20), Margin = new(0, 0, 15, 0) };
                var copy = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { Label(Path.GetFileNameWithoutExtension(f), 15, true), Label(info.DirectoryName, 12, false, Secondary) } };
                var content = ArrangeDock(copy, (icon, Dock.Left), (Line(20, Label(info.LastWriteTime.ToString("dd.MM.yyyy   HH:mm"), 12, false, Secondary), new Glyph("forward", Secondary, 14)), Dock.Right));
                var btn = Press(content, () => Load(f), null, null, null, 10, 73); btn.HorizontalAlignment = btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                list.Children.Add(new Border { Height = 1, Background = line }); list.Children.Add(btn);
            }
            if (list.Children.Count == 0)
            {
                var empty = Label(q.Text?.Length > 0 ? "Нет совпадений" : "Создайте проект или откройте файл .blank", 14, false, Secondary); empty.Margin = new(0, 26); list.Children.Add(empty);
            }
        }
        q.TextChanged += (_, _) => Recent(); Recent();
        var scroll = Scroll(main); Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        var waves = new LibraryWaves(dark, firstLibrary, FontFamily);
        firstLibrary = false;
        Grid.SetColumnSpan(waves, 2);
        grid.Children.Add(waves);
        grid.AddHandler(PointerPressedEvent, (_, e) => { if (waves.Skip()) e.Handled = true; },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        grid.AddHandler(KeyDownEvent, (_, _) => waves.Skip(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        grid.PointerMoved += (_, e) => waves.Hover(e.GetPosition(waves));
        grid.PointerExited += (_, _) => waves.Hover(new(-1, -1));
        Content = ArrangeDock(grid, (Header(false), Dock.Top));
    }
    async void Tutorial()
    {
        try
        {
            if (await ProjectDestination("Мастерская.blank") is not string f) return;

            Seed(f); Load(f); Avalonia.Threading.Dispatcher.UIThread.Post(() => b.Fit(), Avalonia.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception e) { Error(e); }
    }
    internal static void Seed(string f)
    {
        if (File.Exists(f)) throw new IOException("Файл уже существует"); using (var core = new Core(f))
        {
            var board = core.Call(new { op = "list" }).Items.Single() with { Text = "Путь идеи" };
            var n = new Item { Kind = "note", Text = "Первый проект", Body = "# Первый проект\n\nДвойной щелчок по карточке открывает связанную заметку.\n\n## План работы\n\n- [ ] Собрать наблюдения\n- [ ] Сформулировать идею\n- [ ] Проверить её на практике\n\nВыберите объект на доске, чтобы добавить свою связь.\n\n> Сдвигайте холст с зажатым пробелом." };
            Item Node(string k, int x, int y, int w, int h, string t, string color = "", double size = 16) => new() { Kind = k, Text = t, X = x, Y = y, W = w, H = h, Parent = board.Id, Font = size, Color = color };
            var start = Node("sticky", 0, 108, 188, 158, "Что хочется улучшить?", "#FFE595", 19);
            var middle = Node("sticky", 274, 108, 188, 158, "Какие есть варианты?", "#BBE9D7", 19);
            var end = Node("sticky", 548, 108, 188, 158, "Как проверить результат?", "#BBD6FF", 19);
            Item Link(Item from, Item to) => new() { Parent = board.Id, Kind = "edge", A = from.Id, B = to.Id, Stroke = "#8590A2" };
            Item[] put = [board,n,start,middle,end,Link(start,middle),Link(middle,end),
                    Node("text",-14,0,700,72,"От вопроса к решению",size:34),
                    Node("card",0,332,245,90,n.Text) with{Note=n.Id},
                    Node("text",274,332,466,102,"Откройте заметку двойным щелчком. Добавьте стикер клавишей S и свяжите его стрелкой.",size:16)];
            core.Call(new { op = "edit", put }); var camera = new Camera(146, 130, 1.1);
            var session = new Session(board.Id, [board.Id, n.Id], new() { { board.Id, camera } });
            core.Call(new { op = "state", value = System.Text.Json.JsonSerializer.Serialize(session) });
        }
    }
}

