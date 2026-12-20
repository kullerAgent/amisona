using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Amisona.App.Controls;
using Amisona.App.Motion;
using Amisona.App.ViewModels;

namespace Amisona.App.Views;

public partial class MainWindow : Window
{
    /// <summary>How soon after a pick in the Add output menu its output must arrive to get its pulse.</summary>
    private static readonly TimeSpan PickToAdd = TimeSpan.FromSeconds(2);

    private readonly MainViewModel viewModel;
    private readonly AmbientMotionPolicy ambientMotion;
    private readonly AmbientClock clock;

    /// <summary>The notice last announced; null once dismissed, so the same notice coming back is said again.</summary>
    private string? announced;

    /// <summary>Announces the notice once the strip has opened; a newer notice restarts it, so only the newest is said.</summary>
    private DispatcherTimer? announcing;

    private DateTime pickedAt = DateTime.MinValue;
    private string? pickedId;

    public MainWindow(MainViewModel viewModel, IMotionPolicy systemMotion)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        DataContext = viewModel;

        // Everything in the window moves only with Windows' animation effects on and the window showing; ambient
        // motion also stops in a high-contrast theme (addendum 2.4, 2.5).
        var motion = new WindowMotionPolicy(systemMotion, this);
        ambientMotion = new AmbientMotionPolicy(motion);
        clock = new AmbientClock(ambientMotion);
        MotionKit.SetPolicy(this, motion);
        MotionKit.SetClock(this, clock);
        Closed += (_, _) =>
        {
            clock.Dispose();
            ambientMotion.Dispose();
            motion.Dispose();
        };

