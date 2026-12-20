using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;

namespace Amisona.App.Motion;

/// <summary>
/// Popup motion (addendum 2.5): popovers, menus, dropdowns and the tray menu fade in and grow from 96 % at the corner
/// they open from. <see cref="ClosePopup"/> fades one out before closing it, for the closes the app makes itself (a pick
/// in a menu); a popup that a click elsewhere dismisses closes at once.
/// A ContextMenu lives in its own popup root and doesn't inherit the window's <c>MotionKit.Policy</c>, so whoever
/// creates one sets the policy on it (the tray menu does). The fade and the 96 % growth need
/// <c>AllowsTransparency="True"</c> on a <see cref="Popup"/>.
/// </summary>
public static partial class MotionKit
{
    /// <summary>On a Popup, a ContextMenu or a ComboBox (its dropdown).</summary>
    public static readonly DependencyProperty AnimatesPopupProperty = DependencyProperty.RegisterAttached(
        "AnimatesPopup", typeof(bool), typeof(MotionKit), new PropertyMetadata(false, OnAnimatesPopupChanged));

    /// <summary>The corner the popup grows from, relative to its own size: (1, 0) for one that opens down from a button's right edge.</summary>
    public static readonly DependencyProperty PopupOriginProperty = DependencyProperty.RegisterAttached(
        "PopupOrigin", typeof(Point), typeof(MotionKit), new PropertyMetadata(new Point(0, 0)));

    /// <summary>Counts opens and closes, so a fade-out that a newer open replaced doesn't close the popup.</summary>
    private static readonly DependencyProperty PopupVersionProperty = DependencyProperty.RegisterAttached(
        "PopupVersion", typeof(int), typeof(MotionKit), new PropertyMetadata(0));

    public static bool GetAnimatesPopup(DependencyObject element) => (bool)element.GetValue(AnimatesPopupProperty);

    public static void SetAnimatesPopup(DependencyObject element, bool value) => element.SetValue(AnimatesPopupProperty, value);

    public static Point GetPopupOrigin(DependencyObject element) => (Point)element.GetValue(PopupOriginProperty);

    public static void SetPopupOrigin(DependencyObject element, Point value) => element.SetValue(PopupOriginProperty, value);

    /// <summary>Fades and shrinks the popup's content, then closes it; at once when motion isn't allowed.</summary>
    public static void ClosePopup(Popup popup)
    {
        if (!popup.IsOpen)
        {
            return;
        }

        if (popup.Child is not FrameworkElement content || !Allowed(popup))
        {
            popup.IsOpen = false;
            return;
        }

        var version = NextPopupVersion(popup);
        var fade = new DoubleAnimation(0, MotionTimings.Fast) { EasingFunction = MotionTimings.Out };
        fade.Completed += (_, _) =>
        {
            if ((int)popup.GetValue(PopupVersionProperty) != version)
            {
                return; // opened again meanwhile: the new open owns the content
            }

            popup.IsOpen = false;
            Rest(content);
        };
        content.BeginAnimation(UIElement.OpacityProperty, fade);
        Grow(content, GetPopupOrigin(popup), 1, 0.96, MotionTimings.Fast, MotionTimings.Out);
    }

    private static void OnAnimatesPopupChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var on = (bool)e.NewValue;
        switch (d)
        {
            case Popup popup:
                popup.Opened -= OnPopupOpened;
                if (on)
                {
                    popup.Opened += OnPopupOpened;
                }

                break;
            case ContextMenu menu:
                menu.Opened -= OnContextMenuOpened;
                if (on)
                {
                    menu.Opened += OnContextMenuOpened;
                }

                break;
            case ComboBox box:
                box.DropDownOpened -= OnDropDownOpened;
                if (on)
                {
                    box.DropDownOpened += OnDropDownOpened;
                }

                break;
        }
    }

    private static void OnPopupOpened(object? sender, EventArgs e)
    {
        var popup = (Popup)sender!;
        NextPopupVersion(popup);
        if (popup.Child is FrameworkElement content)
        {
            Open(content, GetPopupOrigin(popup), Allowed(popup));
        }
    }

    private static void OnContextMenuOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        Open(menu, GetPopupOrigin(menu), Allowed(menu));
    }

    private static void OnDropDownOpened(object? sender, EventArgs e)
    {
        var box = (ComboBox)sender!;
        if (box.Template.FindName("PART_Popup", box) is Popup { Child: FrameworkElement content })
        {
            Open(content, GetPopupOrigin(box), Allowed(box));
        }
    }

    /// <summary>Shows the content as it opens: fading in and growing from 96 % with motion, whole at once without.</summary>
    internal static void Open(FrameworkElement content, Point origin, bool allowed)
    {
        if (!allowed)
        {
            // An animated close may have left it faded out at 96 %.
            Rest(content);
            return;
        }

        content.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, MotionTimings.Normal) { EasingFunction = MotionTimings.Out });
        Grow(content, origin, 0.96, 1, MotionTimings.Normal, MotionTimings.Spring);
    }

    private static int NextPopupVersion(Popup popup)
    {
        var version = (int)popup.GetValue(PopupVersionProperty) + 1;
        popup.SetValue(PopupVersionProperty, version);
        return version;
    }

    /// <summary>Lets go of any fade or growth: the content shows whole.</summary>
    private static void Rest(FrameworkElement content)
    {
        content.BeginAnimation(UIElement.OpacityProperty, null);
        content.BeginAnimation(ZoomProperty, null);
        content.Opacity = 1;
    }

    private static void Grow(FrameworkElement content, Point origin, double from, double to, Duration duration, IEasingFunction easing)
    {
        content.RenderTransformOrigin = origin;
        content.BeginAnimation(ZoomProperty, new DoubleAnimation(from, to, duration) { EasingFunction = easing });
    }
}
