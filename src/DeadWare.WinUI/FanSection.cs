using DeadWare.App;
using DeadWare.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DeadWare.WinUI;

/// <summary>
/// Settings → Lighting's front fans heading (design 10.3): the switch with its state line, caution line, red line and take-over dialog, and the choice of
/// what the box shows once DeadWare has let go. It only renders: every decision about the switch comes from <see cref="FanSwitchFlow"/> (each handler calls
/// one of its methods and sends exactly what its answer says), every sentence from <see cref="FanTexts"/>. The fans' mode never changes without the owner's
/// say-so: "driven" is sent only after the dialog's Drive the front fans.
/// </summary>
internal sealed class FanSection
{
    private readonly MonitorSession session;
    private readonly Func<XamlRoot?> root;
    private readonly FanSwitchFlow flow = new();
    private readonly DispatcherQueue queue;

    private readonly ToggleSwitch toggle = new() { OnContent = FanTexts.SwitchLabel, OffContent = FanTexts.SwitchLabel, MinWidth = 0 };
    private readonly TextBlock stateLine = new() { TextWrapping = TextWrapping.Wrap }, caution = Caution(), red = Red(), choiceRed = Red();
    private readonly StackPanel choice = new() { Spacing = 4 };
    private readonly RadioButton rainbow = new() { GroupName = "FrontFansWhenLetGo", Tag = FanLetGoChoices.Rainbow, Content = FanTexts.ChoiceRainbow };
    private readonly RadioButton desk = new() { GroupName = "FrontFansWhenLetGo", Tag = FanLetGoChoices.Desk };

    private bool syncing, dialogOpen;
    private DeviceHostClient? followed;
    private int refreshQueued;
    // The choice the owner just made, held until the helper's state says it (or its request is refused), so a tick in between does not put the old one back.
    private string? pendingChoice;