        Cables.Slot = new PortEnd(SlotPort);
        SettingsPopup.CustomPopupPlacementCallback = AlignRightEdges;
        Follow(SettingsPopup, SettingsButton);
        Follow(AddMenu, AddButton);
        AddButton.IsEnabledChanged += AddButton_IsEnabledChanged;
        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.Outputs.CollectionChanged += OnOutputsChanged;
        ShowNotice();
    }

    /// <summary>The settings popover opens under its button, right edges lined up.</summary>
    private static CustomPopupPlacement[] AlignRightEdges(Size popup, Size target, Point offset) =>
        [new CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height + 6), PopupPrimaryAxis.Horizontal)];

    /// <summary>
    /// A popover works from the keyboard: it takes focus when it opens (Tab and the arrow keys cycle inside it), and
    /// Escape closes it and gives focus back to its opener. Opened from the keyboard, focus goes to its first control;
    /// opened with the mouse, to the popover itself, so no row looks hovered that the pointer isn't on.
    /// </summary>
    private static void Follow(Popup popup, UIElement opener)
    {
        popup.Opened += (_, _) => popup.Dispatcher.InvokeAsync(
            () =>
            {
                if (popup.Child is not UIElement content)
                {
                    return;
                }

                if (InputManager.Current.MostRecentInputDevice is KeyboardDevice)
                {
                    content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                }
                else
                {
                    content.Focus();
                }
            },
            DispatcherPriority.Input);
        popup.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                MotionKit.ClosePopup(popup);
                opener.Focus();
            }
        };
    }

    /// <summary>Every click sends a soft pulse of light through the background, behind the glass (addendum 2.5).</summary>
    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => Ambient.Pulse(e.GetPosition(Ambient));

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.NoticeText):
                ShowNotice();
                break;
            case nameof(MainViewModel.IsFirstRun) when !viewModel.IsFirstRun:
                RiseIntoMain();
                break;
            case nameof(MainViewModel.Sharing) when viewModel.Sharing:
                // Starting sharing blooms the accent from the halo button. Once laid out: after the first run, the
                // main screen shows in the same update.
                Dispatcher.InvokeAsync(BloomFromHalo, DispatcherPriority.Loaded);
                break;
        }
    }

    /// <summary>
    /// The first run gives way to the main screen: it fades in while rising 10 px (addendum 2.5). The first run itself
    /// is collapsed by its binding at once. Both animations are cleared when done, so the values are base again.
    /// </summary>
    private void RiseIntoMain()
    {
        if (!MotionKit.Allowed(this))
        {
            return;
        }

        var rise = new TranslateTransform(0, 10);
        MainScreen.RenderTransform = rise;
        var fade = new DoubleAnimation(0, 1, MotionTimings.Slow) { EasingFunction = MotionTimings.Out };
        fade.Completed += (_, _) =>
        {
            MainScreen.BeginAnimation(OpacityProperty, null);
            MainScreen.RenderTransform = Transform.Identity;
        };
        MainScreen.BeginAnimation(OpacityProperty, fade);
        rise.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, MotionTimings.Slow) { EasingFunction = MotionTimings.Out });
    }

    /// <summary>A pulse of light at the middle of an element, for presses that don't come from the pointer.</summary>
    internal void PulseAt(FrameworkElement element)
    {
        if (element.IsVisible)
        {
            Ambient.Pulse(element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), Ambient));
        }
    }

    private void BloomFromHalo()
    {
        if (SourceView.Halo is { IsVisible: true } halo)
        {
            Ambient.Bloom(halo.TranslatePoint(new Point(halo.ActualWidth / 2, halo.ActualHeight / 2), Ambient));
        }
    }

    /// <summary>An output just added from the menu gets a pulse of light at its port, once its tile is laid out (addendum 2.5).</summary>
    private void OnOutputsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems?[0] is not OutputNodeViewModel node
            || pickedId is null || node.DeviceId != pickedId || DateTime.UtcNow - pickedAt > PickToAdd)
        {
            return;
        }

        pickedAt = DateTime.MinValue;
        pickedId = null;
        Dispatcher.InvokeAsync(
            () =>
            {
                if (OutputList.ItemContainerGenerator.ContainerFromItem(node) is DependencyObject container
                    && VisualTreeHelper.GetChildrenCount(container) > 0
                    && VisualTreeHelper.GetChild(container, 0) is ISignalEnd { Port: { IsVisible: true } port })
                {
                    Ambient.Pulse(port.TranslatePoint(new Point(port.ActualWidth / 2, port.ActualHeight / 2), Ambient));
                }
            },
            DispatcherPriority.Loaded);
    }

    /// <summary>
    /// The notice keeps its last text while the strip closes. WPF announces a live region only when told to: each
    /// notice is said once the strip has opened, including one that comes back after it was dismissed.
    /// </summary>
    private void ShowNotice()
    {
        var text = viewModel.NoticeText;
        if (text == announced)
        {
            return;
        }

        announced = text;
        if (text is null)
        {
            announcing?.Stop();
            return;
        }

        NoticeLine.Text = text;
        if (announcing is null)
        {
            announcing = new DispatcherTimer(DispatcherPriority.Loaded, Dispatcher) { Interval = MotionTimings.Normal.TimeSpan };
            announcing.Tick += (_, _) =>
            {
                announcing.Stop();
                UIElementAutomationPeer.CreatePeerForElement(NoticeLine)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            };
        }

        announcing.Stop();
        announcing.Start();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsPopup.IsOpen = !SettingsPopup.IsOpen;

    private void AddOutput_Click(object sender, RoutedEventArgs e)
    {
        viewModel.Addable.IsOpen = false;
        AddMenu.IsOpen = true;
    }

    private void AddableDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DeviceChoice choice })
        {
            pickedAt = DateTime.UtcNow;
            pickedId = choice.Id;
            viewModel.AddOutputCommand.Execute(choice);
            MotionKit.ClosePopup(AddMenu);
            AddButton.Focus();
        }
    }

    /// <summary>
    /// Picking the last addable device disables the button while it (or its menu) holds focus; focus would be lost,
    /// so it steps back to the previous control (the last output's tile).
    /// </summary>
    private void AddButton_IsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true || !(AddButton.IsKeyboardFocused || AddMenu.Child?.IsKeyboardFocusWithin == true))
        {
            return;
        }

        AddButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
    }

    /// <summary>The Add output slot's port, where its idle branch arrives.</summary>
    private sealed class PortEnd(FrameworkElement port) : ISignalEnd
    {
        public FrameworkElement Port => port;

        public bool IsFlowing => false;
    }
}
