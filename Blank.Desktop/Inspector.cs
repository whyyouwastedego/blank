using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using System.Globalization;
using H = Avalonia.Layout.HorizontalAlignment;
using V = Avalonia.Layout.VerticalAlignment;
partial class Shell
{
    bool noteTab;
    void InspectObjects(List<Item> set)
    {
        var i = set[0]; var ids = set.Select(x => x.Id).ToHashSet(); var project = db;
        var note = Find(i.Note);
        props.Spacing = 0;
        void Add(Control c) => props.Children.Add(c);
        void Apply(Func<Item, Item> fn, bool refresh = true)
        {
            if (project != db) return;
            var items = all.Where(x => ids.Contains(x.Id)).Select(x => x.Kind == "text" && x.WrapWidth < 0 ? BoardGeometry.Measure(x) : x).Select(fn).Select(x => BoardGeometry.Measure(x, true)).Where(x => x != Find(x.Id)).ToList();
            if (items.Count == 0) return;
            if (refresh) { Edit(items); return; }
            all = db.Call(new { op = "edit", put = items }).Items;
            if (b.ParentId == i.Parent) { b.Items = all.Where(x => x.Parent == b.ParentId).ToList(); b.Refresh(); Tree(); }
        }
        void Layer(string layer) { all = db.Call(new { op = "edit", layer, ids }).Items; Reload(); }
        void Divide() { Add(new Border { Height = 1, Background = line, Margin = new(0, 13, 0, 13) }); }
        void Heading(string text) { var title = Label(text, 13, true); title.Margin = new(0, 0, 0, 7); Add(title); }
        void Choose(string label, Control value)
        {
            var row = ArrangeDock(Label(label, 12.5, false, Secondary), (value, Dock.Right)); row.Height = 33; Add(row);
        }
        void Tab(string name, bool second, StackPanel strip)
        {
            var active = noteTab == second;
            var caption = Label(name, 13, true, active ? Ink : Secondary); Control title = second && note != null ? Line(6, caption, new Border { Width = 5, Height = 5, Background = Accent, CornerRadius = new(3) }) : caption;
            var tab = Press(title, () => { noteTab = second; Inspector(); }, null, null, null, 1, 34);
            strip.Children.Add(new Border { Child = tab, Padding = new(0, 0, 0, 3), BorderThickness = new(0, 0, 0, 2), BorderBrush = active ? Accent : Brushes.Transparent });
        }
        if (set.Count != 1) noteTab = false;
        var strip = Line(20); Tab("Свойства", false, strip); if (set.Count == 1) Tab("Заметка", true, strip);
        var close = Icon("close", "Скрыть панель", () => Toggle(false), false, 26, 15);
        Add(new Border { Child = ArrangeDock(strip, (close, Dock.Right)), BorderBrush = line, BorderThickness = new(0, 0, 0, 1), Margin = new(0, 0, 0, 14) });
        if (noteTab)
        {
            if (note != null)
            {
                Add(ArrangeDock(Label(note.Text, 15, true), (Icon("edge", "Открыть во вкладке", () => Go(note.Id)), Dock.Right)));
                var editor = MarkdownInput(note); editor.Margin = new(0, 12); editor.MinHeight = 360; editor.FontFamily = FontFamily; editor.FontSize = 14; editor.Padding = new(3, 7); editor.Background = Brushes.Transparent; editor.BorderThickness = new(0); editor.IsReadOnly = i.Locked; Add(editor);
                Divide(); if (!i.Locked) Add(Entry("close", "Отвязать от объекта", () => Apply(x => x with { Note = "" })));
            }
            else if (!i.Locked)
            {
                Add(Entry("plus", "Создать заметку", () => Ask("Название заметки", "Заметка", s => { var n = new Item { Kind = "note", Text = s }; Edit([n, i with { Note = n.Id }]); })));
                var notes = all.Where(n => n.Kind == "note").ToList(); if (notes.Count > 0) { Divide(); Heading("Привязать существующую"); }
                foreach (var n in notes) Add(Entry("note", n.Text, () => Apply(x => x with { Note = n.Id })));
            }
            else Add(Label("Заметка не привязана", 13, false, Secondary));
            return;
        }
        var type = set.Count == 1 ? Kind(i.Kind) : "Выбрано " + set.Count;
        var actions = Line(1, Icon(i.Locked ? "lock" : "unlock", i.Locked ? "Разблокировать" : "Заблокировать", () => Apply(x => x with { Locked = !i.Locked }), i.Locked, 28, 16));
        if (!i.Locked) actions.Children.Add(Icon("more", "Действия", () => Menu(actions,
            ("copy", "Дублировать", Duplicate), ("front", "На передний план", () => Layer("front")),
            ("back", "На задний план", () => Layer("back")), ("trash", "Удалить", Commands()[6].Item2)), false, 28, 17));
        Add(ArrangeDock(Line(9, new Glyph(i.Kind, Secondary, 17), Label(type, 14, true)), (actions, Dock.Right)));
        if (i.Locked) return;
        if (set.Count > 1)
        {
            Add(Entry("layers", i.Group == "" ? "Сгруппировать" : "Разгруппировать", () => { if (i.Group == "") Group(); else Apply(x => x with { Group = "" }); }));
            Add(Line(3, B("По левому краю", () => Apply(x => x with { X = set.Min(n => n.X) })), B("По верху", () => Apply(x => x with { Y = set.Min(n => n.Y) }))));
        }
        if (i.Kind is not ("file" or "image" or "line" or "pen"))
        {
            bool multiline = i.Kind is "sticky" or "text" or "frame";
            var content = new TextBox
            {
                Text = i.Text,
                PlaceholderText = i.Kind == "edge" ? "Подпись связи" : "Название",
                Foreground = Ink,
                Background = Brushes.Transparent,
                BorderThickness = new(0),
                BorderBrush = line,
                CornerRadius = new(0),
                FontSize = 13,
                Padding = new(1, 6),
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = 33,
                MaxHeight = 115,
                AcceptsReturn = multiline,
                Margin = new(0, 4, 0, 4)
            };
            void SaveText() { if (content.Text != Find(i.Id)?.Text) Guard(() => Apply(x => x with { Text = content.Text ?? "" }, false)); }
            content.LostFocus += (_, _) => SaveText();
            content.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Escape) { content.Text = Find(i.Id)?.Text; e.Handled = true; b.Focus(); }
                if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { SaveText(); e.Handled = true; b.Focus(); }
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Add(content);
        }
        if (i.Kind is "image" or "file" or "code" or "url") Add(Entry("edge", "Открыть материал", () => Open(i)));
        if (i.Kind == "edge")
        {
            void Options(string caption, string selected, (string k, string t)[] choices, Func<Item, string, Item> change)
            {
                Button btn = null;
                var name = choices.FirstOrDefault(x => x.k == selected).t ?? choices[0].t;
                btn = Press(Line(8, Label(name), new Glyph("down", Secondary, 13)), () => Menu(btn, choices.Select(v => (v.k == selected ? "check" : "edge", v.t, (Action)(() => Apply(x => change(x, v.k))))).ToArray()), null, null, null, 5, 28);
                Choose(caption, btn);
            }
            Divide(); Heading("Соединение");
            (string, string)[] ports = [("auto", "Авто"), ("left", "Слева"), ("right", "Справа"), ("top", "Сверху"), ("bottom", "Снизу")];
            Options("Линия", i.Route, [("straight", "Прямая"), ("elbow", "Ломаная"), ("curve", "Кривая")], (x, v) => x with { Route = v });
            Options("Начало", i.StartPort, ports, (x, v) => x with { StartPort = v });
            Options("Конец", i.EndPort, ports, (x, v) => x with { EndPort = v });
            Options("Стрелка", i.Arrow, [("end", "В конце"), ("start", "В начале"), ("both", "С двух сторон"), ("none", "Нет")], (x, v) => x with { Arrow = v });
        }
        else
        {
            Divide();
            TextBox fontInput = null;
            Control Value(string prefix, double value, Func<Item, double, Item> change, string unit = "")
            {
                var initial = value.ToString("0.##"); var t = new TextBox
                {
                    Text = initial,
                    FontSize = 12.5,
                    MinWidth = 0,
                    Width = 59,
                    Height = 27,
                    MinHeight = 0,
                    TextAlignment = TextAlignment.Right,
                    VerticalContentAlignment = V.Center,
                    Foreground = Ink,
                    Background = Brushes.Transparent,
                    Padding = new(1, 0),
                    BorderThickness = new(0)
                };
                if (unit == "px") fontInput = t;
                var row = Line(2); if (prefix != "") row.Children.Add(Label(prefix, 11, false, Secondary)); row.Children.Add(t); if (unit != "") row.Children.Add(Label(unit, 12, false, Secondary));
                var field = new Border { Child = row, CornerRadius = new(4), Padding = new(4, 1), Background = Brushes.Transparent, VerticalAlignment = V.Center };
                field.PointerEntered += (_, _) => field.Background = Tint; field.PointerExited += (_, _) => field.Background = Brushes.Transparent;
                void Commit()
                {
                    if (t.Text == initial) return;
                    if (!double.TryParse(t.Text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || !double.IsFinite(d)) { t.Text = initial; return; }
                    try
                    {
                        Apply(x => change(x, d), false); initial = d.ToString("0.##"); t.Text = initial;
                        if (prefix is "W" or "H" && fontInput != null && Find(i.Id) is Item updated)
                            fontInput.Text = updated.Font.ToString("0.##");
                    }
                    catch (Exception ex) { t.Text = initial; Error(ex); }
                }
                t.GotFocus += (_, _) => t.SelectAll(); t.LostFocus += (_, _) => Commit();
                t.KeyDown += (_, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { if (e.Key == Key.Escape) t.Text = initial; else Commit(); e.Handled = true; b.Focus(); } };
                return field;
            }
            Choose("Позиция", Line(5, Value("X", i.X, (x, v) => x with { X = v }), Value("Y", i.Y, (x, v) => x with { Y = v })));
            if (i.Kind == "text")
            {
                var dimensions = Label($"{i.W:0.#} × {i.H:0.#}", 12, false, Secondary); dimensions.Margin = new(0, 0, 6, 0);
                Choose("Размер", dimensions);
                if (i.WrapWidth > 0) Add(Entry("text", "По ширине текста", () => Apply(x => x with { WrapWidth = 0 })));
            }
            else Choose("Размер", Line(5, Value("W", i.W, (x, v) => BoardGeometry.WithSize(x, Math.Clamp(v, 1, 1e9), x.H)), Value("H", i.H, (x, v) => BoardGeometry.WithSize(x, x.W, Math.Clamp(v, 1, 1e9)))));
            Choose("Поворот", Value("", i.Angle, (x, v) => x with { Angle = v }, "°"));
            Choose("Непрозрачность", Value("", i.Opacity * 100, (x, v) => x with { Opacity = Math.Clamp(v / 100, 0, 1) }, "%"));
            if (i.Kind is not ("image" or "line" or "pen")) Choose("Размер текста", Value("", i.Font, (x, v) => x with { Font = Math.Clamp(v, 6, 300) }, "px"));
        }
        if (i.Kind != "image")
        {
            Divide();
            void PaintRow(string label, bool stroke, string fallback)
            {
                var value = stroke ? i.Stroke : i.Color; var hex = string.IsNullOrWhiteSpace(value) ? fallback : value;
                var sample = new Border { Width = 16, Height = 16, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = Brush.Parse("#50868C99"), Background = Brush.Parse(hex) };
                var code = Label(hex == "Transparent" ? "Нет" : hex.TrimStart('#').ToUpperInvariant(), 12); code.FontFamily = "Consolas"; code.Width = 63;
                Button pick = null;
                pick = Press(Line(8, sample, code, new Glyph("down", Secondary, 13)), () => PaletteFor(pick, hex, color => Apply(x => stroke ? x with { Stroke = color } : x with { Color = color })), label, null, null, 5, 28);
                Choose(label, pick);
            }
            if (i.Kind is not ("line" or "edge" or "pen")) PaintRow("Заливка", false, i.Kind switch { "sticky" => "#FFE595", "text" or "frame" => "Transparent", _ => dark ? "#303036" : "#FFFFFF" });
            if (i.Kind is not ("sticky" or "text")) PaintRow("Обводка", true, i.Kind is "edge" or "line" or "pen" ? (dark ? "#F5F5F5" : "#24252A") : (dark ? "#626B7D" : "#A5AFBF"));
        }
    }
    void PaletteFor(Control anchor, string initial, Action<string> apply)
    {
        var p = new StackPanel { Spacing = 9 }; var popup = new Flyout { Content = p, Placement = PlacementMode.BottomEdgeAlignedRight };
        void Pick(string s) { popup.Hide(); apply(s); }
        var input = new TextBox { Text = initial, Width = 186, FontFamily = "Consolas", MaxLength = 12 };
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { var hex = input.Text?.Trim() ?? ""; if (!hex.StartsWith('#')) hex = "#" + hex; if (Color.TryParse(hex, out var parsed)) { e.Handled = true; Guard(() => Pick(hex)); } else input.BorderBrush = Brushes.IndianRed; } };
        p.Children.Add(input);
        foreach (var palette in new[] { "FFFFFF DFE2E9 9BA3B3 586070 30353F 101216", "FFE595 FFC1B1 BBE9D7 BBD6FF D9C8FC F8BFD4", "ECAC28 F07258 28AD83 2964ED 8663D2 D95786" })
        {
            var row = Line(6);
            foreach (var c in palette.Split(' '))
            {
                var hex = "#" + c; var chip = new Border { Width = 26, Height = 26, CornerRadius = new(5), Background = Brush.Parse(hex), BorderThickness = new(hex == initial ? 2 : 1), BorderBrush = hex == initial ? Accent : line };
                row.Children.Add(Press(chip, () => Pick(hex), hex, null, null, 0, 26));
            }
            p.Children.Add(row);
        }
        p.Children.Add(Line(6, B("По умолчанию", () => Pick("")), B("Нет", () => Pick("Transparent"))));
        popup.ShowAt(anchor);
    }
}

