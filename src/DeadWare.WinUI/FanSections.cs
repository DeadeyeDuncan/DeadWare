using DeadWare.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DeadWare.WinUI;

/// <summary>
/// What the front fans' card needs of the state (lighting 6): how the box is lit (<see cref="FanRoutes"/>), whether the host is switching it,
/// the saved front fans settings, the shared colour and the desk effect's kind (which decide whether own colours show).
/// </summary>
internal sealed record FanCard(string Route, bool Switching, FanSettings Settings, string SharedColour, EffectKind DeskKind)
{
    /// <summary>DeadWare lights the fans now: Effect, Colours, Brightness and Colour correction are live only then.</summary>
    public bool Driven => Route == FanRoutes.Driven && !Switching;
}

/// <summary>
/// The front fans' Effect and Colours sections (design 10.2), which go on the card of the Corsair Lighting Node Pro. They only render: every
/// sentence is <see cref="FanTexts"/>' or <see cref="FanEffectCatalogue"/>'s, the order of an option list is <see cref="FanEffectCatalogue.Shown"/>'s,
/// and whether the colour rows are live is <see cref="FanTexts.ColoursAreLive"/>'s. A choice goes at once; a slider goes through
/// <see cref="TuningSlider"/>, the page's own commit pattern (at most once per 100 ms while dragged, its last value on release). Every
/// change is a <see cref="SetFanEffectRequest"/> with the effect's whole settings; a colour row opens the page's colour picker (see
/// <c>LightingPage.OpenFanColour</c>); Play First Light now is a <see cref="PlayFansRequest"/>. Both sections are dimmed and disabled while the
/// fans are not driven.
/// </summary>
internal sealed class FanSections
{
    private const double DimmedOpacity = 0.38;
    // The colour rows' order and the fan each stands for (0 bottom, 1 middle, 2 top): top first, as the mockup.
    private static readonly (int Fan, string Name)[] Rows = [(2, FanTexts.TopFan), (1, FanTexts.MiddleFan), (0, FanTexts.BottomFan)];

