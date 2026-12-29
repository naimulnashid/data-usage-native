using System.Security.Cryptography;
using DataUsage.App.Theme;
using DataUsage.Core;
using DataUsage.Core.Android;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using global::Windows.ApplicationModel.DataTransfer;

namespace DataUsage.App.Views;

/// <summary>
/// Settings, "Add a phone…": the cloud inbox once, then what to type into the
/// phone, with a <see cref="PairingServer"/> answering it for as long as the
/// window is open.
/// </summary>
/// <remarks>
/// One dialog whose body changes, because WinUI shows one ContentDialog at a
/// time. Its first step is skipped once an inbox is set.
/// </remarks>
public static class AddPhone
{
    private const string AppUrl = "https://github.com/naimulnashid/data-usage-native/releases/latest";
    private const string GuideUrl = "https://github.com/naimulnashid/data-usage-native#add-an-android-phone-optional";
    private const double Width = 460;

    public static async Task ShowAsync(PageContext ctx)
    {
        var state = ctx.State;
        if (ctx.Window.Content?.XamlRoot is not { } root || state.DataDir is not { } dataDir) return;
        var dialog = new ContentDialog
        {
            Title = "Add a phone",
            CloseButtonText = "Close",
            XamlRoot = root,
            RequestedTheme = OnyxTheme.IsLight ? ElementTheme.Light : ElementTheme.Dark,
        };
        PairingServer? server = null;
        dialog.Closed += (_, _) => server?.Dispose();

        void Pair(InboxSettings cfg, bool isNew)
        {
            dialog.PrimaryButtonText = "";
            try
            {
                // A demo run answers this PC alone, so it raises no firewall prompt.
                server = PairingServer.Start(cfg, address: AppPaths.IsDemoRun ? System.Net.IPAddress.Loopback : null);
                dialog.Content = Scroll(PairBody(cfg, server, isNew));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or CryptographicException or UnauthorizedAccessException or ArgumentException or System.Net.Sockets.SocketException)
            {
                dialog.Content = Ui.Paragraph(ex.Message, OnyxTheme.DangerBrush);
            }
        }

        if (state.Device.Inbox is { IsSet: true } inbox)
        {
            Pair(inbox, isNew: false);
        }
        else
        {
            var url = Field("Inbox address", "https://<project>.supabase.co/functions/v1/inbox");
            var folder = Field("Folder for this PC's key", "");
            folder.Text = InboxSetup.SuggestedDir(dataDir);
            var error = Ui.Text("", TextStyle.Small, 500, OnyxTheme.DangerBrush, wrap: true);
            error.Visibility = Visibility.Collapsed;
            var body = Column();
            body.Children.Add(Ui.Paragraph("Phones report through a cloud inbox: a small free Supabase project of your own, which cannot read what it carries.", OnyxTheme.TextDimBrush));
            body.Children.Add(Ui.Link("How to create one", () => Open(GuideUrl), OnyxTheme.AccentBrightBrush));
            body.Children.Add(url);
            body.Children.Add(folder);
            body.Children.Add(Ui.Paragraph("Back this folder up. Without the key, anything still in the inbox is lost.", OnyxTheme.TextDimBrush));
            body.Children.Add(error);
            dialog.Content = Scroll(body);
            dialog.PrimaryButtonText = "Create key";
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.PrimaryButtonClick += (_, args) =>
            {
                // The window goes on to the next step instead of closing.
                args.Cancel = true;
                try
                {
                    var made = InboxSetup.Create(url.Text, folder.Text.Trim(), dataDir, AppPaths.ReadLocation().AllowSystemDrive);
                    var device = DeviceSettings.ForChange(dataDir);
                    device.Inbox = made;
                    state.SaveDevice(device);
                    Pair(made, isNew: true);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    error.Text = ex.Message;
                    error.Visibility = Visibility.Visible;
                }
            };
        }
        await Ui.Accented(dialog).ShowAsync();
    }

