using DataUsage.App.State;
using Microsoft.UI.Xaml;

namespace DataUsage.App.Views;

public enum PageKind
{
    Overview,
    Apps,
    App,
    Activity,
    Sync,
}

public sealed record Route(PageKind Kind, string? AppKey = null);

/// <summary>What every page needs from the shell.</summary>
public sealed class PageContext
{
    public required AppState State { get; init; }
    public required Action<Route> Navigate { get; init; }

    /// <summary>Reloads and rebuilds the current page in place, keeping the scroll position.</summary>
    public required Action Redraw { get; init; }

    public required Window Window { get; init; }
}

/// <summary>
/// A page reads its data off the UI thread, then builds its tree from it.
/// Keeping the two apart is what lets a full-history query run without the
/// window freezing.
/// </summary>
public interface IPage
{
    /// <summary>Runs on a worker thread: queries only, no UI.</summary>
    void Load();

    /// <summary>Runs on the UI thread, after <see cref="Load"/>.</summary>
    UIElement Build();

    /// <summary>
    /// Fills the page with stand-in data (<see cref="Views.Placeholder"/>) in
    /// place of <see cref="Load"/>, so <see cref="Build"/> can draw its loading
    /// skeleton. No database access.
    /// </summary>
    void Placeholder();

    /// <summary>Where the page's "←" link, Backspace and Alt+Left go; null for a top-level page.</summary>
    Route? Back => null;

    /// <summary>Puts the keyboard in the page's search box (`/` and Ctrl+F); false when the page has none.</summary>
    bool FocusSearch() => false;

    /// <summary>The page's search box, so a click outside it can take the keyboard away; null when it has none.</summary>
    UIElement? Search => null;
}
