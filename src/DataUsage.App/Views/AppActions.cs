using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core;
using DataUsage.Core.Data;
using DataUsage.Core.Naming;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace DataUsage.App.Views;

/// <summary>
/// Renaming an app, choosing its colour and giving it a logo, from wherever its
/// name is shown.
/// </summary>
/// <remarks>
/// <para>A rename is stored in the database (it is part of the history, so it
/// is backed up and survives a reset), renames the FAMILY, and keeps the
/// original name's colour and logo. The same rules as the web dashboard's
/// route: a name another app shows is refused (they would share a colour and a
/// logo), as are Other and Unattributed; an empty name clears the rename.</para>
/// <para>A colour is stored beside the renames (<see cref="ColorOverrides"/>)
/// and wins over the brand and palette colours everywhere the app is drawn.
/// Picked on the spectrum or typed as a hex code; "Default colour" drops it.</para>
/// <para>Rename and colour share one dialog, opened from the "..." menu. It
/// used to be a flyout that also carried the logo buttons; the logo now has
/// its own items in that menu, Set logo and Remove logo.</para>
/// <para>A logo is a file in the data folder's logos\, named after the app. Set
/// logo copies one in; dropping an image on the name does the same.</para>
/// </remarks>
public static class AppActions
{
    /// <summary>
    /// The rename-and-recolour dialog. Modal, so the table or grid behind it
    /// keeps its shape; a refused name or colour keeps it open with the reason.
    /// </summary>
    public static async Task EditAsync(PageContext ctx, string key, string name, string baseName)
    {
        if (ctx.Window.Content?.XamlRoot is not { } root) return;
        var stack = new StackPanel { Width = 320, Spacing = 8 };
        stack.Children.Add(Ui.Text("Name", TextStyle.Caption, 600, OnyxTheme.TextDimBrush));
        var box = new TextBox { Text = name, MaxLength = Renames.MaxLength, FontFamily = OnyxFonts.Sans, FontSize = 15, PlaceholderText = baseName, SelectionHighlightColor = OnyxTheme.AccentBrush };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, "Display name");
        stack.Children.Add(box);
        if (name != baseName) stack.Children.Add(Ui.Text($"Originally \"{baseName}\". Clear the box to restore it.", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));

        // ---- Colour: the stored hex (override included), on Windows' own
        // picker, whose hex box is where a brand's exact code is typed.
        var original = AppColors.Of(ctx.State.Colors, name).ToLowerInvariant();
        var custom = ctx.State.ColorOverrides.ContainsKey(key);
        var label = Ui.Text("Chart colour", TextStyle.Caption, 600, OnyxTheme.TextDimBrush);
        label.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(label);
        var picker = new ColorPicker
        {
            Color = AppTheme.HexOrOther(original),
            IsAlphaEnabled = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            IsMoreButtonVisible = false,
            IsColorSliderVisible = true,
            // The swatch beside the name already previews it.
            IsColorPreviewVisible = false,
            ColorSpectrumShape = ColorSpectrumShape.Box,
            Width = 320,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, $"Colour for {name}");
        stack.Children.Add(picker);
        var error = Ui.Text("", TextStyle.Caption, 500, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;
        stack.Children.Add(error);

        var dialog = new ContentDialog
        {
            Title = "Rename or recolour",
            Content = stack,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            // Only offered when there is an override to drop.
            SecondaryButtonText = custom ? "Default colour" : "",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root,
            RequestedTheme = OnyxTheme.IsLight ? ElementTheme.Light : ElementTheme.Dark,
        };
        Ui.Accented(dialog);
        var saved = false;
        dialog.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };

