using Amisona.App.ViewModels;
using Amisona.Core.Engine;
using Amisona.Core.Hosting;

namespace Amisona.App.Tests.ViewModels;

public class MainViewModelTests
{
    private readonly FakeSharingEngine engine = new();
    private readonly FakeAutostart autostart = new();
    private readonly TestClock clock = new();
    private readonly MainViewModel main;

    public MainViewModelTests()
    {
        main = new MainViewModel(engine, autostart, clock.Read);
    }

    [Fact]
    public void Shows_whether_it_is_sharing_and_to_how_many()
    {
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds"), Snap.Output(2, "c", "Speaker C", OutputState.Waiting)) with { Source = Snap.Source(peak: 0.5f) });

        Assert.True(main.Sharing);
        Assert.Equal("Stop sharing", main.TraySharingText);
        Assert.Equal("Sharing to 1 of 2", main.StatusText);
        Assert.True(main.IsFlowing);
        Assert.True(main.Source.IsFlowing);
        Assert.True(main.HasOutputs);
        Assert.Equal("Keep Windows on Headphones A", main.KeepWindowsLabel);
    }

    [Fact]
    public void The_button_starts_and_stops_sharing()
    {
        main.Apply(Snap.Sharing() with { Sharing = false });
        main.ToggleSharingCommand.Execute(null);

        main.Apply(Snap.Sharing());
        main.ToggleSharingCommand.Execute(null);

        Assert.Equal(new[] { "StartSharing", "StopSharing" }, engine.Calls);
        Assert.Equal("Stop sharing", main.TraySharingText);
    }

    [Fact]
    public void Sharing_cannot_be_toggled_during_the_first_run()
    {
        main.Apply(Snap.FirstRun());

        Assert.False(main.ToggleSharingCommand.CanExecute(null));
        main.Apply(Snap.Sharing());
        Assert.True(main.ToggleSharingCommand.CanExecute(null));
    }

