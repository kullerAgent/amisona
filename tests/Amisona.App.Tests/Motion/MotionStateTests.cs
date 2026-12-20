using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Amisona.App.Motion;
using Amisona.App.Views;

namespace Amisona.App.Tests.Motion;

public class MotionStateTests
{
    [Fact]
    public void Without_motion_a_turn_a_fade_and_a_slide_apply_at_once()
    {
        Sta.Run(() =>
        {
            var chevron = new TextBlock();
            var check = new Border();
            var knob = new Border();

            MotionKit.SetTurned(chevron, true);
            MotionKit.SetShown(check, false);
            MotionKit.SetOffset(knob, 16);

            Assert.Equal(180, Assert.IsType<RotateTransform>(chevron.RenderTransform).Angle);
            Assert.Equal(0, check.Opacity);
            Assert.False(check.IsHitTestVisible);
            Assert.Equal(16, Assert.IsType<TranslateTransform>(knob.RenderTransform).X);
            Assert.False(chevron.HasAnimatedProperties || check.HasAnimatedProperties || knob.HasAnimatedProperties);
        });
    }

    [Theory]
    [InlineData(false, false, 0.0)]
    [InlineData(false, true, 0.0)]
    [InlineData(true, false, 16.0)]
    [InlineData(true, true, 12.0)]
    public void A_knob_sits_left_when_off_right_when_on_and_reaches_back_while_pressed(bool on, bool pressed, double expected)
    {
        var offset = new KnobOffset().Convert([on, pressed], typeof(double), null!, CultureInfo.InvariantCulture);

        Assert.Equal(expected, offset);
    }

    [Fact]
    public void Not_turns_true_to_false_and_anything_else_to_true()
    {
        var not = new Not();

        Assert.Equal(false, not.Convert(true, typeof(bool), null!, CultureInfo.InvariantCulture));
        Assert.Equal(true, not.Convert(false, typeof(bool), null!, CultureInfo.InvariantCulture));
        Assert.Equal(true, not.Convert(null!, typeof(bool), null!, CultureInfo.InvariantCulture));
        Assert.Equal(false, not.ConvertBack(true, typeof(bool), null!, CultureInfo.InvariantCulture));
    }
}
