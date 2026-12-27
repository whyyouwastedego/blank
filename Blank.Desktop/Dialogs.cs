using Avalonia.Layout;
using Avalonia.Platform.Storage;

partial class Shell
{
    // Dialogs share the editor palette and typography, including modal child windows.
    internal Window Dialog(string title, string description, string glyph, Control form, string confirm, Action<Window> accept, bool cancel = true)
    {
        var window = new Window
        {
            Title = title + " — Blank.",
            Width = 464,
            SizeToContent = SizeToContent.Height,
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
            ShowInTaskbar = false,
            RequestedThemeVariant = RequestedThemeVariant,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            FontFamily = FontFamily,
            FontSize = 13
        };
        var titleBar = ArrangeDock(
            Line(10, new Glyph(glyph, glyph == "alert" ? Brush.Parse(dark ? "#FFAD84" : "#BD4A19") : Accent, 20), Label(title, 16, true)),
            (Icon("close", "Закрыть", window.Close, false, 26, 16), Dock.Right));
        titleBar.PointerPressed += (_, e) => { if (!e.Handled && e.GetCurrentPoint(window).Properties.IsLeftButtonPressed) window.BeginMoveDrag(e); };
        var body = new StackPanel { Margin = new(22, 18, 22, 20), Children = { titleBar } };
        if (!string.IsNullOrEmpty(description))
        {
            var message = Label(description, 13, false, Secondary);
            message.TextWrapping = TextWrapping.Wrap; message.TextTrimming = TextTrimming.None;
            message.LineHeight = 20; message.Margin = new(0, 9, 0, 0); body.Children.Add(message);
        }
        if (form != null) { form.Margin = new(0, 16, 0, 0); body.Children.Add(form); }
        var buttons = Line(8); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new(0, 22, 0, 0);
        if (cancel) buttons.Children.Add(Press(Label("Отмена"), window.Close, null, Tint, null, 16, 34));
        var submit = Press(Label(confirm, 13, true, Brushes.White), () => accept(window), null, blue, Brush.Parse("#2156D4"), 18, 34);
        submit.IsDefault = true; submit.MinWidth = 88; buttons.Children.Add(submit); body.Children.Add(buttons);
        window.Content = new Border
        {
            Margin = new(14),
            CornerRadius = new(13),
            Background = panel,
            BorderBrush = dark ? Brush.Parse("#41454F") : line,
            BorderThickness = new(1),
            BoxShadow = BoxShadows.Parse("0 4 12 0 #35000000"),
            Child = body
        };
        window.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; window.Close(); } };
        return window;
    }
    internal Window ErrorDialog(Exception error)
    {
        var reason = error.Message;
        var message = error switch
        {
            UnauthorizedAccessException => "Нет доступа к файлу. Выберите папку, в которую можно сохранять файлы.",
            FileNotFoundException or DirectoryNotFoundException => "Файл или папка не найдены. Проверьте путь и повторите попытку.",
            InvalidDataException => "Файл повреждён или имеет неподдерживаемый формат. Попробуйте открыть другую копию.",
            _ => reason switch
            {
                "Project changed externally" => "Проект уже изменён в другом окне. Сохраните копию своих правок и откройте проект заново.",
                "Invalid project schema" or "Damaged database" or "Unsupported project format" => "Не удалось прочитать проект. Проверьте формат файла или откройте резервную копию.",
                "Invalid hierarchy" or "Missing parent" => "Выберите другую папку. Нельзя переместить папку внутрь себя или её дочерней папки.",
                "Invalid endpoint" => "Для связи нужны два объекта на одной доске.",
                _ => reason.Any(c => c >= 'А' && c <= 'я') && reason.Length < 210 ? reason : "Проверьте файл и повторите попытку. Технические сведения доступны ниже."
            }
        };
        Control details = null;
        if (message != reason && !string.IsNullOrWhiteSpace(reason))
        {
            var text = new SelectableTextBlock { Text = reason, Foreground = Secondary, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            details = new Expander
            {
                Header = "Подробности",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new ScrollViewer { MaxHeight = 140, Content = text }
            };
        }
        return Dialog("Не удалось выполнить действие", message, "alert", details, "Понятно", w => w.Close(), false);
    }
    Window errorWindow;
    void Error(Exception error)
    {
        if (errorWindow?.IsVisible == true) { errorWindow.Activate(); return; }
        var window = errorWindow = ErrorDialog(error);
        window.Closed += (_, _) => errorWindow = null;
        var owner = OwnedWindows.LastOrDefault(w => w.IsVisible) ?? this;
        if (owner.IsVisible) window.ShowDialog(owner); else window.Show();
    }
    static bool Occupied(string f) => File.Exists(f) || Directory.Exists(f) || Directory.Exists(f + ".assets") || File.Exists(f + ".assets");
    internal static string FreeName(string f)
    {
        var dir = Path.GetDirectoryName(f) ?? "";
        var stem = Path.GetFileNameWithoutExtension(f);
        for (var k = 2; ; k++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({k}).blank");
            if (!Occupied(candidate)) return candidate;
        }
    }
    TextBox DialogInput(string value)
    {
        var input = new TextBox { Text = value, FontSize = 14, Padding = new(10, 8), CornerRadius = new(6), BorderThickness = new(1), BorderBrush = line, Background = Tint, Foreground = Ink, CaretBrush = Ink, SelectionBrush = Brush.Parse("#554774E8"), SelectionForegroundBrush = Ink };
        foreach (var state in new[] { "", "Focused", "PointerOver" })
        {
            input.Resources["TextControlBackground" + state] = Tint;
            input.Resources["TextControlBorderBrush" + state] = state == "Focused" ? Accent : line;
            input.Resources["TextControlForeground" + state] = Ink;
        }
        return input;
    }
    internal Window NameConflict(string existing)
    {
        var suggested = FreeName(existing);
        var entry = DialogInput(Path.GetFileNameWithoutExtension(suggested));
        var warning = Label("", 12, false, Brush.Parse(dark ? "#FFB298" : "#B03028")); warning.IsVisible = false;
        var form = new StackPanel { Spacing = 6, Children = { entry, warning } };
        void Invalid(string message) { warning.Text = message; warning.IsVisible = true; entry.Focus(); }
        entry.TextChanged += (_, _) => warning.IsVisible = false;
        var dialog = Dialog("Это имя уже занято", $"«{Path.GetFileName(existing)}» останется без изменений. Укажите имя нового проекта.", "folder", form, "Продолжить", w =>
        {
            var name = (entry.Text ?? "").Trim();
            if (name.EndsWith(".blank", StringComparison.OrdinalIgnoreCase)) name = name[..^6].Trim();
            if (name.Length == 0 || name.Length > 245 || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                System.Text.RegularExpressions.Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                Invalid("Укажите допустимое имя файла."); return;
            }
            var path = Path.Combine(Path.GetDirectoryName(existing) ?? "", name + ".blank");
            if (Occupied(path)) { Invalid("Это имя тоже занято. Попробуйте другое."); return; }
            w.Close(path);
        });
        dialog.Opened += (_, _) => { entry.Focus(); entry.SelectAll(); };
        return dialog;
    }
    async Task<string> ProjectDestination(string defaultName)
    {
        var selected = (await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Место для проекта",
            SuggestedFileName = defaultName,
            DefaultExtension = "blank",
            ShowOverwritePrompt = false,
            FileTypeChoices = [new FilePickerFileType("Проект Blank") { Patterns = ["*.blank"] }]
        }))?.TryGetLocalPath();
        if (selected == null) return null;
        if (!selected.EndsWith(".blank", StringComparison.OrdinalIgnoreCase)) selected += ".blank";
        return Occupied(selected) ? await NameConflict(selected).ShowDialog<string>(this) : selected;
    }
    void Ask(string title, string value, Action<string> ok)
    {
        var input = DialogInput(value);
        var dialog = Dialog(title, null, "pen", input, "Готово", w => { w.Close(); Guard(() => ok(input.Text ?? "")); });
        dialog.Opened += (_, _) => { input.Focus(); input.SelectAll(); }; dialog.ShowDialog(this);
    }
}
