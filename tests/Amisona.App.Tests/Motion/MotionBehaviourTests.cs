using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Amisona.App.Motion;

namespace Amisona.App.Tests.Motion;

public class MotionBehaviourTests
{
    [Fact]
    public void Without_motion_a_reveal_applies_at_once()
    {
        Sta.Run(() =>
        {
            var details = new StackPanel { Children = { new Border { Height = 40 } } };

            MotionKit.SetIsRevealed(details, false);
            Assert.Equal(Visibility.Collapsed, details.Visibility);

            MotionKit.SetIsRevealed(details, true);
            Assert.Equal(Visibility.Visible, details.Visibility);
            Assert.True(double.IsNaN(details.Height));
            Assert.False(details.HasAnimatedProperties);
        });
    }

    [Fact]
    public void With_motion_a_reveal_animates_then_lets_go_of_the_height()
    {
        Sta.Run(() =>
        {
            var details = new StackPanel { Children = { new Border { Height = 40 } } };
            var window = OffScreen(details, new FakeMotionPolicy(allowed: true));
            try
            {
                MotionKit.SetIsRevealed(details, false);
                Assert.Equal(Visibility.Visible, details.Visibility); // still closing
                Assert.True(details.HasAnimatedProperties);
                Sta.Pump(TimeSpan.FromMilliseconds(600));
                Assert.Equal(Visibility.Collapsed, details.Visibility);

                MotionKit.SetIsRevealed(details, true);
                Sta.Pump(TimeSpan.FromMilliseconds(600));
                Assert.Equal(Visibility.Visible, details.Visibility);
                Assert.False(details.HasAnimatedProperties);
                Assert.True(double.IsNaN(details.Height));
                Assert.Equal(40, details.ActualHeight);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_policy_that_turns_motion_off_stops_the_next_reveal_from_animating()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: true);
            var details = new StackPanel { Children = { new Border { Height = 40 } } };
            var window = OffScreen(details, policy);
            try
            {
                policy.AnimationsAllowed = false;

                MotionKit.SetIsRevealed(details, false);

                Assert.Equal(Visibility.Collapsed, details.Visibility);
                Assert.False(details.HasAnimatedProperties);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_collapsed_region_is_measured_at_the_width_it_last_had()
    {
        Sta.Run(() =>
        {
            // The parent's padding narrows the text: measured at the parent's width, it would wrap less. Once shown,
            // the element's own last width is what counts.
            var text = new TextBlock { Text = string.Join(" ", Enumerable.Repeat("word", 40)), TextWrapping = TextWrapping.Wrap };
            var host = new Border { Padding = new Thickness(100, 0, 100, 0), Child = text };
            var window = OffScreen(host, new FakeMotionPolicy(allowed: false));
            try
            {
                var shown = text.ActualHeight;
                MotionKit.SetIsRevealed(text, false);
                window.UpdateLayout();

                Assert.Equal(shown, MotionKit.NaturalHeight(text), 1);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_popup_opened_without_motion_shows_whole_even_after_an_animated_close()
    {
        Sta.Run(() =>
        {
            var content = new Border { Width = 50, Height = 50 };
            var window = OffScreen(content, new FakeMotionPolicy(allowed: true));
            try
            {
                // Where an animated close leaves it: faded out, held at 96 %.
                content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.Zero));
                content.BeginAnimation(MotionKit.ZoomProperty, new DoubleAnimation(0.96, TimeSpan.Zero));
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                MotionKit.Open(content, new Point(1, 0), allowed: false);

                Assert.False(content.HasAnimatedProperties);
                Assert.Equal(1, content.Opacity);
                Assert.Equal(1, MotionKit.GetZoom(content));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_press_shrinks_and_springs_back_only_with_motion()
    {
        Sta.Run(() =>
        {
            var policy = new FakeMotionPolicy(allowed: true);
            var button = new Button { Width = 80, Height = 30 };
            MotionKit.SetPressScale(button, 0.9);
            var window = OffScreen(button, policy);
            try
            {
                Raise(button, UIElement.PreviewMouseLeftButtonDownEvent);
                Sta.Pump(TimeSpan.FromMilliseconds(300));
                Assert.Equal(0.9, MotionKit.GetZoom(button), 3);

                Raise(button, UIElement.PreviewMouseLeftButtonUpEvent);
                Sta.Pump(TimeSpan.FromMilliseconds(500));
                Assert.Equal(1, MotionKit.GetZoom(button), 3);

                policy.AnimationsAllowed = false;
                Raise(button, UIElement.PreviewMouseLeftButtonDownEvent);
                Assert.False(button.HasAnimatedProperties);
                Assert.Equal(1, MotionKit.GetZoom(button));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_space_press_springs_back_when_the_element_loses_keyboard_focus()
    {
        Sta.Run(() =>
        {
            var button = new Button { Width = 80, Height = 30 };
            var other = new Button { Width = 80, Height = 30 };
            MotionKit.SetPressScale(button, 0.9);
            var window = OffScreen(button, new FakeMotionPolicy(allowed: true));
            try
            {
                ((Panel)window.Content).Children.Add(other);
                window.UpdateLayout();
                button.Focus();
                var keyDown = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(button), 0, Key.Space)
                {
                    RoutedEvent = UIElement.PreviewKeyDownEvent,
                };
                button.RaiseEvent(keyDown);
                Sta.Pump(TimeSpan.FromMilliseconds(300));
                Assert.Equal(0.9, MotionKit.GetZoom(button), 3);

                other.Focus();
                Sta.Pump(TimeSpan.FromMilliseconds(600));

                Assert.Equal(1, MotionKit.GetZoom(button), 3);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void After_the_spring_ends_the_element_has_no_animated_properties()
    {
        Sta.Run(() =>
        {
            var button = new Button { Width = 80, Height = 30 };
            MotionKit.SetPressScale(button, 0.9);
            var window = OffScreen(button, new FakeMotionPolicy(allowed: true));
            try
            {
                Raise(button, UIElement.PreviewMouseLeftButtonDownEvent);
                Sta.Pump(TimeSpan.FromMilliseconds(300));
                Raise(button, UIElement.PreviewMouseLeftButtonUpEvent);
                Sta.Pump(TimeSpan.FromMilliseconds(600));

                Assert.False(button.HasAnimatedProperties);
                MotionKit.SetZoom(button, 0.5);
                Assert.Equal(0.5, MotionKit.GetZoom(button));
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void Raise(UIElement element, RoutedEvent routedEvent) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent });

    /// <summary>A real window off the screen, so elements in it are loaded and laid out.</summary>
    private static Window OffScreen(UIElement content, IMotionPolicy policy)
    {
        var window = new Window
        {
            Content = new StackPanel { Children = { content } },
            Width = 300,
            Height = 200,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
        };
        MotionKit.SetPolicy(window, policy);
        window.Show();
        Sta.Pump(TimeSpan.FromMilliseconds(50));
        return window;
    }
}
