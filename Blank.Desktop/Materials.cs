using Avalonia.Layout;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Avalonia.Media.Imaging;
using Markdig;
using System.IO.Compression;
using System.Diagnostics;
partial class Shell
{
    TextBox MarkdownInput(Item n)
    {
        var input = new TextBox { Text = n.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 175, FontFamily = "Consolas", Padding = new(12) };
        input.TextChanged += (_, _) =>
        {
            if (Find(n.Id) is Item old && old.Body != input.Text && input.IsAttachedToVisualTree()) Guard(() =>
            {
                all = db.Call(new { op = "edit", put = new[] { old with { Body = input.Text ?? "" } } }).Items;
            });
        }; return input;
    }
    void Note(Item n)
    {
        var input = MarkdownInput(n); input.AcceptsTab = true; input.BorderThickness = new(0); input.Background = panel; input.FontSize = 15; input.Padding = new(22, 20);
        var grid = new Grid { ColumnDefinitions = new("*") }; grid.Children.Add(input);
        var preview = ReadingPane(); Grid.SetColumn(preview, 2);
        var divider = new Border { Background = line }; Grid.SetColumn(divider, 1);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        var count = Label("", 12, false, Secondary);
        void Changed()
        {
            count.Text = $"Знаков   {(input.Text ?? "").Length}";
            timer.Stop(); if (grid.Children.Contains(preview)) timer.Start();
        }
        timer.Tick += (_, _) => { timer.Stop(); if (grid.Children.Contains(preview)) Guard(() => preview.NavigateToString(Page(input.Text ?? ""))); };
        input.TextChanged += (_, _) => Changed(); grid.DetachedFromVisualTree += (_, _) => timer.Stop();

        void Preview()
        {
            if (grid.Children.Contains(preview)) { timer.Stop(); grid.Children.Remove(preview); grid.Children.Remove(divider); grid.ColumnDefinitions = new("*"); }
            else { grid.ColumnDefinitions = new("*,1,*"); grid.Children.Add(divider); grid.Children.Add(preview); Changed(); }
        }
        void Wrap(string before, string after = "")
        {
            int start = Math.Min(input.SelectionStart, input.SelectionEnd), end = Math.Max(input.SelectionStart, input.SelectionEnd);
            var selected = input.SelectedText ?? ""; input.SelectedText = before + selected + after;
            input.Focus(); input.SelectionStart = start + before.Length; input.SelectionEnd = end + before.Length;
        }
        async void Download() { try { if (await Dest(n.Text + ".md") is string f) Write(f, System.Text.Encoding.UTF8.GetBytes(input.Text ?? "")); } catch (Exception e) { Error(e); } }
        var actions = Line(2, B("H", () => Wrap("## "), false, "Заголовок"), B("B", () => Wrap("**", "**"), false, "Полужирный"), B("☐", () => Wrap("- [ ] "), false, "Список задач"), B("</>", () => Wrap("```\n", "\n```"), false, "Блок кода"), Icon("url", "Ссылка", () => Wrap("[", "](https://)")), Rule(true), Icon("right", "Предпросмотр", Preview), Icon("export", "Экспорт Markdown", Download));
        center.Children.Add(ArrangeDock(grid, (Box(ArrangeDock(Label(n.Text, 14, true), (actions, Dock.Right))), Dock.Top)));
        props.Children.Add(Label("Заметка", 15, true)); props.Children.Add(count); props.Children.Add(Entry("right", "Предпросмотр", Preview)); props.Children.Add(Rule()); props.Children.Add(Label("На досках", 13, true));
        foreach (var link in all.Where(i => i.Note == n.Id)) props.Children.Add(Entry("board", Find(link.Parent)?.Text + " · " + link.Text, () => Jump(link)));
        var linked = all.Where(t => t.Kind == "note" && t.Id != n.Id && (n.Body.Contains("[[" + t.Text + "]]") || t.Body.Contains("[[" + n.Text + "]]"))).ToArray();
        if (linked.Length > 0) { props.Children.Add(Rule()); props.Children.Add(Label("Связанные заметки", 13, true)); foreach (var t in linked) props.Children.Add(Entry("note", t.Text, () => Go(t.Id))); }
        Changed(); input.Focus();
    }
    static Uri Web(string s) { if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http")) throw new IOException("Нужна ссылка HTTP или HTTPS"); return u; }
    void Open(Item i)
    {
        if (b.Graph) { Jump(Find(i.Id) ?? i); return; }
        if (i.Kind is not ("image" or "file" or "code" or "url") && Find(i.Note) != null) { Go(i.Note); return; }
        if (i.Kind == "url") { Browser(Web(i.Text)); return; }
        if (i.Kind is "file" or "image") { ViewMaterial(i); return; }
        if (i.Kind == "code") { CodeWindow(i); return; }
        if (!i.Locked) TypeOnBoard(i);
    }
    Action finishTyping;
    void TypeOnBoard(Item item)
    {
        finishTyping?.Invoke();
        if (item.Kind == "edge") { Ask("Подпись", item.Text, s => Edit([item with { Text = s }])); return; }
        var host = center;
        var edit = new TextBox
        {
            Text = item.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            FontSize = Math.Clamp(item.Font * b.Zoom, 12, 64),
            Padding = new(Math.Clamp((item.Kind == "text" ? 9 : 15) * b.Zoom, 6, 32)),
            Background = panel,
            Foreground = Ink,
            BorderBrush = blue,
            BorderThickness = new(1.5),
            CornerRadius = new(6),
            MaxHeight = Math.Max(110, b.Bounds.Height * .7),
            MinHeight = 48,
            Width = Math.Clamp(item.W * b.Zoom, 160, Math.Max(170, b.Bounds.Width - 32))
        };
        void Position()
        {
            double x = item.X * b.Zoom + b.PanX, y = item.Y * b.Zoom + b.PanY;
            edit.Margin = new(Math.Clamp(x, 2, Math.Max(2, host.Bounds.Width - edit.Width - 6)), Math.Clamp(y, 2, Math.Max(2, host.Bounds.Height - 95)), 0, 0);
        }
        Position(); host.Children.Add(edit);
        bool done = false;
        void Finish(bool apply)
        {
            if (done) return; done = true; finishTyping = null;
            host.Children.Remove(edit);
            if (apply && Find(item.Id) is Item old && old.Text != edit.Text) Guard(() => Edit([old with { Text = edit.Text ?? "" }]));
        }
        finishTyping = () => Finish(true);
        edit.LostFocus += (_, _) => Finish(true);
        edit.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                e.Handled = true; Finish(e.Key == Key.Enter); b.Focus();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() => { if (!done) { Position(); edit.Focus(); edit.SelectAll(); } }, DispatcherPriority.Loaded);
    }
    void Write(string f, byte[] bytes) { if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) throw new IOException("Файл проекта занят"); File.WriteAllBytes(f, bytes); }
    async void FileIn() { try { if (await Source() is string f) Attach(f, (b.Bounds.Width / 2 - b.PanX) / b.Zoom - 90, (b.Bounds.Height / 2 - b.PanY) / b.Zoom - 55); } catch (Exception e) { Error(e); } }
    void Export()
    {
        var d = new Window { Title = "Экспорт доски", Width = 350, Height = 145, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var row = Row(); foreach (var ext in new[] { "png", "pdf", "svg" }) row.Children.Add(B(ext.ToUpperInvariant(), () => { d.Close(); Capture(ext); }, ext == "png"));
        d.Content = new StackPanel { Margin = new(18), Spacing = 10, Children = { L("Вся доска без сетки и выделения"), row } }; d.ShowDialog(this);
    }
    async void Capture(string ext)
    {
        try
        {
            if (b.ParentId == "") throw new IOException("Откройте доску"); if (await Dest("Доска." + ext) is not string f) return;
            var items = b.Items.ToList(); var project = path; var theme = dark;
            var bytes = await Task.Run(() => BoardExport.Render(items, theme, ext, i => ResourceStream(project, i)));
            Write(f, bytes);
        }
        catch (Exception e) { Error(e); }
    }
}
