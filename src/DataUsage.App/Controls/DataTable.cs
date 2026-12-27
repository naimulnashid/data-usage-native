using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using DataUsage.App.Theme;

namespace DataUsage.App.Controls;

/// <summary>
/// A column: its header, an optional info tip, a width, which side it aligns
/// to (text left, figures right, by default the first column only is left),
/// and for a sortable column the click and whether it is the sorted one. An
/// <paramref name="Optional"/> column steps aside while the table is narrow.
/// </summary>
public sealed record Column(string Header, (string Label, string Text)? Tip = null, double? Width = null, bool? Left = null,
    Action? OnSort = null, string? SortMark = null, bool Optional = false)
{
    public bool IsLeft(int index) => Left ?? index == 0;
}

/// <summary>
/// A data table in the dashboard's style: small uppercase headers, figures
/// right-aligned in tabular digits, rows ruled faintly and lit on hover, and a
/// footer row ruled a shade brighter. It never scrolls sideways: it takes
/// its panel's width, and the first column - the star one, holding a name -
/// gives up the space, its text trimmed to an ellipsis. A cut cell
/// shows its full text on hover.
/// </summary>
public sealed class DataTable
{
    /// <summary>Vertical padding of a body cell.</summary>
    public double RowPadding { get; init; } = 13;
    private readonly Grid _grid = new();
    private readonly List<Column> _columns;
    private int _row;

    /// <summary>One row's elements, so it can leave the table and come back.</summary>
    public sealed class Row
    {
        internal List<FrameworkElement> Parts { get; } = [];
    }

    private readonly List<Row> _rows = [];

