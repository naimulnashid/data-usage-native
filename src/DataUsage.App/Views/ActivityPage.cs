using DataUsage.App.Charting;
using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DataUsage.App.Views;

/// <summary>
/// The full history as 26-week blocks stacked oldest first, from the first
/// day with data. Growing downward keeps the cells the
/// overview's size however many years accumulate; one colour scale across
/// every block, so a colour means the same bytes in every row. With
/// <paramref name="appKey"/>, that app's traffic alone.
/// </summary>
public sealed class ActivityPage(PageContext ctx, string? appKey = null) : IPage
{
    private List<DailyPoint> _days = [];
    private Dictionary<string, (string Name, long Total)>? _top;
    private string? _app;

    public Route Back { get; } = appKey is null ? new(PageKind.Overview) : new(PageKind.App, appKey);

    public void Load()
    {
        var q = ctx.State.Current!;
        if (appKey is null)
        {
            _days = q.HeatmapDays(weeks: null);
            _top = q.TopApps();
            return;
        }
        var app = q.AppDetailFor(q.MergedInto(appKey) ?? appKey, Scope.All);
        _app = app?.Name ?? appKey;
        _days = app is null ? [] : AppDetailPage.HeatDays(app);
    }

    public void Placeholder()
    {
        _days = Views.Placeholder.Heat(ctx.State.Phone is { } phone ? phone.FirstDay : ctx.State.Sync?.Coverage?.First);
        _app = appKey is null ? null : "Microsoft Edge";
    }

    public UIElement Build()
    {
        var page = new StackPanel();
        var back = Ui.Link(_app is null ? "← Overview" : $"← {_app}", () => ctx.Navigate(Back));
        back.Margin = new Thickness(0, 0, 0, 10);
        page.Children.Add(Parts.PageHead("Activity", null, before: back));

        // Back to the earliest day held, never a date fixed in code (Onyx's Expanded).
        var blocks = Heatmap.Expanded(OverviewPage.HeatValues(_days));
        var key = OverviewPage.HeatKey(blocks);
        var details = OverviewPage.HeatDetails(_days, _top);
        var body = new StackPanel();
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var head = new Grid { Margin = new Thickness(7, i == 0 ? 0 : 22, 7, 4) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Ui.Text(Heatmap.BlockLabel(block), TextStyle.Small, 600));
            var total = Ui.Text(Format.Bytes(block.Total), TextStyle.Small, 500, OnyxTheme.TextDimBrush, numeric: true);
            Grid.SetColumn(total, 1);
            head.Children.Add(total);
            body.Children.Add(head);
            body.Children.Add(new HeatmapView(block, key, Format.DayLong, details: details));
        }
        var first = OverviewPage.HeatValues(_days).Min(d => d.Date);
        var span = first is null ? "" : $" since {Format.DayShort(first)} {first[..4]}";
        body.Children.Add(HeatmapView.Legend(key, OverviewPage.HeatSummary(blocks.Sum(b => b.Total), blocks.Sum(b => b.ActiveDays), span)));
        page.Children.Add(Ui.Panel(_app ?? ctx.State.DeviceLabel, _app is null ? OverviewPage.ActivityNote(ctx.State.Phone is not null) : AppDetailPage.HeatNote(_app), null, body));
        return page;
    }
}
