using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using NetOdometer.Shared.Controls;

namespace NetOdometer.Shared;

/// <summary>
/// Keys. On a TV the four arrows of the remote are the only way around, so the focus goes to the nearest
/// control in the direction pressed, and never leaves whatever is open on top of the screen.
/// </summary>
public partial class DashboardView
{
    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            // On a keyboard Escape leaves the walkthrough. A phone's or a remote's Back arrives on its own, and goes one stop back.
            case Key.Escape when _platform.Device == NetOdometer.Core.DeviceKind.Computer:
                if (TourLayer.IsVisible) { EndTour(); e.Handled = true; }
                else e.Handled = GoBack();
                return;
            // Some remotes send Select for the middle button, which the standard controls ignore.
            case Key.Select when e.Source is InputElement target:
                e.Handled = true;
                target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Enter, Source = target });
                target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = Key.Enter, Source = target });
                return;
        }
        if (!IsTv) return;
        var (dx, dy) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if (dx == 0 && dy == 0) return;
        e.Handled = true;
        Move(dx, dy);
    }

    /// <summary>Whatever is on top keeps the remote to itself.</summary>
    private Control Scope => AccessScreen.IsVisible ? AccessScreen : TourLayer.IsVisible ? TourCard : Layer.IsVisible ? Card : Root;

    /// <summary>Where a remote starts.</summary>
    private Control? FirstFocus() =>
        AccessScreen.IsVisible ? _accessGo
        : TourLayer.IsVisible ? _tourNext
        : Layer.IsVisible ? _cardFocus
        : KindTab;

    private Rect RectOf(Visual visual) => new(visual.TranslatePoint(default, Root) ?? default, visual.Bounds.Size);

    private void Move(int dx, int dy)
    {
        var scope = Scope;
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Control { IsEffectivelyVisible: true } from || !scope.IsVisualAncestorOf(from))
        {
            FirstFocus()?.Focus(NavigationMethod.Directional);
            return;
        }
        // Along the chart, left and right walk the bars until they run out.
        if (dx != 0 && from == Chart && Chart.Step(dx)) return;

        var a = RectOf(from);
        // Up and down stay in the column they started in while it has somewhere to go,
        // so Down from the chart reaches the apps under it and not the limit beside it.
        Visual? zone = dy == 0 || scope != Root ? null : TvSide.IsVisualAncestorOf(from) ? TvSide : TvMain.IsVisualAncestorOf(from) ? TvMain : null;
        Control? best = null;
        var (bestScore, bestHome, bestAcross) = (double.MaxValue, false, 0.0);
        var all = scope.GetVisualDescendants().OfType<Control>()
            .Where(to => to != from && to is Button or UsageChart && to.Focusable && to.IsEffectivelyVisible && to.IsEffectivelyEnabled).ToList();
        foreach (var to in all)
        {
            var home = zone is not null && zone.IsVisualAncestorOf(to);
            if (bestHome && !home) continue;
            var b = RectOf(to);
            var along = dx != 0 ? (dx > 0 ? b.Left - a.Right : a.Left - b.Right) : (dy > 0 ? b.Top - a.Bottom : a.Top - b.Bottom);
            if (along < -2) continue;
            var across = dx != 0
                ? Math.Max(0, Math.Max(a.Top, b.Top) - Math.Min(a.Bottom, b.Bottom))
                : Math.Max(0, Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right));
            // In a card, left and right keep to their row or the one beside it: Right from Close must not jump up to a language.
            if (dx != 0 && across > 80 && scope != Root) continue;
            var score = Math.Max(0, along) + across * 4;
            if (score < bestScore || home && !bestHome) (bestScore, best, bestHome, bestAcross) = (score, to, home, across);
        }
        // With nothing straight above or below, a row is entered at its start: Down from the plus button
        // reaches Save, not whichever button happens to end nearest.
        if (best is not null && dy != 0 && bestAcross > 0)
        {
            var row = RectOf(best);
            best = all.Where(to => (zone is not null && zone.IsVisualAncestorOf(to)) == bestHome && Math.Abs(RectOf(to).Center.Y - row.Center.Y) < 12)
                .MinBy(to => RectOf(to).Left) ?? best;
        }
        if (best is not null)
        {
            best.Focus(NavigationMethod.Directional);
            best.BringIntoView();
        }
        else if (dy != 0 && scope == Card && _cardScroller is { } scroller)
        {
            // Nothing further to press, but perhaps more to read.
            var most = Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height);
            scroller.Offset = new(0, Math.Clamp(scroller.Offset.Y + dy * 90, 0, most));
        }
    }
}