    public DataTable(IReadOnlyList<Column> columns)
    {
        _columns = columns.ToList();
        for (var i = 0; i < _columns.Count; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = _columns[i].Width is { } w ? new GridLength(w) : i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
            });
        }
        AddHeader();
        if (_columns.Any(c => c.Optional)) _grid.SizeChanged += (_, e) => Fit(e.NewSize.Width < Narrow);
    }

    /// <summary>Under this width the optional columns go, so the first keeps its text.</summary>
    private const double Narrow = 640;

    private bool _fitted;

    private void Fit(bool narrow)
    {
        if (narrow == _fitted) return;
        _fitted = narrow;
        for (var i = 0; i < _columns.Count; i++)
        {
            if (!_columns[i].Optional) continue;
            _grid.ColumnDefinitions[i].Width = narrow ? new GridLength(0) : _columns[i].Width is { } w ? new GridLength(w) : GridLength.Auto;
            foreach (var cell in _grid.Children.OfType<FrameworkElement>().Where(c => Grid.GetColumn(c) == i))
                cell.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void AddHeader()
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = column.IsLeft(i) ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var caps = Ui.Caps(column.Header, column.SortMark is not null ? OnyxTheme.AccentBrightBrush : null);
            caps.IsTextSelectionEnabled = false;
            head.Children.Add(caps);
            if (column.SortMark is { } mark) head.Children.Add(Ui.Text(mark, TextStyle.Caption, 600, OnyxTheme.AccentBrightBrush, selectable: false));
            if (column.Tip is { } tip) head.Children.Add(Ui.InfoTip(tip.Label, tip.Text));
            UIElement headContent = head;
            if (column.OnSort is { } sort)
            {
                // A button, so the sort is reachable by keyboard as well as mouse.
                var button = new Button
                {
                    Content = head,
                    Padding = new Thickness(0),
                    MinWidth = 0,
                    MinHeight = 0,
                    Background = OnyxTheme.TransparentBrush,
                    BorderThickness = new Thickness(0),
                    HorizontalAlignment = head.HorizontalAlignment,
                };
                button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
                button.Resources["ButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
                button.PointerEntered += (_, _) => caps.Foreground = OnyxTheme.TextBrush;
                button.PointerExited += (_, _) => caps.Foreground = column.SortMark is not null ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextFaintBrush;
                button.Click += (_, _) => sort();
                OnyxCursor.Hand(button);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Sort by {column.Header}");
                headContent = button;
            }
            var cell = new Border
            {
                Padding = new Thickness(14, 11, 14, 11),
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = headContent,
            };
            Grid.SetColumn(cell, i);
            Grid.SetRow(cell, 0);
            _grid.Children.Add(cell);
        }
        _row = 1;
    }

    /// <summary>A plain text cell.</summary>
    public static TextBlock Cell(string text, Brush? brush = null, int weight = 400, bool numeric = true, TextStyle style = TextStyle.Body) =>
        Ui.Text(text, style, weight, brush ?? OnyxTheme.TextBrush, numeric: numeric);

    /// <param name="onOpen">What pressing the row anywhere but on its own buttons does; null for a row that goes nowhere.</param>
    /// <param name="onHover">Told when the pointer comes onto the row and when it leaves.</param>
    public Row AddRow(IReadOnlyList<UIElement?> cells, bool separatorAbove = false, Action? onOpen = null, Action<bool>? onHover = null)
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var row = _row++;
        var made = new Row();
        _rows.Add(made);

        // The hover wash spans the row, behind its cells.
        var wash = new Border
        {
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, separatorAbove ? 1 : 0, 0, 1),
        };
        if (separatorAbove) wash.BorderBrush = OnyxTheme.BorderStrongBrush;
        Grid.SetRow(wash, row);
        Grid.SetColumnSpan(wash, _columns.Count);
        _grid.Children.Add(wash);
        made.Parts.Add(wash);
        // Faint text is too weak on the hover fill, so a lit row steps it up.
        var faint = cells.SelectMany(FaintText).ToList();
        void Lit(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            wash.Background = OnyxTheme.HoverFillBrush;
            foreach (var text in faint) text.Foreground = OnyxTheme.TextDimBrush;
            onHover?.Invoke(true);
        }
        void Unlit(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            wash.Background = OnyxTheme.TransparentBrush;
            foreach (var text in faint) text.Foreground = OnyxTheme.TextFaintBrush;
            onHover?.Invoke(false);
        }
        void Opens(FrameworkElement part)
        {
            if (onOpen is null) return;
            // Text in the row can still be selected, so it keeps its I-beam.
            if (part is not TextBlock) OnyxCursor.Hand(part);
            part.Tapped += (_, e) =>
            {
                if (!Ui.FromButton(e.OriginalSource as DependencyObject, part)) onOpen();
            };
        }
        wash.PointerEntered += Lit;
        wash.PointerExited += Unlit;
        Opens(wash);

        for (var i = 0; i < cells.Count && i < _columns.Count; i++)
        {
            if (cells[i] is not FrameworkElement content) continue;
            // A cell tagged "stretch" (a share bar) fills its column instead.
            if (content.Tag as string != "stretch")
                content.HorizontalAlignment = _columns[i].IsLeft(i) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            content.VerticalAlignment = VerticalAlignment.Center;
            content.Margin = new Thickness(14, RowPadding, 14, RowPadding);
            // Ui.Text already trims with an ellipsis; a cut cell shows its full
            // text on hover. Only once cut, so a figure carries no tooltip, and
            // never over a tooltip the caller chose.
            if (content is TextBlock text && ToolTipService.GetToolTip(text) is null)
            {
                text.IsTextTrimmedChanged += (_, _) =>
                    ToolTipService.SetToolTip(text, text.IsTextTrimmed ? Ui.TipContent(text.Text) : null);
            }
            // Cells stay hit-testable (a swatch carries a tooltip), so they
            // light the row too.
            content.PointerEntered += Lit;
            content.PointerExited += Unlit;
            Opens(content);
            Grid.SetColumn(content, i);
            Grid.SetRow(content, row);
            _grid.Children.Add(content);
            made.Parts.Add(content);
        }
        return made;
    }

    /// <summary>A row across every column, with no rule of its own: the buttons between two parts of a list.</summary>
    public Row AddBand(FrameworkElement content)
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var made = new Row();
        _rows.Add(made);
        Grid.SetRow(content, _row++);
        Grid.SetColumnSpan(content, _columns.Count);
        _grid.Children.Add(content);
        made.Parts.Add(content);
        return made;
    }

    /// <summary>
    /// Shows exactly these rows, in this order. A row that stays is only
    /// renumbered, never rebuilt, so nothing in it reloads.
    /// </summary>
    public void Place(IReadOnlyList<Row> rows)
    {
        foreach (var gone in _rows.Except(rows))
            foreach (var part in gone.Parts) _grid.Children.Remove(part);
        var present = _grid.Children.ToHashSet();
        for (var i = 0; i < rows.Count; i++)
        {
            foreach (var part in rows[i].Parts)
            {
                Grid.SetRow(part, i + 1);
                if (present.Contains(part)) continue;
                if (_columns[Grid.GetColumn(part)].Optional) part.Visibility = _fitted ? Visibility.Collapsed : Visibility.Visible;
                _grid.Children.Add(part);
            }
        }
    }

    private static IEnumerable<TextBlock> FaintText(UIElement? cell) => cell switch
    {
        TextBlock text when Equals(text.Foreground, OnyxTheme.TextFaintBrush) => [text],
        Panel panel => panel.Children.SelectMany(FaintText),
        Border border => FaintText(border.Child),
        _ => [],
    };

    public int RowCount => _row - 1;

    /// <summary>
    /// The table, at its panel's width. Not in a ScrollViewer: one offers its
    /// content infinite width, so the star column grew to the longest name and
    /// a single long one put a scroll bar under the whole table.
    /// </summary>
    public Grid Build() => _grid;
}