    private static StackPanel PairBody(InboxSettings cfg, PairingServer server, bool isNew)
    {
        var (drain, ingest) = Inbox.LoadTokens(cfg);
        var body = Column();
        var n = 0;

        void Step(string text, params UIElement[] below)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Ui.Text($"{++n}", TextStyle.Small, 650, OnyxTheme.AccentBrightBrush, numeric: true));
            var stack = new StackPanel { Spacing = 8 };
            stack.Children.Add(Ui.Paragraph(text, OnyxTheme.TextBrush));
            foreach (var b in below) stack.Children.Add(b);
            Grid.SetColumn(stack, 1);
            row.Children.Add(stack);
            body.Children.Add(row);
        }

        var sql = InboxSetup.Sql(drain, ingest);
        if (isNew)
            Step("Register this PC with the inbox: run this in the Supabase project's SQL editor. It holds digests only.",
                Copyable("SQL", "insert into public.inbox_keys …", sql));
        Step("Install Data Usage Reporter on the phone, and grant it usage access.",
            Ui.Link("Get the app", () => Open(AppUrl), OnyxTheme.AccentBrightBrush));

        var addresses = PairingServer.LanAddresses();
        List<UIElement> fields = [.. addresses.Select(a => Copyable("Address", $"http://{a}:{server.Port}", $"http://{a}:{server.Port}"))];
        if (addresses.Count == 0) fields.Add(Ui.Paragraph("This PC is not on a home network. Connect it to the same Wi-Fi as the phone and open this window again.", OnyxTheme.DangerBrush));
        fields.Add(Copyable("Token", new string('•', 24), ingest, secret: true));
        Step("With the phone on the same network, enter these in the app.", [.. fields]);
        Step("Under Cloud inbox, press Set up. The phone then shows this PC's key; check that it matches.",
            Copyable("PC key", server.Fingerprint, server.Fingerprint));

        var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = OnyxTheme.TextFaintBrush, VerticalAlignment = VerticalAlignment.Center };
        var status = Ui.Text("Waiting for the phone", TextStyle.Small, 600, OnyxTheme.TextDimBrush);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var line = new Border
        {
            Child = Ui.NameRow(dot, status, 10),
            Padding = new Thickness(14, 10, 14, 11),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            Background = OnyxTheme.SurfaceInsetBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
        };
        body.Children.Add(line);
        var ui = body.DispatcherQueue;
        server.Answered += result => ui.TryEnqueue(() =>
        {
            var (text, brush) = result switch
            {
                PairingResult.Paired => ($"A phone has this PC's key · {DateTime.Now:HH:mm}. Press Sync now on it.", OnyxTheme.SuccessBrush),
                PairingResult.WrongToken => ("A phone asked with the wrong token", OnyxTheme.DangerBrush),
                _ => ("Too many wrong tokens. Close and reopen this window.", OnyxTheme.DangerBrush),
            };
            status.Text = text;
            status.Foreground = brush;
            dot.Background = brush;
        });
        body.Children.Add(Ui.Paragraph("If the phone cannot reach this PC, allow Data Usage through Windows Firewall on private networks. This window is only needed once per phone.", OnyxTheme.TextDimBrush));
        if (!isNew) body.Children.Add(Copyable("Registration SQL", "for a new Supabase project", sql));
        return body;
    }

    /// <summary>A label, a value on one line, and buttons to show it (a secret) and to copy it.</summary>
    private static Grid Copyable(string label, string shown, string value, bool secret = false)
    {
        var row = new Grid { ColumnSpacing = 10 };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        void Put(FrameworkElement e, int column)
        {
            e.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(e, column);
            row.Children.Add(e);
        }
        Put(Ui.Text(label, TextStyle.Small, 500, OnyxTheme.TextDimBrush), 0);
        var text = Ui.Mono(shown, OnyxTheme.TextBrush);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        Put(text, 1);
        if (secret)
        {
            var show = Ui.Button("Show", padding: new Thickness(11, 4, 11, 5));
            show.Click += (_, _) =>
            {
                var hidden = text.Text == shown;
                text.Text = hidden ? value : shown;
                text.TextWrapping = hidden ? TextWrapping.Wrap : TextWrapping.NoWrap;
                show.Content = Ui.Text(hidden ? "Hide" : "Show", TextStyle.Small, 570, selectable: false);
            };
            Put(show, 2);
        }
        var copy = Ui.Button("Copy", padding: new Thickness(11, 4, 11, 5));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(copy, $"Copy {label}");
        void Say(string label) => copy.Content = Ui.Text(label, TextStyle.Small, 570, selectable: false);
        var back = copy.DispatcherQueue.CreateTimer();
        back.Interval = TimeSpan.FromSeconds(2);
        back.IsRepeating = false;
        back.Tick += (_, _) => Say("Copy");
        copy.Click += (_, _) =>
        {
            var data = new DataPackage();
            data.SetText(value);
            // A secret stays out of the clipboard history and other devices.
            if (secret) Clipboard.SetContentWithOptions(data, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
            else Clipboard.SetContent(data);
            Say("Copied");
            back.Start();
        };
        Put(copy, 3);
        return row;
    }

    private static TextBox Field(string header, string placeholder) => new()
    {
        Header = header, PlaceholderText = placeholder, FontFamily = OnyxFonts.Sans, SelectionHighlightColor = OnyxTheme.AccentBrush,
    };

    private static StackPanel Column() => new() { Spacing = 14, Width = Width };

    private static ScrollViewer Scroll(StackPanel body) => new() { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) };

    private static void Open(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
