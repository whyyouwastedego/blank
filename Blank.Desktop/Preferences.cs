using Avalonia.Layout;
using System.Text.Json;
partial class Shell
{
    static string PreferencesFile => Path.Combine(home, "keyboard.json");
    static readonly Dictionary<string, string> shortcuts = new()
    {
        ["Выбор"] = "V",
        ["Рука"] = "H",
        ["Текст"] = "T",
        ["Стикер"] = "S",
        ["Прямоугольник"] = "R",
        ["Эллипс"] = "E",
        ["Рамка"] = "F",
        ["Связь"] = "A",
        ["Линия"] = "L",
        ["Перо"] = "P",
        ["Чистый холст"] = "Tab",
        ["Выделить всё"] = "Ctrl+A",
        ["Копировать"] = "Ctrl+C",
        ["Вставить"] = "Ctrl+V",
        ["Дублировать"] = "Ctrl+D",
        ["Группа"] = "Ctrl+G",
        ["Удалить"] = "Delete",
        ["Отмена"] = "Ctrl+Z",
        ["Повтор"] = "Ctrl+Shift+Z",
        ["Сохранить"] = "Ctrl+S",
        ["Команды"] = "Ctrl+K"
    };
    Dictionary<string, string> bindings = new(shortcuts);
    void ReadBindings()
    {
        if (!File.Exists(PreferencesFile)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(PreferencesFile));
            if (loaded != null && shortcuts.Keys.All(k => loaded.TryGetValue(k, out var chord) && !string.IsNullOrWhiteSpace(chord)) && loaded.Values.Distinct().Count() == loaded.Count) bindings = loaded;
        }
        catch (Exception e) when (e is JsonException or IOException) { }
    }
    static string Chord(KeyEventArgs e) => (e.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : "") + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "") + e.Key;
    void Preferences()
    {
        var w = ViewWindow("Настройки"); w.Width = 490; w.Height = 640;
        var discord = new ToggleSwitch { IsChecked = shareActivity, OnContent = "", OffContent = "", MinWidth = 0 };
        Avalonia.Automation.AutomationProperties.SetName(discord, "Показывать активность в Discord");
        var status = Label("", 12, true, Accent);
        void ShowStatus() => status.Text = shareActivity
            ? presence?.Status ?? "Подключение к Discord…" : "Отправка статуса отключена";
        ShowStatus();
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => ShowStatus();
        w.Opened += (_, _) => timer.Start();
        w.Closed += (_, _) => timer.Stop();
        var header = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                ArrangeDock(Label("Показывать активность в Discord", 14, true), (discord, Dock.Right)),
                status,
                Label("Blank отправляет только раздел и время сеанса.", 12, false, Secondary),
                Label("Видимость зависит от настроек Discord.", 12, false, Secondary),
                Rule(), Label("Сочетания клавиш", 14, true)
            }
        };
        var next = new Dictionary<string, string>(bindings);
        var list = new StackPanel { Spacing = 5 }; var help = Label("Выберите команду и нажмите новое сочетание.", 12, false, Secondary);
        string capture = null;
        void Refresh()
        {
            list.Children.Clear();
            foreach (var key in shortcuts.Keys)
            {
                var c = B(capture == key ? "Нажмите клавиши" : next[key], () => { capture = key; Refresh(); }, capture == key);
                c.Width = 158;
                list.Children.Add(ArrangeDock(Label(key), (c, Dock.Right)));
            }
        }
        w.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (capture == null) return;
            e.Handled = true;
            if (e.Key == Key.Escape) { capture = null; Refresh(); return; }
            if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return;
            var chord = Chord(e);
            if (e.Key is Key.Space or Key.F11 or Key.F4 || e.KeyModifiers.HasFlag(KeyModifiers.Meta)) { help.Text = "Это сочетание зарезервировано"; return; }
            if (next.Any(x => x.Key != capture && x.Value == chord)) { help.Text = "Занято командой «" + next.First(x => x.Value == chord).Key + "»"; return; }
            next[capture] = chord; capture = null; help.Text = "Нажмите «Сохранить», чтобы применить изменения."; Refresh();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var footer = Line(8, B("По умолчанию", () => { capture = null; next = new(shortcuts); Refresh(); }), B("Сохранить", () =>
        {
            bool enabled = discord.IsChecked == true;
            if (enabled != shareActivity)
            {
                if (enabled) File.Delete(DisablePresenceFile);
                else File.WriteAllText(DisablePresenceFile, "1");
                shareActivity = enabled;
                if (enabled) UpdatePresence();
                else { presence?.Dispose(); presence = null; }
            }
            File.WriteAllText(PreferencesFile, JsonSerializer.Serialize(next)); bindings = next; w.Close(); if (db != null) { Remember(); Editor(); }
        }, true));
        footer.Margin = new(0, 14, 0, 0); help.Margin = new(0, 0, 0, 14);
        header.Children.Add(help);
        Refresh(); w.Content = Box(ArrangeDock(Scroll(list), (header, Dock.Top), (footer, Dock.Bottom)), 20); w.ShowDialog(this);
    }
    string ToolTipText(string id, string fallback)
    {
        var k = Array.FindIndex(modes, m => m.id == id);
        if (k < 0 || k >= 10) return fallback;
        var key = shortcuts.Keys.ElementAt(k); return key + "   " + bindings[key];
    }
}
