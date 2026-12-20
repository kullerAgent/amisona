using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Amisona.App.Controls;
using Amisona.App.ViewModels;

namespace Amisona.App.Views;

public partial class SourceCardView : UserControl, ISignalEnd
{
    public SourceCardView()
    {
        InitializeComponent();

        // Connected real devices first, the rest under a header (addendum 2.3). The grouping stays when the list changes.
        SourcePicker.Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DeviceChoice.Group)));
    }

    public FrameworkElement Port => PortDot;

    /// <summary>The halo button, where the start bloom comes from.</summary>
    public FrameworkElement Halo => HaloButton;

    public bool IsFlowing => DataContext is SourceCardViewModel { IsFlowing: true };

    private void Source_DropDownClosed(object sender, EventArgs e) => CommitPick();

    private void Source_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitPick();
        }
    }

    private void Source_IsKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            CommitPick();
        }
    }

    private void CommitPick() => (DataContext as SourceCardViewModel)?.CommitPick();
}
