using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Amisona.App.Controls;
using Amisona.App.Motion;
using Amisona.App.ViewModels;

namespace Amisona.App.Views;

public partial class OutputNodeView : UserControl, ISignalEnd
{
    public OutputNodeView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old)
            {
                old.PropertyChanged -= OnNodeChanged;
            }

            if (e.NewValue is INotifyPropertyChanged node)
            {
                node.PropertyChanged += OnNodeChanged;
            }

            UpdateLeaving();
        };
    }

    public FrameworkElement Port => PortDot;

    public bool IsFlowing => DataContext is OutputNodeViewModel { IsFlowing: true, IsLeaving: false };

    private void OnNodeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OutputNodeViewModel.IsLeaving))
        {
            UpdateLeaving();
        }
    }

    /// <summary>
    /// A leaving tile acts on an output that's gone, so it takes no clicks, drags or keys while it collapses. Focus in
    /// it moves on first, past its own controls, to the next tile or the Add output slot.
    /// </summary>
    private void UpdateLeaving()
    {
        var leaving = DataContext is OutputNodeViewModel { IsLeaving: true };
        if (leaving)
        {
            var request = new TraversalRequest(FocusNavigationDirection.Next);
            for (var step = 0; step < 20 && IsKeyboardFocusWithin && Keyboard.FocusedElement is UIElement focused; step++)
            {
                if (!focused.MoveFocus(request))
                {
                    break;
                }
            }
        }

        IsEnabled = !leaving;
    }

    /// <summary>Test sound pops the output's port when pressed (addendum 2.5).</summary>
    private void TestSound_Click(object sender, RoutedEventArgs e)
    {
        // A mouse press already pulses from the window's pointer handler; from the keyboard the window is asked.
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice && Window.GetWindow(this) is MainWindow window)
        {
            window.PulseAt(PortDot);
        }

        if (MotionKit.Allowed(this))
        {
            PortDot.RenderTransformOrigin = new Point(0.5, 0.5);
            PortDot.BeginAnimation(
                MotionKit.ZoomProperty,
                new DoubleAnimation(1.9, 1, MotionTimings.Slow) { EasingFunction = MotionTimings.Spring });
        }
    }
}
