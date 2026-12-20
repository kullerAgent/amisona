using System.Windows.Controls;
using System.Windows.Data;
using Amisona.App.ViewModels;

namespace Amisona.App.Views;

public partial class FirstRunView : UserControl
{
    public FirstRunView()
    {
        InitializeComponent();

        // Connected real devices first, the rest under a header (addendum 2.3). The grouping stays when the list changes.
        SourcePicker.Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DeviceChoice.Group)));
    }
}