    private readonly DispatcherQueue queue;
    private readonly Action<HostMessage, Action<Reply>?> send;
    private readonly Action<int, string, FrameworkElement> openColour;
    private readonly ComboBox effect = new() { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 240, MaxWidth = TuningSlider.MaxRowWidth };
    private readonly Dictionary<string, ComboBoxItem> effectItems = new(StringComparer.Ordinal);
    private readonly TextBlock description = LightingPage.Muted(""), noSettings = LightingPage.Muted(FanTexts.NoSettings), coloursLine = LightingPage.Muted("");
    private readonly StackPanel settingRows = new() { Spacing = 8 };
    private readonly Button play = new() { Content = FanTexts.PlayButton, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel colourRows = new() { Spacing = 4 };
    private readonly Border[] dots = new Border[3];
    private readonly Button[] pickers = new Button[3], buttons = new Button[3];
    // The shown effect's controls by setting key, made when the effect changes. rows: the row of each setting, for "every".
    private readonly Dictionary<string, TuningSlider> sliders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RadioButtons> choices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FrameworkElement> rows = new(StringComparer.Ordinal);
    // The value each choice shows now: the user's pick, or the state's.
    private readonly Dictionary<string, string> chosen = new(StringComparer.Ordinal);
    private FanCard? card;
    private string? builtFor;
    // effectSending: effect picks on their way, while which a state doesn't move the drop-down. choiceSending: the same for option picks.
    private int effectSending, choiceSending;
    private bool syncing, enabled;

    /// <param name="queue">The page's queue, for the sliders' throttles.</param>
    /// <param name="send">The page's send: the reply comes back on the UI thread, and not at all from a client the page no longer follows.</param>
    /// <param name="openColour">The page's colour picker, for a fan (0 bottom, 1 middle, 2 top), the row's name and the control to open under.</param>
    public FanSections(DispatcherQueue queue, Action<HostMessage, Action<Reply>?> send, Action<int, string, FrameworkElement> openColour)
    {
        this.queue = queue;
        this.send = send;
        this.openColour = openColour;

        // The drop-down: each group's name as a heading that can't be chosen, then its effects, as the catalogue lists them.
        AutomationProperties.SetName(effect, "Effect");
        foreach (string group in FanEffectCatalogue.Groups)
        {
            var members = FanEffectCatalogue.All.Where(info => info.Group == group).ToArray();
            if (members.Length == 0) continue;
            effect.Items.Add(new ComboBoxItem { Content = group, IsEnabled = false, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            foreach (var info in members)
            {
                var item = new ComboBoxItem { Content = info.Name, Tag = info.Id };
                effectItems[info.Id] = item;
                effect.Items.Add(item);
            }
        }
        effect.SelectionChanged += (_, _) => PickEffect();
        play.Click += (_, _) => { if (enabled) send(new PlayFansRequest(), null); };
        LightingPage.Show(play, false);
        LightingPage.Show(noSettings, false);
        Effect = Section("Effect", effect, description, settingRows, noSettings, play);

        for (int i = 0; i < Rows.Length; i++)
        {
            var (fan, name) = Rows[i];
            var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9) };
            var swatch = new Button { Padding = new Thickness(4), Content = dot, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var button = new Button { VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(swatch, name);
            AutomationProperties.SetName(button, name);
            swatch.Click += (_, _) => Pick(fan, name, swatch);
            button.Click += (_, _) => Pick(fan, name, button);
            var row = new Grid { ColumnSpacing = 12, MaxWidth = TuningSlider.MaxRowWidth, HorizontalAlignment = HorizontalAlignment.Stretch };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(label, 1);
            Grid.SetColumn(button, 2);
            row.Children.Add(swatch);
            row.Children.Add(label);
            row.Children.Add(button);
            colourRows.Children.Add(row);
            dots[i] = dot;
            pickers[i] = swatch;
            buttons[i] = button;
        }
        Colours = Section("Colours", colourRows, coloursLine);
    }

    /// <summary>The Effect section: the drop-down, the description, the settings and Play First Light now.</summary>
    public Border Effect { get; }

    /// <summary>The Colours section: the three fans' rows and the line under them.</summary>
    public Border Colours { get; }

    /// <summary>
    /// Shows the fans' card from the state: both sections for the fans' device, none for any other (null). Both are dimmed while the fans are
    /// not driven, and disabled with them, and while the host isn't running.
    /// </summary>
    public void Update(FanCard? next, bool live)
    {
        card = next;
        LightingPage.Show(Effect, next is not null);
        LightingPage.Show(Colours, next is not null);
        if (next is null) return;
        enabled = live && next.Driven;
        Effect.Opacity = Colours.Opacity = next.Driven ? 1 : DimmedOpacity;
        ShowEffect();
        ShowColours();
    }

    /// <summary>Disables every control while the host isn't running, dropping waiting changes; the values stay as they were.</summary>
    public void Disable()
    {
        enabled = false;
        effect.IsEnabled = play.IsEnabled = false;
        foreach (var slider in sliders.Values)
        {
            slider.Cancel();
            slider.Slider.IsEnabled = false;
        }
        foreach (var group in choices.Values) group.IsEnabled = false;
        foreach (var (picker, button) in pickers.Zip(buttons)) picker.IsEnabled = button.IsEnabled = false;
    }

    /// <summary>Ends the sliders' drags and sends their waiting changes now, as when the page is hidden.</summary>
    public void Leave()
    {
        foreach (var slider in sliders.Values) slider.Leave();
    }

    private string ShownEffect => FanEffectCatalogue.Find(card?.Settings.Effect) is { } info ? info.Id : FanEffectCatalogue.Follow;

    private void ShowEffect()
    {
        if (card is not { } shown) return;
        var info = FanEffectCatalogue.Find(ShownEffect)!;
        effect.IsEnabled = enabled;
        if (effectSending == 0 && effectItems.TryGetValue(info.Id, out var item) && !ReferenceEquals(effect.SelectedItem, item))
        {
            syncing = true;
            try { effect.SelectedItem = item; }
            finally { syncing = false; }
        }
        if (description.Text != info.Description) description.Text = info.Description;
        if (builtFor != info.Id) Build(info);
        bool settingsShown = info.Settings.Count > 0;
        LightingPage.Show(noSettings, !settingsShown);
        LightingPage.Show(settingRows, settingsShown);
        LightingPage.Show(play, info.Id == FanEffectCatalogue.FirstLight);
        play.IsEnabled = enabled;
        // Task 15 minor 7: while a picked effect is on its way the shown effect's settings stay disabled (PickEffect), so none of them can send
        // a change naming the old effect after the pick.
        bool settingsEnabled = enabled && effectSending == 0;
        var values = FanEffectCatalogue.Filled(info.Id, shown.Settings.Settings?.GetValueOrDefault(info.Id));
        foreach (var setting in info.Settings)
        {
            string value = values[setting.Key];
            if (setting.Options is null) sliders[setting.Key].Show(int.TryParse(value, out int number) ? number : setting.Default ?? 0, settingsEnabled);
            else
            {
                // A pick of the user's on its way holds its own value, so a state that is older doesn't put the old one back.
                if (choiceSending == 0) chosen[setting.Key] = value;
                var group = choices[setting.Key];
                group.IsEnabled = settingsEnabled;
                int at = FanEffectCatalogue.Shown(setting).Select(option => option.Value).ToList().IndexOf(chosen[setting.Key]);
                if (group.SelectedIndex != at)
                {
                    syncing = true;
                    try { group.SelectedIndex = at; }
                    finally { syncing = false; }
                }
            }
        }
        ShowEvery(info);
    }

    /// <summary>A setting with a rule (Every, while Plays is "Again and again") shows only while <see cref="FanSettingRules.IsShown"/> says so.</summary>
    private void ShowEvery(FanEffectInfo info)
    {
        foreach (var setting in info.Settings)
            if (rows.TryGetValue(setting.Key, out var row)) LightingPage.Show(row, FanSettingRules.IsShown(setting, chosen));
    }

    /// <summary>The controls of an effect's settings, in the catalogue's order; the options of a choice in <see cref="FanEffectCatalogue.Shown"/>'s.</summary>
    private void Build(FanEffectInfo info)
    {
        builtFor = info.Id;
        foreach (var slider in sliders.Values) slider.Cancel();
        sliders.Clear();
        choices.Clear();
        rows.Clear();
        chosen.Clear();
        settingRows.Children.Clear();
        foreach (var setting in info.Settings)
        {
            FrameworkElement row;
            if (setting.Options is null)
            {
                var slider = new TuningSlider(queue, send, setting.Label, 100, 10, value => new SetFanEffectRequest(info.Id, Whole(setting.Key, value)), format: _ => "");
                sliders[setting.Key] = slider;
                row = SliderRow(setting, slider);
            }
            else
            {
                var group = new RadioButtons { MaxColumns = 2, SelectedIndex = -1 };
                AutomationProperties.SetName(group, setting.Label);
                foreach (var option in FanEffectCatalogue.Shown(setting)) group.Items.Add(new RadioButton { Content = option.Label, Tag = option.Value });
                string key = setting.Key;
                group.SelectionChanged += (_, _) => PickOption(info.Id, key, group);
                choices[key] = group;
                chosen[key] = FanEffectCatalogue.Filled(info.Id, null)[key];
                row = new StackPanel { Spacing = 4, Children = { Label(setting.Label), group } };
            }
            rows[setting.Key] = row;
            settingRows.Children.Add(row);
        }
    }

    /// <summary>A slider's row: the <see cref="TuningSlider"/>'s own Root (its label and slider, parented once there), and under it the two end labels, low and high.</summary>
    private static StackPanel SliderRow(FanSetting setting, TuningSlider slider)
    {
        var ends = new Grid { MaxWidth = TuningSlider.MaxRowWidth, HorizontalAlignment = HorizontalAlignment.Stretch };
        ends.ColumnDefinitions.Add(new ColumnDefinition());
        ends.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var high = LightingPage.Muted(setting.High ?? "");
        Grid.SetColumn(high, 1);
        ends.Children.Add(LightingPage.Muted(setting.Low ?? ""));
        ends.Children.Add(high);
        return new StackPanel { Spacing = 2, Children = { slider.Root, ends } };
    }

    /// <summary>The effect's whole settings as the controls show them, with one slider's new value in place of its own (none: every slider as it shows).</summary>
    private Dictionary<string, string> Whole(string? key = null, int value = 0)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, slider) in sliders) all[name] = (name == key ? value : slider.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (name, picked) in chosen) all[name] = picked;
        return all;
    }

