using DataUsage.App.Charting;
using DataUsage.App.Theme;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DataUsage.App.Views;

/// <summary>
/// The full history as 26-week blocks stacked oldest first, from the first
/// day with data. Growing downward keeps the cells the
/// overview's size however many years accumulate; one colour scale across
/// every block, so a colour means the same bytes in every row.
/// </summary>
public sealed class ActivityPage(PageContext ctx) : IPage
{
    private List<(string Date, long Total)> _days = [];

    public Route Back { get; } = new(PageKind.Overview);

    public void Load() => _days = ctx.State.Current!.HeatmapDays(weeks: null);

    public void Placeholder() => _days = Views.Placeholder.Heat();

    public UIElement Build()
    {
        var page = new StackPanel();
        var back = Ui.Link("← Overview", () => ctx.Navigate(Back));
        back.Margin = new Thickness(0, 0, 0, 10);
        page.Children.Add(Parts.PageHead("Activity", null, before: back));

        // Opens on the earliest day held, never a date fixed in code (Onyx's Expanded).
        var blocks = Heatmap.Expanded(_days);
        var max = blocks.Count == 0 ? 0 : blocks.Max(b => b.Peak);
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
            body.Children.Add(new HeatmapView(block, max, b => Format.Bytes(b), Format.DayLong));
        }
        var span = blocks.Count > 0 ? $" since {Format.DayShort(blocks[0].First)} {blocks[0].First[..4]}" : "";
        body.Children.Add(HeatmapView.Legend(OverviewPage.HeatSummary(blocks.Sum(b => b.Total), blocks.Sum(b => b.ActiveDays), span)));
        page.Children.Add(Ui.Panel(ctx.State.DeviceLabel, OverviewPage.ActivityNote(ctx.State.Phone is not null), null, body));
        return page;
    }
}
