using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using Amisona.App.Controls;
using Amisona.App.Motion;

namespace Amisona.App.Tests.Controls;

public class FaderRowTests
{
    /// <summary>A row 200 px wide at 70 %, laid out without a window.</summary>
    private static FaderRow Row()
    {
        var row = new FaderRow { Value = 70 };
        row.Measure(new Size(200, 50));
        row.Arrange(new Rect(0, 0, 200, 50));
        return row;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 50)]
    [InlineData(151, 76)]
    [InlineData(101, 51)]
    [InlineData(-30, 0)]
    [InlineData(260, 100)]
    public void The_volume_follows_the_pointer_across_the_row_in_whole_steps(double x, double expected)
    {
        Assert.Equal(expected, FaderRow.ValueAt(x, 200, 0, 100));
    }

    [Fact]
    public void A_drag_sets_the_volume_only_once_it_has_moved_past_four_pixels()
    {
        Sta.Run(() =>
        {
            var row = Row();
            row.PointerDown(100);

            row.PointerMove(104);
            Assert.Equal(70, row.Value);

            row.PointerMove(150);
            Assert.Equal(75, row.Value);

            row.PointerUp();
            Assert.False(row.IsExpanded);
        });
    }

    [Fact]
    public void A_click_without_a_drag_opens_and_closes_the_details()
    {
        Sta.Run(() =>
        {
            var row = Row();

            row.PointerDown(100);
            row.PointerUp();
            Assert.True(row.IsExpanded);
            Assert.Equal(70, row.Value);

            row.PointerDown(20);
            row.PointerUp();
            Assert.False(row.IsExpanded);
        });
    }

    [Fact]
    public void The_row_keeps_its_fill_inside_the_tiles_corners()
    {
        Sta.Run(() =>
        {
            var row = Row();
            row.CornerRadius = 17;

            var closed = Assert.IsType<RectangleGeometry>(row.Clip);
            Assert.Equal(new Rect(0, 0, 200, 50), closed.Rect);
            Assert.Equal(17, closed.RadiusX);

            row.IsExpanded = true;
            var open = Assert.IsType<RectangleGeometry>(row.Clip);
            Assert.Equal(new Rect(0, 0, 200, 67), open.Rect); // the bottom corners fall below the row
        });
    }

    [Fact]
    public void With_motion_the_bottom_corners_round_off_once_the_details_have_collapsed()
    {
        Sta.Run(() =>
        {
            var row = new FaderRow { Width = 200, Height = 50, CornerRadius = 17, IsExpanded = true };
            var window = new Window
            {
                Content = row,
                Width = 300,
                Height = 100,
                Left = -10000,
                Top = -10000,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            MotionKit.SetPolicy(window, new FakeMotionPolicy(allowed: true));
            window.Show();
            try
            {
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                row.IsExpanded = false;
                Assert.Equal(67, Assert.IsType<RectangleGeometry>(row.Clip).Rect.Height);

                Sta.Pump(TimeSpan.FromMilliseconds(500));
                Assert.Equal(50, Assert.IsType<RectangleGeometry>(row.Clip).Rect.Height);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_size_change_while_the_details_collapse_keeps_the_open_shape()
    {
        Sta.Run(() =>
        {
            var row = new FaderRow { Width = 200, Height = 50, CornerRadius = 17, IsExpanded = true };
            var window = new Window
            {
                Content = row,
                Width = 300,
                Height = 100,
                Left = -10000,
                Top = -10000,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            MotionKit.SetPolicy(window, new FakeMotionPolicy(allowed: true));
            window.Show();
            try
            {
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                row.IsExpanded = false;
                row.Width = 180;
                Sta.Pump(TimeSpan.FromMilliseconds(50));
                var during = Assert.IsType<RectangleGeometry>(row.Clip);
                Assert.Equal(180, during.Rect.Width);
                Assert.Equal(67, during.Rect.Height);

                Sta.Pump(TimeSpan.FromMilliseconds(500));
                Assert.Equal(50, Assert.IsType<RectangleGeometry>(row.Clip).Rect.Height);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void A_real_click_on_a_shown_row_opens_and_closes_the_details()
    {
        Sta.Run(() =>
        {
            var row = new FaderRow { Value = 70, Width = 200, Height = 50 };
            var window = new Window
            {
                Content = row,
                Width = 300,
                Height = 100,
                Left = -10000,
                Top = -10000,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            window.Show();
            try
            {
                Sta.Pump(TimeSpan.FromMilliseconds(50));

                Click(row);
                Assert.True(row.IsExpanded);
                Assert.False(row.IsMouseCaptured);
                Assert.Equal(70, row.Value);

                Click(row);
                Assert.False(row.IsExpanded);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData(Key.Right, 75)]
    [InlineData(Key.Up, 75)]
    [InlineData(Key.Left, 65)]
    [InlineData(Key.Down, 65)]
    [InlineData(Key.PageUp, 80)]
    [InlineData(Key.PageDown, 60)]
    [InlineData(Key.Home, 0)]
    [InlineData(Key.End, 100)]
    public void The_keys_change_the_volume(Key key, double expected)
    {
        Sta.Run(() =>
        {
            var row = Row();

            Assert.True(row.HandleKey(key));

            Assert.Equal(expected, row.Value);
        });
    }

    [Fact]
    public void A_held_enter_or_space_does_not_flip_the_details_again()
    {
        Sta.Run(() =>
        {
            var row = Row();

            Assert.True(row.HandleKey(Key.Enter));
            Assert.True(row.HandleKey(Key.Enter, isRepeat: true));
            Assert.True(row.HandleKey(Key.Space, isRepeat: true));
            Assert.True(row.IsExpanded);

            Assert.True(row.HandleKey(Key.Right, isRepeat: true));
            Assert.Equal(75, row.Value);
        });
    }

    [Fact]
    public void Enter_and_space_open_the_details_and_other_keys_are_left_alone()
    {
        Sta.Run(() =>
        {
            var row = Row();

            Assert.True(row.HandleKey(Key.Enter));
            Assert.True(row.IsExpanded);
            Assert.True(row.HandleKey(Key.Space));
            Assert.False(row.IsExpanded);
            Assert.False(row.HandleKey(Key.Tab));
        });
    }

    [Fact]
    public void Screen_readers_get_a_slider_that_expands_with_its_name_and_status()
    {
        Sta.Run(() =>
        {
            var row = Row();
            AutomationProperties.SetName(row, "Volume of Earbuds B");
            AutomationProperties.SetHelpText(row, "Playing");

            var peer = Assert.IsType<FaderRowAutomationPeer>(UIElementAutomationPeer.CreatePeerForElement(row));

            Assert.Equal(AutomationControlType.Slider, peer.GetAutomationControlType());
            Assert.Equal("Volume of Earbuds B", peer.GetName());
            Assert.Equal("Playing", peer.GetHelpText());
            var range = Assert.IsAssignableFrom<IRangeValueProvider>(peer.GetPattern(PatternInterface.RangeValue));
            Assert.Equal(70, range.Value);
            range.SetValue(40);
            Assert.Equal(40, row.Value);

            var expand = Assert.IsAssignableFrom<IExpandCollapseProvider>(peer.GetPattern(PatternInterface.ExpandCollapse));
            Assert.Equal(ExpandCollapseState.Collapsed, expand.ExpandCollapseState);
            expand.Expand();
            Assert.True(row.IsExpanded);
        });
    }

    [Fact]
    public void To_screen_readers_the_text_inside_the_row_is_not_separate()
    {
        Sta.Run(() =>
        {
            var row = Row();
            row.Template = new ControlTemplate(typeof(FaderRow)) { VisualTree = new FrameworkElementFactory(typeof(TextBlock)) };
            row.ApplyTemplate();

            var peer = UIElementAutomationPeer.CreatePeerForElement(row);

            Assert.Null(peer.GetChildren());
        });
    }

    /// <summary>Mouse down and up where the pointer is, as Windows sends them.</summary>
    private static void Click(UIElement element)
    {
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    }
}