    public FanSection(MonitorSession session, Func<XamlRoot?> root)
    {
        this.session = session;
        this.root = root;
        var fans = new StackPanel { Spacing = 8 };
        fans.Children.Add(Heading(FanTexts.Heading));
        AutomationProperties.SetName(toggle, FanTexts.SwitchLabel);
        toggle.Toggled += (_, _) => { if (!syncing) Apply(flow.Click(State, toggle.IsOn)); };
        fans.Children.Add(toggle);
        fans.Children.Add(stateLine);
        fans.Children.Add(Muted(FanTexts.About));
        fans.Children.Add(red);
        fans.Children.Add(caution);
        // Polite live regions, so a screen reader hears a new red or caution line without focus moving.
        foreach (var message in new[] { caution, red, choiceRed })
        {
            AutomationProperties.SetLiveSetting(message, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            message.Visibility = Visibility.Collapsed;
        }

        AutomationProperties.SetName(rainbow, FanTexts.ChoiceRainbow);
        AutomationProperties.SetName(desk, FanTexts.ChoiceDesk);
        AutomationProperties.SetHelpText(desk, FanTexts.ChoiceDeskNote);
        desk.Content = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = FanTexts.ChoiceDesk, TextWrapping = TextWrapping.Wrap }, Muted(FanTexts.ChoiceDeskNote) } };
        rainbow.Checked += (_, _) => Chosen(rainbow);
        desk.Checked += (_, _) => Chosen(desk);
        choice.Children.Add(new TextBlock { Text = FanTexts.ChoiceLead, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        choice.Children.Add(rainbow);
        choice.Children.Add(desk);
        choice.Children.Add(Muted(FanTexts.ChoiceThatIs));
        choice.Children.Add(choiceRed);
        fans.Children.Add(choice);

        Root = fans;
        queue = Root.DispatcherQueue;
    }

    /// <summary>The front fans heading, as Settings → Lighting places it after the hub's.</summary>
    public UIElement Root { get; }

    private HostState? State => session.Lighting?.State;

    /// <summary>
    /// Called on the session's tick and when the Lighting section comes on or goes off screen. The switch's flow is stepped on every call; the helper's
    /// changes are followed only while the section is on screen.
    /// </summary>
    public void Update(bool onScreen)
    {
        Follow(onScreen ? session.Lighting : null);
        Apply(flow.Look(State));
    }

    // ---- The switch ----

    /// <summary>Shows what the flow returned, then does what it asks: sends one request, or opens the dialog. Nothing else decides anything.</summary>
    private void Apply(FanSwitchShow show)
    {
        bool connected = session.Settings.LightingEnabled && State is not null;
        syncing = true;
        try
        {
            if (toggle.IsOn != show.On) toggle.IsOn = show.On;
            bool enabled = show.Enabled && connected;
            if (toggle.IsEnabled != enabled) toggle.IsEnabled = enabled;
        }
        finally { syncing = false; }
        Say(red, show.Red ?? "");
        RenderState();
        RenderChoice(show.On);
        if (show.Send != FanSend.None) SendAsync(show.Send);
        if (show.Ask) AskAsync();
    }

    /// <summary>The state line and the caution under it, as the design's table: off, switching, driving and let go (in a moment, or for another reason).</summary>
    private void RenderState()
    {
        var state = State;
        var fans = state?.Fans;
        string? name = FanEffectCatalogue.Find(state?.Settings.Fans.Effect)?.Name;
        bool iCueBlocks = state?.Conflicts.Any(conflict => conflict is { Kind: ConflictKind.ICue, BlocksLighting: true }) == true;
        stateLine.Text = FanTexts.StateLine(fans, name, iCueBlocks);
        Say(caution, fans is not null && state is not null ? FanTexts.Caution(fans, EverydayTexts.Lit(state)) ?? "" : "");
    }

    /// <summary>Sends the request the flow asked for, and gives the flow its answer. Driven is only ever asked for by the flow's answer to the dialog.</summary>
    private async void SendAsync(FanSend what)
    {
        HostMessage request = what switch
        {
            FanSend.Driven => new SetFanModeRequest(FanModes.Driven),
            FanSend.OpenRgb => new SetFanModeRequest(FanModes.OpenRgb),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };
        var client = session.Lighting;
        bool ok = false;
        string? error = null;
        if (client is not null)
        {
            try { var reply = await client.SendAsync(request, CancellationToken.None); ok = reply.Ok; error = reply.Error; }
            catch (Exception failure) { error = failure.Message; }
            // A reply from a client the window no longer follows says nothing about the new one.
            if (!ReferenceEquals(client, session.Lighting)) { ok = false; error = null; }
        }
        Apply(flow.Reply(State, ok, error));
    }

    /// <summary>The take-over dialog. Closing it, any way but Drive the front fans, is Cancel; a dialog that cannot open is Cancel too.</summary>
    private async void AskAsync()
    {
        var xamlRoot = root();
        if (xamlRoot is null || dialogOpen) { Apply(flow.Answer(State, false)); return; }
        dialogOpen = true;
        bool drive = false;
        try { drive = await Dialog(xamlRoot).ShowAsync() == ContentDialogResult.Primary; }
        catch (Exception error) { App.Note($"Front fans dialog failed: {error.Message}"); }
        finally { dialogOpen = false; }
        Apply(flow.Answer(State, drive));
    }

    private static ContentDialog Dialog(XamlRoot xamlRoot)
    {
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = FanTexts.DialogBlink, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = FanTexts.DialogCooling, TextWrapping = TextWrapping.Wrap },
                Muted(FanTexts.DialogBack),
            },
        };
        // Cancel is the default button: Enter never takes the fans.
        return new ContentDialog
        {
            XamlRoot = xamlRoot, Title = FanTexts.DialogTitle, Content = body,
            PrimaryButtonText = FanTexts.DriveButton, CloseButtonText = FanTexts.Cancel, DefaultButton = ContentDialogButton.Close,
        };
    }

    // ---- What the box shows once DeadWare has let go ----

    /// <summary>Shows the saved choice, dimmed while the switch is off. The radio buttons follow the helper's settings, except while the owner's own change is on its way.</summary>
    private void RenderChoice(bool switchOn)
    {
        string saved = State?.Settings.Fans.WhenLetGo ?? FanLetGoChoices.Desk;
        if (pendingChoice is not null && pendingChoice == saved) pendingChoice = null;
        string shown = pendingChoice ?? saved;
        syncing = true;
        try
        {
            if (rainbow.IsChecked != (shown == FanLetGoChoices.Rainbow)) rainbow.IsChecked = shown == FanLetGoChoices.Rainbow;
            if (desk.IsChecked != (shown == FanLetGoChoices.Desk)) desk.IsChecked = shown == FanLetGoChoices.Desk;
        }
        finally { syncing = false; }
        choice.Opacity = switchOn ? 1 : 0.5;
        bool connected = session.Settings.LightingEnabled && State is not null;
        rainbow.IsEnabled = desk.IsEnabled = connected;
    }

    /// <summary>A radio button was chosen by the owner: one request, and a refusal shows its words under the choice.</summary>
    private async void Chosen(RadioButton button)
    {
        if (syncing || button.Tag is not string picked) return;
        var client = session.Lighting;
        if (client is null) return;
        pendingChoice = picked;
        Say(choiceRed, "");
        string? error = null;
        try { var reply = await client.SendAsync(new SetFanStoredRequest(picked), CancellationToken.None); if (!reply.Ok) error = reply.Error ?? ""; }
        catch (Exception failure) { error = failure.Message; }
        if (error is null) return;
        if (pendingChoice == picked) pendingChoice = null;
        string said = HostReplyCodes.Explain(error);
        Say(choiceRed, said.Length > 0 ? said : HubSwitchFlow.NoReplyText);
        RenderChoice(toggle.IsOn);
    }

    // ---- Following the helper while the section is on screen ----

    private void Follow(DeviceHostClient? wanted)
    {
        if (ReferenceEquals(wanted, followed)) return;
        if (followed is not null) followed.Changed -= OnClientChanged;
        followed = wanted;
        if (followed is not null) followed.Changed += OnClientChanged;
    }

    /// <summary>Raised on the client's read loop: one refresh waits on the UI thread, and it reads the state as it is when it runs.</summary>
    private void OnClientChanged()
    {
        if (Interlocked.Exchange(ref refreshQueued, 1) == 1) return;
        if (!queue.TryEnqueue(Refresh)) Volatile.Write(ref refreshQueued, 0);
    }

    private void Refresh()
    {
        Volatile.Write(ref refreshQueued, 0);
        if (followed is not null) Apply(flow.Look(State));
    }

    // ---- Small helpers, in the style of the page ----

    private static TextBlock Muted(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12 };
    private static TextBlock Caution() => new() { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"] };
    private static TextBlock Red() => new() { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"] };
    private static TextBlock Heading(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new Thickness(0, 8, 0, 0) };

    /// <summary>Shows a message, hidden while it is empty; a screen reader hears it when it appears.</summary>
    private static void Say(TextBlock block, string text)
    {
        if (block.Text == text) return;
        block.Text = text;
        block.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (text.Length > 0)
            Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(block)?.RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }
}
