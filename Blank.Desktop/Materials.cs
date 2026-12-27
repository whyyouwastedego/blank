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
    internal void TypeOnBoard(Item item)
    {
        finishTyping?.Invoke();
        if (item.Kind == "edge") { Ask("Подпись", item.Text, s => Edit([item with { Text = s }])); return; }
        var host = center; var board = b; var ink = board.TextColor(item);
        var overlay = new Canvas { ClipToBounds = true };
        int pad = BoardGeometry.Pad(item);
        var edit = new TextBox
        {
            Text = item.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = BoardGeometry.Family,
            FontSize = Math.Clamp(item.Font, 6, 300),
            Padding = new(pad),
            MinHeight = 0,
            MinWidth = 0,
            Background = Brushes.Transparent,
            Foreground = ink,
            CaretBrush = ink,
            SelectionBrush = Brush.Parse("#553977FA"),
            SelectionForegroundBrush = ink,
            BorderThickness = new(0),
            BorderBrush = Brushes.Transparent,
            FocusAdorner = null,
            RenderTransformOrigin = RelativePoint.TopLeft,
            VerticalContentAlignment = VerticalAlignment.Top,
            UseLayoutRounding = false,
            Opacity = item.Opacity
        };
        foreach (var suffix in new[] { "", "Focused", "PointerOver", "Disabled" })
        {
            edit.Resources["TextControlBackground" + suffix] = Brushes.Transparent;
            edit.Resources["TextControlBorderBrush" + suffix] = Brushes.Transparent;
            edit.Resources["TextControlForeground" + suffix] = ink;
        }
        ScrollViewer.SetHorizontalScrollBarVisibility(edit, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(edit, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        bool done = false;
        void Position()
        {
            if (done) return;
            var live = BoardGeometry.Measure(item with { Text = edit.Text ?? "" }, true);
            board.Editing = live; board.InvalidateVisual();
            edit.Width = live.W; edit.Height = live.H;
            var half = new Point(live.W / 2, live.H / 2);
            var middle = BoardGeometry.Center(live) * board.Zoom + new Point(board.PanX, board.PanY);
            edit.RenderTransform = new MatrixTransform(Matrix.CreateTranslation(-half.X, -half.Y) *
                Matrix.CreateRotation(live.Angle * Math.PI / 180) * Matrix.CreateScale(board.Zoom, board.Zoom) *
                Matrix.CreateTranslation(middle.X, middle.Y));
        }
        void Finish(bool apply)
        {
            if (done) return;
            done = true; finishTyping = null;
            board.Editing = null; host.Children.Remove(overlay); board.InvalidateVisual();
            if (apply && Find(item.Id) is Item old && old.Text != edit.Text)
                Guard(() => Edit([BoardGeometry.Measure(item with { Text = edit.Text ?? "" }, true)]));
        }
        overlay.Children.Add(edit); host.Children.Add(overlay); Position();
        finishTyping = () => Finish(true);
        edit.TextChanged += (_, _) => Position();
        edit.LostFocus += (_, _) => Finish(true);
        edit.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                e.Handled = true; Finish(e.Key == Key.Enter); board.Focus();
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
