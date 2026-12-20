using Amisona.App.ViewModels;

namespace Amisona.App.Tests.ViewModels;

public class FirstRunViewModelTests
{
    private readonly FakeSharingEngine engine = new();
    private readonly FirstRunViewModel firstRun;

    public FirstRunViewModelTests()
    {
        firstRun = new FirstRunViewModel(engine);
    }

    private void Tick(string id) => firstRun.Checklist.Single(choice => choice.Id == id).IsChecked = true;

    [Fact]
    public void Preselects_the_windows_output_and_lists_the_other_devices()
    {
        firstRun.Apply(Snap.FirstRun());

        Assert.Equal("src", firstRun.SelectedSource!.Id);
        Assert.Equal(new[] { "b", "spdif", "c" }, firstRun.Checklist.Select(choice => choice.Id));
        Assert.Equal(new[] { "b", "spdif" }, firstRun.Picks.Shown.Select(choice => choice.Id));
        Assert.Equal(new[] { "c" }, firstRun.Picks.Folded.Select(choice => choice.Id));
        Assert.Equal(new[] { "src", "b", "spdif", "c" }, firstRun.SourceChoices.Select(choice => choice.Id));
        Assert.Equal("Not connected", firstRun.Checklist.Single(choice => choice.Id == "c").Detail);
        Assert.Equal("USB", firstRun.Checklist.Single(choice => choice.Id == "spdif").Detail);
        Assert.Equal("", firstRun.Checklist.Single(choice => choice.Id == "b").Detail);
        Assert.False(firstRun.ShowMakeWindowsOutput);
    }

    [Fact]
    public void A_folded_device_can_still_be_ticked()
    {
        firstRun.Apply(Snap.FirstRun());

        firstRun.Picks.Folded.Single().IsChecked = true;

        Assert.True(firstRun.HasTicked);
        Assert.True(firstRun.StartCommand.CanExecute(null));
    }

    [Fact]
    public void Suggests_the_silent_output_and_uses_it()
    {
        firstRun.Apply(Snap.FirstRun());
        Assert.True(firstRun.ShowTip);
        Assert.Equal("Tip: use Digital Output (USB Audio) as the source. Then all your headphones play the same copy, stay in step and share one volume panel.", firstRun.TipText);

        firstRun.UseTipCommand.Execute(null);

        Assert.Equal("spdif", firstRun.SelectedSource!.Id);
        Assert.True(firstRun.MakeWindowsOutput);
        Assert.False(firstRun.ShowTip);
        Assert.Equal(new[] { "src", "b", "c" }, firstRun.Checklist.Select(choice => choice.Id));
    }

    [Fact]
    public void Another_source_after_the_tip_starts_without_make_it_the_windows_output()
    {
        firstRun.Apply(Snap.FirstRun());
        firstRun.UseTipCommand.Execute(null);

        firstRun.SelectedSource = firstRun.SourceChoices.Single(choice => choice.Id == "b");
        Tick("c");
        firstRun.StartCommand.Execute(null);

        Assert.False(firstRun.MakeWindowsOutput);
        Assert.Equal(new[] { "CompleteFirstRun b [c] False" }, engine.Calls);
    }

    [Fact]
    public void A_device_list_refresh_keeps_make_it_the_windows_output()
    {
        firstRun.Apply(Snap.FirstRun());
        firstRun.UseTipCommand.Execute(null);
        // Imitates WPF's ComboBox: while its list is replaced it clears its pick and pushes null into the binding.
        firstRun.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FirstRunViewModel.SourceChoices)) firstRun.SelectedSource = null; };

        firstRun.Apply(Snap.FirstRun([.. Snap.Devices, Snap.Device("d", "Earbuds D")]));

        Assert.Equal("spdif", firstRun.SelectedSource!.Id);
        Assert.True(firstRun.MakeWindowsOutput);
    }

    [Fact]
    public void Make_it_the_windows_output_is_ignored_while_it_is_hidden()
    {
        firstRun.Apply(Snap.FirstRun());
        firstRun.MakeWindowsOutput = true; // hidden: the source already is the Windows output

        Tick("b");
        firstRun.StartCommand.Execute(null);

        Assert.Equal(new[] { "CompleteFirstRun src [b] False" }, engine.Calls);
    }

    [Fact]
    public void No_tip_without_a_silent_output()
    {
        firstRun.Apply(Snap.FirstRun([Snap.Device("src", "Headphones A"), Snap.Device("b", "My Earbuds")]));

        Assert.Null(firstRun.TipText);
        Assert.False(firstRun.ShowTip);
    }

    [Fact]
    public void Starting_needs_a_ticked_output_and_sends_the_choices()
    {
        firstRun.Apply(Snap.FirstRun());
        Assert.False(firstRun.StartCommand.CanExecute(null));
        Assert.False(firstRun.HasTicked);

        Tick("b");
        Assert.True(firstRun.StartCommand.CanExecute(null));
        Assert.True(firstRun.HasTicked);
        firstRun.StartCommand.Execute(null);

        Assert.Equal(new[] { "CompleteFirstRun src [b] False" }, engine.Calls);
    }

    [Fact]
    public void A_tick_returns_when_its_device_stops_being_the_source()
    {
        firstRun.Apply(Snap.FirstRun());
        Tick("b");

        firstRun.SelectedSource = firstRun.SourceChoices.Single(choice => choice.Id == "b");
        Assert.DoesNotContain(firstRun.Checklist, choice => choice.Id == "b");
        firstRun.SelectedSource = firstRun.SourceChoices.Single(choice => choice.Id == "spdif");

        Assert.True(firstRun.Checklist.Single(choice => choice.Id == "b").IsChecked);
        Assert.False(firstRun.Checklist.Single(choice => choice.Id == "c").IsChecked);
    }

    [Fact]
    public void Ticks_survive_device_changes()
    {
        firstRun.Apply(Snap.FirstRun());
        Tick("b");

        firstRun.Apply(Snap.FirstRun([.. Snap.Devices, Snap.Device("d", "Earbuds D")]));

        Assert.True(firstRun.Checklist.Single(choice => choice.Id == "b").IsChecked);
        Assert.Contains(firstRun.Checklist, choice => choice.Id == "d");
    }

    [Fact]
    public void A_source_that_is_not_the_windows_output_can_be_made_it()
    {
        firstRun.Apply(Snap.FirstRun());
        firstRun.SelectedSource = firstRun.SourceChoices.Single(choice => choice.Id == "spdif");
        Assert.True(firstRun.ShowMakeWindowsOutput);

        firstRun.MakeWindowsOutput = true;
        Tick("b");
        firstRun.StartCommand.Execute(null);

        Assert.Equal(new[] { "CompleteFirstRun spdif [b] True" }, engine.Calls);
    }
}
