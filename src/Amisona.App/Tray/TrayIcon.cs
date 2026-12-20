using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Amisona.App.Motion;
using Amisona.App.ViewModels;
using H.NotifyIcon;

namespace Amisona.App.Tray;

/// <summary>
/// The tray icon and its menu (spec 7): filled while sharing, an outline when stopped. Menu: status line, Start or
/// Stop sharing, Open Amisona, Start with Windows, Quit. A left click opens the window.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int SmallIconWidth = 49; // SM_CXSMICON

    private readonly MainViewModel viewModel;
    private readonly Action<TaskbarIcon> create;
    private readonly TaskbarIcon icon;
    private readonly System.Drawing.Icon sharingIcon;
    private readonly System.Drawing.Icon stoppedIcon;
    private readonly DispatcherTimer retry;

    /// <param name="motion">
    /// Windows' animation-effects setting alone: the menu usually opens while the window is hidden (addendum 2.5).
    /// </param>
    public TrayIcon(MainViewModel viewModel, Action open, Action quit, IMotionPolicy motion)
        : this(viewModel, open, quit, AddToTaskbar, TimeSpan.FromSeconds(2), motion)
    {
    }

    /// <summary>Tests pass their own <paramref name="create"/>, so no real icon appears on the taskbar.</summary>
    internal TrayIcon(MainViewModel viewModel, Action open, Action quit, Action<TaskbarIcon> create, TimeSpan retryInterval, IMotionPolicy? motion = null)
    {
        this.viewModel = viewModel;
        this.create = create;

        var status = new MenuItem { IsEnabled = false };
        status.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(MainViewModel.StatusText)));
        var toggle = new MenuItem { Command = viewModel.ToggleSharingCommand };
        toggle.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(MainViewModel.TraySharingText)));
        var startWithWindows = new MenuItem { Header = "Start with Windows", IsCheckable = true };
        startWithWindows.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(MainViewModel.StartWithWindows)) { Mode = BindingMode.TwoWay });
        // The menu has the popover look (ThemeWatcher sets Fluent's menu colours) and grows up from the taskbar.
        var menu = new ContextMenu();
        MotionKit.SetPolicy(menu, motion);
        // (0.5, 1): grows up from the bottom edge, which assumes the taskbar is at the bottom of the screen.
        MotionKit.SetPopupOrigin(menu, new Point(0.5, 1));
        MotionKit.SetAnimatesPopup(menu, true);
        menu.Items.Add(status);
        menu.Items.Add(new Separator());
        menu.Items.Add(toggle);
        menu.Items.Add(new MenuItem { Header = "Open Amisona", Command = new RelayCommand(open) });
        menu.Items.Add(startWithWindows);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Quit", Command = new RelayCommand(quit) });

        // Whatever can fail comes before the view model knows about the tray, and what was made is let go if it does,
        // so a tray that can't be built leaves nothing behind.
        try
        {
            sharingIcon = LoadIcon("Amisona.ico");
            stoppedIcon = LoadIcon("Amisona-off.ico");
            icon = new TaskbarIcon
            {
                // H.NotifyIcon replaces the menu's DataContext with the icon's (or the icon itself), so it goes here.
                DataContext = viewModel,
                ContextMenu = menu,
                LeftClickCommand = new RelayCommand(open),
                NoLeftClickDelay = true,
            };
            retry = new DispatcherTimer { Interval = retryInterval };
            retry.Tick += (_, _) => Create();
            icon.TrayIcon.MessageWindow.TaskbarCreated += OnTaskbarCreated;
            Update();
            Create();
        }
        catch
        {
            retry?.Stop();
            icon?.Dispose();
            sharingIcon?.Dispose();
            stoppedIcon?.Dispose();
            throw;
        }

        viewModel.PropertyChanged += OnViewModelChanged;
    }

    /// <summary>The library's icon, for tests.</summary>
    internal TaskbarIcon TaskbarIcon => icon;

    public void Dispose()
    {
        viewModel.PropertyChanged -= OnViewModelChanged;
        icon.TrayIcon.MessageWindow.TaskbarCreated -= OnTaskbarCreated;
        retry.Stop();
        icon.Dispose();
        sharingIcon.Dispose();
        stoppedIcon.Dispose();
    }

    // false: ForceCreate(true) would also put the whole process in Windows' efficiency mode, for good, which slows every
    // thread, the audio threads included.
    private static void AddToTaskbar(TaskbarIcon icon) => icon.ForceCreate(false);

    /// <summary>
    /// Adds the icon to the taskbar. At sign-in (the --minimized launch) Explorer may not be ready yet and refuses it, so
    /// rather than stop the app the tray tries again every 2 s until the icon is there.
    /// </summary>
    private void Create()
    {
        try
        {
            create(icon);
            retry.Stop();
        }
        catch (InvalidOperationException ex) when (ex is not ObjectDisposedException)
        {
            retry.Start();
        }
    }

    /// <summary>
    /// Explorer restarted. H.NotifyIcon adds the icon again first (its handler was subscribed before this one) but
    /// ignores a refusal, so if the icon isn't back the tray tries again, as at sign-in. The message window is made by
    /// <see cref="Create"/> on the UI thread, so its messages, this one included, arrive there.
    /// </summary>
    private void OnTaskbarCreated(object? sender, EventArgs e)
    {
        if (!icon.IsCreated)
        {
            retry.Start();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.Sharing) or nameof(MainViewModel.StatusText))
        {
            Update();
        }
    }

    private void Update()
    {
        var picture = viewModel.Sharing ? sharingIcon : stoppedIcon;
        var text = $"Amisona: {viewModel.StatusText}";

        // UpdateIcon, not the Icon property: setting Icon makes H.NotifyIcon dispose the icon it held before, and the tray
        // switches back and forth between these two. While Explorer is restarting or not responding the shell refuses
        // a change; H.NotifyIcon then keeps the old picture and text, and adds the icon again with those when the
        // taskbar comes back. So a refused change is stored where that re-add reads it.
        if (!icon.UpdateIcon(picture))
        {
            icon.TrayIcon.Icon = picture.Handle;
        }

        try
        {
            icon.ToolTipText = text;
        }
        catch (InvalidOperationException ex) when (ex is not ObjectDisposedException)
        {
            icon.TrayIcon.ToolTip = text;
        }
    }

    /// <summary>The .ico's image closest to the tray's icon size at this display's scaling.</summary>
    private static System.Drawing.Icon LoadIcon(string file)
    {
        var size = Math.Max(16, GetSystemMetrics(SmallIconWidth));
        using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Amisona;component/Assets/{file}")).Stream;
        return new System.Drawing.Icon(stream, size, size);
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetSystemMetrics(int index);
}
