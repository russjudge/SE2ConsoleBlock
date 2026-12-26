using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2ConsoleBlock.Game;

/// <summary>
/// The Console Block's settings on the terminal's Control page, under the game's own ones for the selected block (name,
/// on/off switch and so on). Shown only while one Console Block is the whole selection.
/// </summary>
internal sealed class ConsolePanel : UserControl
{
    private readonly BlockControlsScreen _screen;
    private readonly TextBlock _status = Text("", 18, FontWeight.SemiBold, wrap: true), _chosen = Text("", 14, FontWeight.SemiBold),
        _library = Text("", 14, wrap: true), _size = Text("", 14, wrap: true), _position = Text("", 14);
    private readonly StackPanel _list = new() { Spacing = 2 };
    private readonly TextBox _search = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _show, _step, _range;
    private readonly Button[] _screens;
    private static readonly string[] ScreenNames = { "Table top", "Front screen", "Rear screen" };
    private readonly DispatcherTimer _timer;
    private static readonly float[] Steps = { 0.05f, 0.25f, 1, 5 };
    private int _stepAt = 1;
    private ConsoleView? _now;
    private IReadOnlyList<BlueprintEntry>? _listed;
    private string _filter = "";

    /// <summary>UI thread, as the game builds its view: puts the panel below the list of the block's own settings.</summary>
    public static void AddTo(BlockControlsScreen screen)
    {
        var scroll = (screen.Content as Panel)?.Children.OfType<ScrollViewer>().FirstOrDefault();
        if (scroll?.Content is not Control list)
        {
            Log.Write("The Control page is laid out differently than expected; the Console Block's settings can't be shown.");
            return;
        }
        var panel = new ConsolePanel(screen);
        if (list is Panel shared)
        {
            shared.Children.Add(panel);   // another plugin got here first
            return;
        }
        scroll.Content = null;
        var both = new StackPanel();
        both.Children.Add(list);
        both.Children.Add(panel);
        scroll.Content = both;
    }