        // Saves what changed: the name, then the colour. Null when it all went
        // in, else the reason to show.
        async Task<string?> Save(bool defaultColour)
        {
            if (box.Text.Trim() != name)
            {
                var text = box.Text;
                var (err, _) = await Task.Run(() => Rename(ctx, key, text, baseName));
                if (err != RenameError.None) return Renames.Message(err);
            }
            var hex = defaultColour ? "" : ToHex(picker.Color);
            if (defaultColour || hex != original)
            {
                var (err, _) = await Task.Run(() => Recolor(ctx, key, hex));
                if (err != ColorError.None) return ColorOverrides.Message(err);
            }
            saved = true;
            return null;
        }
        async void OnButton(ContentDialogButtonClickEventArgs args, bool defaultColour)
        {
            var deferral = args.GetDeferral();
            try
            {
                if (await Save(defaultColour) is { } message)
                {
                    error.Text = message;
                    error.Visibility = Visibility.Visible;
                    args.Cancel = true;
                }
            }
            finally { deferral.Complete(); }
        }
        dialog.PrimaryButtonClick += (_, args) => OnButton(args, false);
        dialog.SecondaryButtonClick += (_, args) => OnButton(args, true);
        await dialog.ShowAsync();
        if (saved) await ctx.State.ReloadAsync();
    }

    private static (RenameError, string?) Rename(PageContext ctx, string key, string requested, string baseName)
    {
        var q = ctx.State.Current!;
        var current = q.AppNamesByKey();
        using var db = OpenForWrite(ctx);
        return Renames.Save(db, key, requested, current, baseName, q.PrefsDevice);
    }

    /// <summary>Stores a colour, or clears it with an empty string.</summary>
    private static (ColorError, string?) Recolor(PageContext ctx, string key, string requested)
    {
        var q = ctx.State.Current!;
        var known = q.AppNamesByKey().Keys.ToHashSet();
        using var db = OpenForWrite(ctx);
        return ColorOverrides.Save(db, key, requested, known, q.PrefsDevice);
    }

    private static Microsoft.Data.Sqlite.SqliteConnection OpenForWrite(PageContext ctx)
    {
        var dir = ctx.State.DataDir ?? throw new InvalidOperationException("no data folder");
        return LiveFolder.Open(dir, AppPaths.ReadLocation().AllowSystemDrive || Environment.GetEnvironmentVariable(AppPaths.DataDirVariable) is { Length: > 0 });
    }

    private static string ToHex(Windows.UI.Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    public static async Task PickLogo(PageContext ctx, string name)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        foreach (var ext in AppIcons.Renderable) picker.FileTypeFilter.Add(ext);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(ctx.Window));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        SetLogo(ctx, name, file.Path);
    }

    private static void SetLogo(PageContext ctx, string name, string path)
    {
        try { ctx.State.Logos.SetLogo(name, path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _ = Shell.ShowMessage(ctx.Window, "Could not set the logo", ex.Message); }
    }

    /// <summary>Lets an image be dropped onto an element to become the app's logo.</summary>
    public static void AcceptLogoDrop(PageContext ctx, UIElement target, string name)
    {
        target.AllowDrop = true;
        target.DragOver += (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = $"Set as the logo for {name}";
        };
        target.Drop += async (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var items = await e.DataView.GetStorageItemsAsync();
            if (items.OfType<StorageFile>().FirstOrDefault(f => AppIcons.Renderable.Contains(Path.GetExtension(f.Path))) is { } file)
                SetLogo(ctx, name, file.Path);
        };
    }

    /// <summary>
    /// The "..." beside an app's name: rename or recolour it, set or remove its
    /// logo, and on By App (where <paramref name="candidates"/> is given) hide
    /// it from that page or merge it into another. See Naming/AppPrefs.cs for
    /// what hiding and merging mean - hiding is that page's view only, merging
    /// is read everywhere.
    /// </summary>
    public static Button Menu(PageContext ctx, string key, string name, string baseName, bool hidden = false,
        IReadOnlyList<(string Key, string Name, string Base)>? candidates = null, bool onPage = false, double size = 14)
    {
        // The page's own button is outlined; one of many in a list is plain
        // until pointed at (rulebook: ui, "Navigation" 11).
        var button = onPage ? Parts.PageButton("\uE712", $"More for {name}") : new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = size, Foreground = OnyxTheme.TextFaintBrush },
            Padding = new Thickness(5),
            MinWidth = 0,
            MinHeight = 0,
            Background = OnyxTheme.TransparentBrush,
            BorderThickness = new Thickness(0),
            Opacity = 0,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) },
        };
        button.VerticalAlignment = VerticalAlignment.Center;
        if (!onPage)
        {
            button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
            button.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        }
        ToolTipService.SetToolTip(button, Ui.TipContent(name != baseName ? $"Rename, recolour or set a logo (originally {baseName})" : "Rename, recolour or set a logo"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"More for {name}");
        OnyxCursor.Hand(button);
        // Reachable by keyboard even while invisible.
        button.GotFocus += (_, _) => button.Opacity = 1;

        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var edit = new MenuFlyoutItem { Text = "Rename or recolour…", Icon = new FontIcon { Glyph = "" } };
        edit.Click += async (_, _) => await EditAsync(ctx, key, name, baseName);
        menu.Items.Add(edit);
        menu.Items.Add(new MenuFlyoutSeparator());

        var setLogo = new MenuFlyoutItem { Text = "Set logo…", Icon = new FontIcon { Glyph = "" } };
        setLogo.Click += async (_, _) => await PickLogo(ctx, name);
        menu.Items.Add(setLogo);
        var removeLogo = new MenuFlyoutItem { Text = "Remove logo", Icon = new FontIcon { Glyph = "" } };
        removeLogo.Click += (_, _) =>
        {
            try { ctx.State.Logos.RemoveLogo(name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _ = Shell.ShowMessage(ctx.Window, "Could not remove the logo", ex.Message); }
        };
        menu.Items.Add(removeLogo);
        // Only a file in the logos folder can be removed: a built-in alias or
        // a colour swatch has nothing to delete.
        menu.Opening += (_, _) => removeLogo.IsEnabled = ctx.State.Logos.HasOwnLogo(name);

        if (candidates is not null)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            var hide = new MenuFlyoutItem
            {
                Text = hidden ? "Show on this page" : "Hide from this page",
                Icon = new FontIcon { Glyph = hidden ? "" : "" },
            };
            hide.Click += async (_, _) =>
            {
                await Task.Run(() =>
                {
                    using var db = OpenForWrite(ctx);
                    AppPrefs.SetHidden(db, key, !hidden, ctx.State.Current!.PrefsDevice);
                });
                await ctx.State.ReloadAsync();
            };
            menu.Items.Add(hide);
            var others = candidates.Where(c => c.Key != key).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var merge = new MenuFlyoutItem { Text = "Merge into…", Icon = new FontIcon { Glyph = "" }, IsEnabled = others.Count > 0 };
            merge.Click += (_, _) => MergeFlyout(ctx, key, name, others).ShowAt(button);
            menu.Items.Add(merge);
        }
        button.Flyout = Ui.Menu(menu);
        return button;
    }

    private static Flyout MergeFlyout(PageContext ctx, string key, string name, IReadOnlyList<(string Key, string Name, string Base)> others)
    {
        var stack = new StackPanel { Width = 300, Spacing = 10 };
        stack.Children.Add(Ui.Text($"Count {name} as part of", TextStyle.Small, 600, wrap: true));
        var search = new TextBox { PlaceholderText = "Search apps", FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small), SelectionHighlightColor = OnyxTheme.AccentBrush, IsSpellCheckEnabled = false };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(search, "Search apps");
        // A flyout is not a dialog, so Ui.Accented does not reach it: the focused edge would wear Windows' accent.
        search.Resources["TextControlBorderBrushFocused"] = OnyxTheme.AccentBrush;
        stack.Children.Add(search);
        // A list in the flyout, not a ComboBox: a ComboBox's drop-down is a
        // popup opened from this flyout's popup, and scrolling it with a long
        // list hung the UI thread at full CPU (measured on 162 apps, 0.2.1).
        var box = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            // Fixed, so the flyout keeps its shape while the search narrows the list.
            Height = 280,
            FontFamily = OnyxFonts.Sans,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(0, 4, 0, 4),
        };
        box.Resources["ListViewItemBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        box.Resources["ListViewItemBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        box.Resources["ListViewItemBackgroundSelected"] = OnyxTheme.AccentDimBrush;
        box.Resources["ListViewItemBackgroundSelectedPointerOver"] = OnyxTheme.AccentDimBrush;
        box.Resources["ListViewItemBackgroundSelectedPressed"] = OnyxTheme.AccentDimBrush;
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
            box.Resources[$"ListViewItemSelectionIndicator{state}Brush"] = OnyxTheme.AccentBrush;
        // By App's own search, so both boxes find the same apps.
        void Fill()
        {
            var chosen = (box.SelectedItem as ListViewItem)?.Tag as string;
            var words = AppSearch.Words(search.Text);
            box.Items.Clear();
            foreach (var o in others.Where(o => AppSearch.Matches(AppSearch.Text(o.Name, o.Base, o.Key), words)))
            {
                var label = Ui.Text(o.Name, TextStyle.Small, selectable: false);
                label.VerticalAlignment = VerticalAlignment.Center;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                var item = new ListViewItem { Content = Ui.NameRow(AppIconView.Create(o.Name, ctx.State.Colors, ctx.State.Icons, 18), label, 9.6), Tag = o.Key };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, o.Name);
                box.Items.Add(item);
                if (o.Key == chosen) box.SelectedItem = item;
            }
            if (box.Items.Count == 0)
                box.Items.Add(new ListViewItem { Content = Ui.Text($"No app matches “{search.Text.Trim()}”", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, selectable: false), IsEnabled = false });
        }
        Fill();
        search.TextChanged += (_, _) => Fill();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"App to merge {name} into");
        stack.Children.Add(box);
        stack.Children.Add(Ui.Text("Its traffic is then shown as that app's on every page. Separate it again from that app's Merged apps.", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));
        var error = Ui.Text("", TextStyle.Caption, 500, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;
        stack.Children.Add(error);
        var go = Ui.Button("Merge", primary: true, padding: new Thickness(16, 7, 16, 7));
        go.HorizontalAlignment = HorizontalAlignment.Right;
        go.IsEnabled = false;
        box.SelectionChanged += (_, _) => go.IsEnabled = box.SelectedItem is ListViewItem { Tag: string };
        stack.Children.Add(go);
        var flyout = new Flyout { Content = stack, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        flyout.Opened += (_, _) => search.Focus(FocusState.Programmatic);
        go.Click += async (_, _) =>
        {
            if (box.SelectedItem is not ListViewItem { Tag: string into }) return;
            var err = await Task.Run(() => Merge(ctx, key, into));
            if (err != MergeError.None)
            {
                error.Text = AppPrefs.Message(err);
                error.Visibility = Visibility.Visible;
                return;
            }
            flyout.Hide();
            await ctx.State.ReloadAsync();
        };
        return flyout;
    }

    /// <summary>Merges, or separates again with <paramref name="into"/> null.</summary>
    private static MergeError Merge(PageContext ctx, string key, string? into)
    {
        var q = ctx.State.Current!;
        var known = q.AppKeys();
        using var db = OpenForWrite(ctx);
        return AppPrefs.SetMerge(db, key, into, known, q.PrefsDevice);
    }

    /// <summary>Separate: undo a merge, from the target's Merged apps card.</summary>
    public static Button Separate(PageContext ctx, string key, string name)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = "\uE8C6", FontSize = 14, Foreground = OnyxTheme.TextDimBrush },
            Padding = new Thickness(7),
            MinWidth = 0,
            MinHeight = 0,
            CornerRadius = new CornerRadius(15),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        ToolTipService.SetToolTip(button, Ui.TipContent($"Separate: show {name} as an app of its own again"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Separate {name}");
        OnyxCursor.Hand(button);
        button.Click += async (_, _) =>
        {
            var err = await Task.Run(() => Merge(ctx, key, null));
            if (err != MergeError.None) { _ = Shell.ShowMessage(ctx.Window, "Could not separate", AppPrefs.Message(err)); return; }
            await ctx.State.ReloadAsync();
        };
        return button;
    }

    /// <summary>
    /// A name cell: the mark, the name (a link when the app earns a page), a
    /// "hidden" badge when listed again, and the menu on hover. No kind badge
    /// (store, service): it said how Windows records the app, not anything
    /// about its use.
    /// </summary>
    public static (Grid Cell, Action<bool> Hover) NameCell(PageContext ctx, string key, string name, string baseName, bool detailed,
        bool hidden = false, IReadOnlyList<(string Key, string Name, string Base)>? candidates = null)
    {
        var state = ctx.State;
        FrameworkElement label;
        if (detailed)
        {
            var link = Ui.Link(name, () => ctx.Navigate(new Route(PageKind.App, key)), OnyxTheme.TextBrush, TextStyle.Body);
            Ui.SetTip(link, $"{name} - open detail");
            label = link;
        }
        else
        {
            var text = Ui.Text(name, TextStyle.Body);
            Ui.SetTip(text, $"{name} - too little activity for a detail page");
            label = text;
        }
        var menu = Menu(ctx, key, name, baseName, hidden, candidates);
        var cell = Ui.NameRow(AppIconView.Create(name, state.Colors, state.Icons, 18), label, 9.6,
            hidden ? Ui.Badge("hidden", padding: new Thickness(7, 1.5, 7, 2)) : null, menu);
        cell.Background = OnyxTheme.TransparentBrush;
        AcceptLogoDrop(ctx, cell, name);
        return (cell, on =>
        {
            if (on) menu.Opacity = 1;
            else if (menu.FocusState == FocusState.Unfocused) menu.Opacity = 0;
        });
    }
}
