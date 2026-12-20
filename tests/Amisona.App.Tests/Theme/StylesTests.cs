using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Amisona.App.ViewModels;
using Amisona.Core.Devices;
using Amisona.Core.Hosting;

namespace Amisona.App.Tests.Theme;

/// <summary>Templates in Styles.xaml, laid out with the widths their places give them.</summary>
public class StylesTests
{
    private const double BoxWidth = 260;

    static StylesTests()
    {
        // Styles.xaml loads from a pack:// URI; WPF registers that scheme when Application first runs, and tests never
        // create one.
        RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
    }

    [Fact]
    public void A_long_source_name_in_the_closed_box_is_cut_with_an_ellipsis() => Sta.Run(() =>
    {
        var name = LayOutSourceName("Digital output (a USB audio adapter with a long name)");

        Assert.Equal(TextTrimming.CharacterEllipsis, name.TextTrimming);
        Assert.InRange(name.ActualWidth, 1, BoxWidth);
        Assert.True(name.ActualWidth < FullWidth(name), "The name should be too long for the box.");
    });

    [Fact]
    public void A_short_source_name_in_the_closed_box_keeps_its_full_width() => Sta.Run(() =>
    {
        var name = LayOutSourceName("Headphones A");

        Assert.Equal(FullWidth(name), name.ActualWidth, precision: 1);
    });

    /// <summary>Lays out the source template in a box <see cref="BoxWidth"/> wide and gives back its name text.</summary>
    private static TextBlock LayOutSourceName(string deviceName)
    {
        var styles = new ResourceDictionary { Source = new Uri("pack://application:,,,/Amisona;component/Theme/Styles.xaml") };
        var device = new DeviceInfo("id", deviceName, EndpointState.Active, EndpointFormFactor.Spdif, null, ConnectionKind.Usb);
        var presenter = new ContentPresenter
        {
            Content = new DeviceChoice(new ListedDevice(device, deviceName)),
            ContentTemplate = (DataTemplate)styles["SourceChoiceTemplate"],
        };
        var box = new Border { Width = BoxWidth, Height = 40, Child = presenter };

        // The first pass builds the template; its bindings are in after the pump, and the second pass lays them out.
        for (var pass = 0; pass < 2; pass++)
        {
            box.InvalidateMeasure();
            box.Measure(new Size(BoxWidth, 40));
            box.Arrange(new Rect(0, 0, BoxWidth, 40));
            box.UpdateLayout();
            Sta.Pump(TimeSpan.FromMilliseconds(20));
        }

        var name = (TextBlock)presenter.ContentTemplate.FindName("DeviceName", presenter);
        Assert.Equal(deviceName, name.Text);
        return name;
    }

    /// <summary>How wide the text is with all the room it wants.</summary>
    private static double FullWidth(TextBlock text)
    {
        var free = new TextBlock
        {
            Text = text.Text,
            FontFamily = text.FontFamily,
            FontSize = text.FontSize,
            FontWeight = text.FontWeight,
        };
        free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return free.DesiredSize.Width;
    }
}