    private ConsolePanel(BlockControlsScreen screen)
    {
        _screen = screen;
        IsVisible = false;
        _show = Button("", () => Set(s => s with { Show = !s.Show }));
        _step = Button("", () => { _stepAt = (_stepAt + 1) % Steps.Length; Refresh(); });
        _range = Button("", () => Set(s => s with { Range = ConsoleSettings.Ranges[(Array.IndexOf(ConsoleSettings.Ranges, s.Range) + 1) % ConsoleSettings.Ranges.Length] }));
        _screens = Enumerable.Range(0, ConsoleSettings.Screens).Select(i => Button("", () => Set(s => s.WithMode(i, (ScreenMode)(((int)s.Mode(i) + 1) % 4))))).ToArray();

        var page = new StackPanel { Margin = new Thickness(0, 12, 0, 12), Spacing = 10, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        void Add(params Control[] controls) => page.Children.AddRange(controls);
        Add(Section("Hologram"), _status, Row(_show, Button("Remove", () => Set(s => s with { Blueprint = "", Title = "" }))));
        Add(Section("Blueprint"), _chosen, Row(Text("Search", 14), _search, Button("Refresh list", () => ConsoleBoard.RefreshWanted = true)), _library,
            new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), BorderThickness = new Thickness(1), Padding = new Thickness(6),
                Child = new ScrollViewer { Content = _list, Height = 230, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } },
            Text("The hologram is for show only. It can't be welded.", 13, wrap: true));
        Add(Section("Size"), _size,
            Row(Button("-10%", () => Resize(0.9f)), Button("-1%", () => Resize(0.99f)), Button("+1%", () => Resize(1 / 0.99f)), Button("+10%", () => Resize(1 / 0.9f))),
            Row(Button("Fit the table", () => Set(s => s with { Scale = 0 })), Button("Actual size", () => Set(s => s with { Scale = 1 }))));
        Add(Section("Position"),
            Row(Text("Step", 14), _step, _position),
            Pair("Sideways", "Left", "Right", (s, n) => s with { X = s.X + n * Steps[_stepAt] }),
            Pair("Height", "Down", "Up", (s, n) => s with { Y = s.Y + n * Steps[_stepAt] }),
            Pair("Distance", "Farther", "Closer", (s, n) => s with { Z = s.Z + n * Steps[_stepAt] }),
            Pair("Turn", "-15°", "+15°", (s, n) => s with { Yaw = s.Yaw + n * 15 }),
            Pair("Tilt", "-15°", "+15°", (s, n) => s with { Pitch = s.Pitch + n * 15 }),
            Pair("Roll", "-15°", "+15°", (s, n) => s with { Roll = s.Roll + n * 15 }),
            Row(Button("Back to the middle", () => Set(s => s with { X = 0, Y = 0, Z = 0, Yaw = 0, Pitch = 0, Roll = 0 }))),
            Text("Directions are as seen by somebody standing at the front screen.", 13, wrap: true));
        Add(Section("Screens"));
        for (int i = 0; i < _screens.Length; i++)
            Add(Labelled(ScreenNames[i], _screens[i]));
        Add(Labelled("Map range", _range), Text("Set a screen to \"LCD settings\" to use the game's own LCD settings for it.", 13, wrap: true));
        Content = page;

        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Hooks.Panel.Run(() => { _filter = _search.Text ?? ""; _listed = null; Refresh(); });
        };
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) => Hooks.Panel.Run(Refresh));
        _timer.Stop();   // that constructor starts it
        AttachedToVisualTree += (_, _) => { _timer.Start(); Hooks.Panel.Run(Refresh); };
        DetachedFromVisualTree += (_, _) => { _timer.Stop(); ConsoleBoard.Selected = null; };
    }

    /// <summary>The secure id of the selected block if it is a Console Block and nothing else is selected.</summary>
    private object? SelectedConsole() =>
        _screen.DataContext is ControlPanelViewModel vm && vm.BlockTerminalSelection is { Count: 1 } picked && picked[0] is ControlPanelEntityViewModel block
        && block.VisualsDetailModel?.BlockDefinition?.Guid == ConsoleBlocks.Id ? block.Model.EntityId : null;

    private void Set(Func<ConsoleSettings, ConsoleSettings> change)
    {
        Refresh();   // the selection may just have changed
        if (_now != null)
            ConsoleBoard.Commands.Enqueue(new ConsoleCommand(_now.Id, change));
    }

    /// <summary>From the size it is shown at now, which "Fit the table" doesn't put in the settings.</summary>
    private void Resize(float by)
    {
        Refresh();
        float now = _now != null && ConsoleBoard.Holograms.TryGetValue(_now.Id, out var h) ? h.Scale : 0;
        if (now > 0)
            Set(s => s with { Scale = Math.Clamp((s.Scale > 0 ? s.Scale : now) * by, ConsoleSettings.SmallestScale, 1) });
    }

    private void Refresh()
    {
        var selected = SelectedConsole();
        if (!Equals(selected, ConsoleBoard.Selected))
            ConsoleBoard.Selected = selected;
        IsVisible = selected != null;
        _now = selected != null && ConsoleBoard.Found is { } found && found.Key.Equals(selected)
            ? ConsoleBoard.Consoles.FirstOrDefault(p => p.Id == found.Id) : null;
        if (selected == null)
            return;
        IsEnabled = _now != null;
        var s = _now?.Settings ?? new ConsoleSettings();
        var h = _now != null && ConsoleBoard.Holograms.TryGetValue(_now.Id, out var shown) ? shown : null;
        _status.Text = _now == null ? "Waiting for the console..." : h == null ? "Waiting for the hologram..." : h.Status.Length > 0 ? h.Status : "Showing.";
        Label(_show, s.Show ? "Shown" : "Hidden");
        _chosen.Text = s.Blueprint.Length == 0 ? "None chosen" : s.Title;
        _library.Text = ConsoleBoard.LibraryStatus;
        _library.IsVisible = _library.Text.Length > 0;
        _size.Text = h is not { Blocks: > 0 } ? "Never larger than the blueprint itself."
            : $"{h.Scale * 100:0.#}% of the real size: {h.Size.X * h.Scale:0.##} x {h.Size.Y * h.Scale:0.##} x {h.Size.Z * h.Scale:0.##} m"
              + (h.LeftOut > 0 ? $". {h.LeftOut} of {h.Blocks} blocks can't be shown." : "");
        Label(_step, $"{Steps[_stepAt]:0.##} m");
        _position.Text = $"right {s.X:0.##} m, up {s.Y:0.##} m, closer {s.Z:0.##} m, turned {s.Yaw}° / {s.Pitch}° / {s.Roll}°";
        for (int i = 0; i < _screens.Length; i++)
            Label(_screens[i], s.Mode(i) switch { ScreenMode.Map => "Tactical map", ScreenMode.Ship => "Ship status", ScreenMode.Projection => "Projection", _ => "LCD settings" });
        Label(_range, s.Range >= 1000 ? $"{s.Range / 1000} km" : $"{s.Range} m");
        if (!ReferenceEquals(ConsoleBoard.Blueprints, _listed))
            ListBlueprints();
    }

    private void ListBlueprints()
    {
        _listed = ConsoleBoard.Blueprints;
        _list.Children.Clear();
        foreach (var b in _listed.Where(b => b.Title.Contains(_filter, StringComparison.CurrentCultureIgnoreCase)).Take(200))
        {
            var pick = Button($"{b.Title}   ({b.Blocks} blocks)", () => Set(s => s with { Blueprint = b.Id, Title = b.Title, Show = true, Scale = 0 }));
            pick.HorizontalAlignment = HorizontalAlignment.Stretch;
            pick.HorizontalContentAlignment = HorizontalAlignment.Left;
            pick.Padding = new Thickness(10, 4);
            _list.Children.Add(pick);
        }
    }

    private StackPanel Pair(string what, string less, string more, Func<ConsoleSettings, int, ConsoleSettings> change) =>
        Labelled(what, Button(less, () => Set(s => change(s, -1))), Button(more, () => Set(s => change(s, 1))));

    private static StackPanel Labelled(string what, params Control[] controls)
    {
        var label = Text(what, 14);
        label.Width = 110;
        return Row([label, .. controls]);
    }

    private static TextBlock Text(string text, double size, FontWeight weight = FontWeight.Normal, bool wrap = false) => new()
    {
        Text = text, FontSize = size, FontWeight = weight, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
    };

    private static TextBlock Section(string title)
    {
        var t = Text(title.ToUpperInvariant(), 13, FontWeight.Bold);
        t.Margin = new Thickness(0, 10, 0, 0);
        return t;
    }

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.AddRange(controls);
        return row;
    }

    private static Button Button(string label, Action onClick)
    {
        var b = new Button { Content = Text(label, 15, FontWeight.SemiBold), Padding = new Thickness(16, 7), MinWidth = 120 };
        b.Click += (_, _) => Hooks.Panel.Run(onClick);
        return b;
    }

    private static void Label(Button b, string text)
    {
        if (b.Content is TextBlock t && t.Text != text)
            t.Text = text;
    }
}