    [Fact]
    public void The_source_stops_flowing_once_nothing_plays()
    {
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")) with { Source = Snap.Source(peak: 0.5f) });
        Assert.True(main.Source.IsFlowing);

        clock.Now += 3000;
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));

        Assert.True(main.IsFlowing);
        Assert.False(main.Source.IsFlowing);
    }

    [Fact]
    public void Keeps_each_nodes_view_model_while_its_output_stays()
    {
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds"), Snap.Output(2, "c", "Speaker C")));
        var earbuds = main.Outputs[0];
        earbuds.IsExpanded = true;

        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds", OutputState.Waiting), Snap.Output(3, "spdif", "Digital Output (USB Audio)")));

        Assert.Same(earbuds, main.Outputs[0]);
        Assert.True(earbuds.IsExpanded);
        Assert.Equal("Turn it on to join", earbuds.StatusText);
        Assert.Equal(new[] { 1, 3 }, main.Outputs.Select(node => node.Key.Value));
    }

    [Fact]
    public void Staying_outputs_follow_the_engines_order_while_a_removed_one_stays_listed()
    {
        var later = new MainViewModel(engine, autostart, clock.Read, (_, _) => { });
        later.Apply(Snap.Sharing(Snap.Output(1, "a", "Headphones A"), Snap.Output(2, "b", "Earbuds B"), Snap.Output(3, "c", "Speaker C")));
        var nodeB = later.Outputs[1];

        later.Apply(Snap.Sharing(Snap.Output(3, "c", "Speaker C"), Snap.Output(1, "a", "Headphones A")));

        Assert.Equal(new[] { 3, 1 }, later.Outputs.Where(node => !node.IsLeaving).Select(node => node.Key.Value));
        Assert.True(nodeB.IsLeaving);
        Assert.Contains(nodeB, later.Outputs);
    }

    [Fact]
    public void A_leaving_output_revived_in_a_new_place_is_ordered_with_the_rest()
    {
        var later = new MainViewModel(engine, autostart, clock.Read, (_, _) => { });
        later.Apply(Snap.Sharing(Snap.Output(1, "a", "Headphones A"), Snap.Output(2, "b", "Earbuds B")));
        var nodeB = later.Outputs[1];
        later.Apply(Snap.Sharing(Snap.Output(1, "a", "Headphones A")));
        Assert.True(nodeB.IsLeaving);

        later.Apply(Snap.Sharing(Snap.Output(2, "b", "Earbuds B"), Snap.Output(1, "a", "Headphones A")));

        Assert.False(nodeB.IsLeaving);
        Assert.Equal(new[] { 2, 1 }, later.Outputs.Select(node => node.Key.Value));
    }

    [Fact]
    public void A_removed_output_collapses_out_before_it_leaves_the_list()
    {
        var waits = new List<(TimeSpan Delay, Action Action)>();
        var later = new MainViewModel(engine, autostart, clock.Read, (delay, action) => waits.Add((delay, action)));
        later.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds"), Snap.Output(2, "spdif", "Digital Output (USB Audio)")));
        var earbuds = later.Outputs[0];

        later.Apply(Snap.Sharing(Snap.Output(2, "spdif", "Digital Output (USB Audio)")));

        Assert.True(earbuds.IsLeaving);
        Assert.Same(earbuds, later.Outputs[0]);
        var (delay, remove) = Assert.Single(waits);
        Assert.Equal(MainViewModel.LeaveTime, delay);

        remove();
        Assert.Equal(new[] { 2 }, later.Outputs.Select(node => node.Key.Value));
    }

    [Fact]
    public void An_output_that_comes_back_while_its_tile_collapses_stays()
    {
        var waits = new List<Action>();
        var later = new MainViewModel(engine, autostart, clock.Read, (_, action) => waits.Add(action));
        later.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));
        var earbuds = later.Outputs[0];
        later.Apply(Snap.Sharing());
        Assert.False(later.HasOutputs);

        later.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));
        waits.Single()();

        Assert.False(earbuds.IsLeaving);
        Assert.Same(earbuds, Assert.Single(later.Outputs));
        Assert.True(later.HasOutputs);
    }

    [Fact]
    public void An_output_that_leaves_again_waits_for_its_own_collapse()
    {
        var waits = new List<Action>();
        var later = new MainViewModel(engine, autostart, clock.Read, (_, action) => waits.Add(action));
        later.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));
        later.Apply(Snap.Sharing());
        later.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));
        later.Apply(Snap.Sharing());

        waits[0](); // the first collapse's wait ends while the second collapse runs
        Assert.Single(later.Outputs);

        waits[1]();
        Assert.Empty(later.Outputs);
    }

    [Fact]
    public void Offers_the_devices_that_are_neither_outputs_nor_the_source()
    {
        main.Apply(Snap.Sharing(Snap.Output(1, "b", "My Earbuds")));

        Assert.Equal(new[] { "spdif", "c" }, main.AddableDevices.Select(choice => choice.Id));
        Assert.Equal(new[] { "spdif" }, main.Addable.Shown.Select(choice => choice.Id));
        Assert.Equal(new[] { "c" }, main.Addable.Folded.Select(choice => choice.Id));
        main.AddOutputCommand.Execute(main.AddableDevices[0]);
        Assert.Equal(new[] { "AddOutput spdif" }, engine.Calls);
    }

    [Fact]
    public void Shows_the_notice_and_dismisses_it()
    {
        main.Apply(Snap.Sharing() with { Notice = new Notice(7, "Moved it back.") });
        Assert.True(main.HasNotice);
        Assert.Equal("Moved it back.", main.NoticeText);

        main.DismissNoticeCommand.Execute(null);

        Assert.Equal(new[] { "DismissNotice 7" }, engine.Calls);
    }

    [Fact]
    public void The_switches_go_to_the_engine_and_autostart_to_the_registry()
    {
        main.Apply(Snap.FirstRun());

        main.KeepWindowsOutput = false;
        main.StartWithWindows = true;

        Assert.Equal(new[] { "SetKeepWindowsOutput False", "SetStartWithWindows True" }, engine.Calls);
        Assert.Equal(new[] { true }, autostart.Calls);
    }

    [Fact]
    public void Start_with_windows_goes_back_off_when_windows_refuses_it()
    {
        main.Apply(Snap.Sharing());
        autostart.Succeeds = false;

        main.StartWithWindows = true;

        Assert.False(main.StartWithWindows);
        Assert.Empty(engine.Calls);
    }

    [Fact]
    public void A_switch_does_not_flip_back_from_an_older_snapshot()
    {
        main.Apply(Snap.Sharing());
        main.KeepWindowsOutput = false;

        clock.Now += 500;
        main.Apply(Snap.Sharing());

        Assert.False(main.KeepWindowsOutput);
    }

    [Fact]
    public void Writes_the_autostart_entry_once_after_setup_so_it_follows_the_exe()
    {
        main.Apply(Snap.FirstRun());
        Assert.Empty(autostart.Calls);

        main.Apply(Snap.Sharing() with { StartWithWindows = true });
        main.Apply(Snap.Sharing() with { StartWithWindows = true });

        Assert.Equal(new[] { true }, autostart.Calls);
    }

    [Fact]
    public void Without_outputs_nothing_flows_and_the_empty_state_shows()
    {
        main.Apply(Snap.Sharing());

        Assert.False(main.HasOutputs);
        Assert.False(main.IsFlowing);
        Assert.False(main.Source.IsFlowing);
    }

    [Fact]
    public void Shows_the_first_run_screen_until_set_up()
    {
        main.Apply(Snap.FirstRun());
        Assert.True(main.IsFirstRun);
        Assert.Equal("src", main.FirstRun.SelectedSource!.Id);

        main.Apply(Snap.Sharing());
        Assert.False(main.IsFirstRun);
    }
}