    /// <summary>The value the last state has for a setting of an effect, defaults filled in; null for none.</summary>
    private string? StateValue(string effectId, string key) =>
        card is null ? null : FanEffectCatalogue.Filled(effectId, card.Settings.Settings?.GetValueOrDefault(effectId)).GetValueOrDefault(key);

    /// <summary>The user's effect goes at once with that effect's saved settings (its defaults where none); a refused one puts the drop-down back.</summary>
    private void PickEffect()
    {
        if (syncing || !enabled || card is not { } shown || effect.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        if (id == shown.Settings.Effect) return;
        var settings = new Dictionary<string, string>(FanEffectCatalogue.Filled(id, shown.Settings.Settings?.GetValueOrDefault(id)), StringComparer.Ordinal);
        // Task 15 minor 7: the old effect's sliders drop a value waiting in their throttles and end a drag, and they and its options are disabled
        // until the pick is answered and a state shows it (ShowEffect), so no change naming the old effect follows this pick.
        foreach (var slider in sliders.Values)
        {
            slider.Cancel();
            slider.Slider.IsEnabled = false;
        }
        foreach (var group in choices.Values) group.IsEnabled = false;
        effectSending++;
        send(new SetFanEffectRequest(id, settings), reply =>
        {
            effectSending--;
            // The state carrying an accepted change follows its reply; until it is here the older one would put the drop-down back.
            if (!reply.Ok || card?.Settings.Effect == id) ShowEffect();
        });
    }

    /// <summary>The user's option goes at once with every other setting as it shows; a refused one puts the options back.</summary>
    private void PickOption(string effectId, string key, RadioButtons group)
    {
        if (syncing || !enabled || builtFor != effectId || group.SelectedItem is not RadioButton { Tag: string value }) return;
        if (chosen.TryGetValue(key, out var current) && current == value) return;
        chosen[key] = value;
        if (FanEffectCatalogue.Find(effectId) is { } info) ShowEvery(info);
        choiceSending++;
        send(new SetFanEffectRequest(effectId, Whole()), reply =>
        {
            choiceSending--;
            // The state carrying an accepted change follows its reply; until it is here the older one would put the options back.
            if (!reply.Ok || StateValue(effectId, key) == value) ShowEffect();
        });
    }

    private void ShowColours()
    {
        if (card is not { } shown) return;
        string effectId = ShownEffect;
        bool live = FanTexts.ColoursAreLive(effectId, shown.DeskKind);
        colourRows.Opacity = live ? 1 : DimmedOpacity;
        for (int i = 0; i < Rows.Length; i++)
        {
            int fan = Rows[i].Fan;
            string? own = shown.Settings.OwnColors is { } colours && fan < colours.Count ? colours[fan] : null;
            dots[i].Background = new SolidColorBrush(LightingPage.ToColor(live && own is not null ? own : shown.SharedColour));
            string text = own is not null ? FanTexts.OwnColour : FanTexts.SharedColour;
            if (!Equals(buttons[i].Content, text)) buttons[i].Content = text;
            pickers[i].IsEnabled = buttons[i].IsEnabled = enabled && live;
        }
        string line = FanTexts.ColoursLine(effectId, shown.DeskKind);
        if (coloursLine.Text != line) coloursLine.Text = line;
    }

    private void Pick(int fan, string name, FrameworkElement anchor)
    {
        if (!enabled || card is null || !FanTexts.ColoursAreLive(ShownEffect, card.DeskKind)) return;
        openColour(fan, name, anchor);
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };

    /// <summary>A section: a line above it, then its heading and rows, as the card's other sections.</summary>
    private static Border Section(string heading, params UIElement[] rows)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Label(heading));
        foreach (var row in rows) panel.Children.Add(row);
        return new Border
        {
            Child = panel, Padding = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
        };
    }
}
