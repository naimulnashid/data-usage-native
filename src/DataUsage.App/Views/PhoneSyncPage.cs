using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DataUsage.App.Views;

/// <summary>
/// A phone's Sync Status: whether it is still reporting. The web dashboard's
/// phone page, section for section.
/// </summary>
/// <remarks>
/// The PC's page exists because a stopped collector is invisible until a
/// reset has destroyed the history. <b>This page is not that</b>, and it does
/// not borrow that page's alarm: Android keeps ~90 days of its own, so a phone
/// that has not reported for a week has lost nothing. What it leads with is
/// runway - how long the phone can stay away before Android deletes buckets
/// that were never collected.
/// </remarks>
public sealed class PhoneSyncPage(PageContext ctx) : IPage
{
    private const int PageSize = Parts.RunsPageSize;
    private PhoneSyncData? _data;
    private int _page = 1;

    public void Load()
    {
        var q = ctx.State.PhoneQueries!;
        var first = q.Sync(PageSize, 0);
        var pages = Math.Max(1, (int)Math.Ceiling(first.TotalUploads / (double)PageSize));
        _page = Math.Clamp(_page, 1, pages);
        _data = _page == 1 ? first : q.Sync(PageSize, (_page - 1) * PageSize);
    }

    public void Placeholder() => _data = Views.Placeholder.PhoneSync();

    public UIElement Build()
    {
        var data = _data!;
        var phone = ctx.State.Phone;
        var page = new StackPanel();
        // The Android version lives here rather than on the overview: it is a
        // property of the device, and the one time it matters is when uploads
        // start failing, beside the history that would show it.
        page.Children.Add(Parts.PageHead("Sync Status",
            phone is null ? null : $"Android {phone.Release} (API {phone.Sdk}) · {phone.Label} pushes on its own schedule, set in its app, through the cloud inbox; this PC empties the inbox every 15 minutes."));

        var hours = data.HoursSinceSuccess;
        var late = hours > PhoneQueries.SyncWarnHours;
        var critical = hours > PhoneQueries.SyncCriticalHours;
        var failing = data.ConsecutiveFailures >= SyncData.BrokenRuns;
        var runwayLow = data.RunwayDays < 14;

        if (critical || failing)
            page.Children.Add(Parts.Alert(failing ? "Uploads are being rejected" : "History is about to be lost",
                failing
                    ? $"The last {data.ConsecutiveFailures} uploads failed. The reasons are under Recent errors."
                    : $"Nothing has been collected for {Math.Round(hours!.Value / 24)} days, and Android deletes its own per-app history after about {PhoneQueries.RetentionDays}.",
                "Open Data Usage Reporter on the phone, check that usage access is still granted, and tap Sync now."));

        var cards = Parts.Grid(260,
            Parts.FigureCard("Last upload",
                Ui.Text(hours is { } h ? Format.Relative(h) : "never", TextStyle.Stat, 650, critical ? OnyxTheme.DangerBrush : late ? OnyxTheme.TextBrush : OnyxTheme.AccentBrightBrush, -0.035),
                data.LastSuccessAt is { } at ? Format.DateTimeLocal(at) : "no successful upload recorded"),
            // The figure that matters, and why this page does not copy the
            // PC's: being late is only a problem against what Android deletes.
            Parts.FigureCard("Collection runway",
                Ui.Text(data.RunwayDays is { } r ? $"{Math.Max(0, Math.Round(r))} days" : "—", TextStyle.Stat, 650, runwayLow ? OnyxTheme.DangerBrush : OnyxTheme.TextBrush, -0.035, numeric: true),
                "before Android deletes anything not yet collected", 70),
            Parts.FigureCard("Stored",
                Ui.Text(Format.Count(data.Records), TextStyle.Stat, 650, spacing: -0.035, numeric: true),
                $"{data.Days} days · {data.Apps} uids", 140));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);

        if (Parts.RecentErrors(data.Errors) is { } errors) page.Children.Add(errors);
        page.Children.Add(UploadsPanel(data));
        page.Children.Add(Ui.Panel("How this differs from the collector", "Why a late phone is not the same emergency it would be on the PC.", null, Notes()));
        return page;
    }

    private Border UploadsPanel(PhoneSyncData data)
    {
        UIElement? aside = null;

        var table = new DataTable([new("Sent"), new("Status", Left: true), new("Buckets sent"), new("New"), new("Updated", Optional: true)]) { RowPadding = 11 };
        foreach (var u in data.Uploads)
        {
            var when = new StackPanel();
            when.Children.Add(Parts.MonoCell(Format.DateTimeLocal(u.ReceivedAt), OnyxTheme.TextBrush));
            if (u.LandedAt is { } landed)
            {
                var via = Ui.Text($"via inbox · landed {Format.DateTimeLocal(landed)}", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
                when.Children.Add(via);
            }
            var status = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            status.Children.Add(Ui.Badge(u.Status, u.Status == "success" ? Ui.BadgeKind.Ok : Ui.BadgeKind.Bad));
            if (u.Error is { } error)
            {
                var text = Ui.Mono(error.Length > 60 ? error[..60] + "…" : error, OnyxTheme.TextFaintBrush);
                text.VerticalAlignment = VerticalAlignment.Center;
                Ui.SetTip(text, error);
                status.Children.Add(text);
            }
            table.AddRow([
                when,
                status,
                DataTable.Cell(Format.Count(u.BucketsSent)),
                u.RowsWritten > 0 ? DataTable.Cell($"+{Format.Count(u.RowsWritten)}", OnyxTheme.AccentBrightBrush, 600) : DataTable.Cell("0", OnyxTheme.TextFaintBrush),
                DataTable.Cell(Format.Count(u.RowsUpdated), OnyxTheme.TextDimBrush),
            ]);
        }

        var body = new StackPanel();
        body.Children.Add(table.Build());
        // Onyx's pager, newest first: the range sentence, Newest / Newer / Older / Oldest, a jump box.
        if (data.TotalUploads > PageSize)
        {
            var pager = new Pager(_page, (int)data.TotalUploads, "uploads", PageOrder.Time, PageSize) { Margin = new Thickness(0, 18, 0, 0) };
            pager.PageChanged += n =>
            {
                _page = n;
                ctx.Redraw();
            };
            body.Children.Add(pager);
        }
        return Ui.Panel("Upload history",
            "An upload that stores 0 new rows is normal and healthy: the phone re-sends the most recent bucket every time, because it was still filling when it was last read. \"Updated\" is that bucket being replaced with its finished value.",
            aside, body);
    }

    private static StackPanel Notes()
    {
        var list = new StackPanel { Spacing = 10 };
        foreach (var (head, rest) in new[]
                 {
                     ($"Android keeps its own history for about {PhoneQueries.RetentionDays} days.", "The phone only has to be seen before that window closes, not promptly: collect faster than eviction, not faster than writing."),
                     ("The phone pushes; this PC only collects.", "Sync now empties the cloud inbox straight away, but it cannot make the phone upload. That happens on the phone's own schedule, or its Sync now."),
                     ("Unmetered networks only.", "A phone on mobile data for days will not have uploaded, by design: backfilling over the connection this app exists to measure would be a self-inflicted wound."),
                     ("Usage access can be revoked silently.", "If Android comes back with it off, uploads keep succeeding but carry only the reporter's own traffic. The phone app's own screen says so."),
                 })
        {
            var line = Ui.Text("", TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = head + " ", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = OnyxTheme.TextBrush });
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = rest });
            list.Children.Add(line);
        }
        return list;
    }
}
