using Amisona.App.ViewModels;
using Amisona.Core.Engine;

namespace Amisona.App.Tests.ViewModels;

public class SourceCardViewModelTests
{
    private readonly FakeSharingEngine engine = new();
    private readonly TestClock clock = new();
    private readonly SourceCardViewModel card;

    public SourceCardViewModelTests()
    {
        card = new SourceCardViewModel(engine, clock.Read);
    }

    [Fact]
    public void Shows_the_source_and_that_it_is_the_windows_output()
    {
        card.Apply(Snap.Sharing());

        Assert.Equal("Headphones A", card.Name);
        Assert.Equal("src", card.Selected!.Id);
        Assert.True(card.IsWindowsOutput);
        Assert.False(card.ShowMakeWindowsOutput);
        Assert.Empty(engine.Calls);
    }

    [Fact]
    public void Lists_connected_real_devices_first_and_the_rest_under_a_header()
    {
        card.Apply(Snap.Sharing());

        Assert.Equal(new[] { "src", "b", "spdif", "c" }, card.Choices.Select(choice => choice.Id));
        Assert.Equal(new[] { "", "", "", Texts.FoldedGroup }, card.Choices.Select(choice => choice.Group));
    }

    [Fact]
    public void Offers_to_make_the_source_the_windows_output_when_it_is_not()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source("spdif", "Digital Output (USB Audio)", isWindowsOutput: false) });

        Assert.True(card.ShowMakeWindowsOutput);
        card.MakeWindowsOutputCommand.Execute(null);
        Assert.Equal(new[] { "MakeSourceWindowsOutput" }, engine.Calls);
    }

    [Fact]
    public void A_pick_is_sent_once_it_is_final()
    {
        card.Apply(Snap.Sharing());
        card.Selected = card.Choices.Single(choice => choice.Id == "b");
        card.Selected = card.Choices.Single(choice => choice.Id == "src");
        card.CommitPick();
        Assert.Empty(engine.Calls); // back to the source itself: nothing to send

        card.Selected = card.Choices.Single(choice => choice.Id == "c"); // arrowing through the list
        card.Selected = card.Choices.Single(choice => choice.Id == "b");
        Assert.Empty(engine.Calls);

        card.CommitPick();
        card.CommitPick();
        Assert.Equal(new[] { "SetSource b" }, engine.Calls);

        // A change of mind before the engine answered: back to the old source is a pick too.
        card.Selected = card.Choices.Single(choice => choice.Id == "src");
        card.CommitPick();
        Assert.Equal(new[] { "SetSource b", "SetSource src" }, engine.Calls);
    }

    [Fact]
    public void Snapshots_neither_undo_a_pick_in_progress_nor_one_just_sent()
    {
        card.Apply(Snap.Sharing());
        card.Selected = card.Choices.Single(choice => choice.Id == "b");

        card.Apply(Snap.Sharing()); // still says Headphones A
        Assert.Equal("b", card.Selected!.Id);

        card.CommitPick();
        clock.Now += 500;
        card.Apply(Snap.Sharing());
        Assert.Equal("b", card.Selected!.Id);

        clock.Now += 1000; // the engine never took it: the card shows the real source again
        card.Apply(Snap.Sharing());
        Assert.Equal("src", card.Selected!.Id);
    }

    [Fact]
    public void A_source_windows_no_longer_lists_still_shows_greyed()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source("gone", "Earbuds G", CaptureStatus.Missing, isWindowsOutput: false) });

        Assert.Equal("gone", card.Selected!.Id);
        Assert.False(card.Selected.IsActive);
        Assert.Equal("Earbuds G", card.Selected.Name);
        Assert.False(card.ShowMakeWindowsOutput);
    }

    [Fact]
    public void A_source_windows_no_longer_lists_heads_the_folded_group()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source("gone", "Earbuds G", CaptureStatus.Missing, isWindowsOutput: false) });

        // The connected devices stay on top: the group header must not come first.
        Assert.Equal(new[] { "src", "b", "spdif", "gone", "c" }, card.Choices.Select(choice => choice.Id));
    }

    [Fact]
    public void The_meter_uses_a_decibel_scale_and_falls_smoothly()
    {
        Assert.Equal(1, SourceCardViewModel.MeterLevel(1f), 3);
        Assert.Equal(2 / 3.0, SourceCardViewModel.MeterLevel(0.1f), 3);
        Assert.Equal(0, SourceCardViewModel.MeterLevel(0.0001f), 3);

        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 1f) });
        Assert.Equal(1, card.Level, 3);
        clock.Now += 100;
        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 0f) });
        Assert.Equal(0.92, card.Level, 3);
        clock.Now += 1000; // a second without snapshots, as while the window was hidden
        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 0f) });
        Assert.Equal(0.12, card.Level, 3);
    }

    [Fact]
    public void The_meter_is_empty_while_nothing_is_captured()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 1f) });

        card.Apply(Snap.Sharing() with { Sharing = false });

        Assert.Equal(0, card.Level);
        Assert.False(card.NothingPlaying);
    }

    [Fact]
    public void Says_nothing_is_playing_after_three_seconds_of_silence()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 0.5f) });

        clock.Now += SourceCardViewModel.QuietMilliseconds - 1;
        card.Apply(Snap.Sharing());
        Assert.False(card.NothingPlaying);

        clock.Now += 1;
        card.Apply(Snap.Sharing());
        Assert.True(card.NothingPlaying);

        card.Apply(Snap.Sharing() with { Source = Snap.Source(peak: 0.5f) });
        Assert.False(card.NothingPlaying);
    }

    [Fact]
    public void The_quiet_stretch_counts_from_when_the_capture_starts()
    {
        card.Apply(Snap.Sharing() with { Sharing = false });
        clock.Now += 60_000; // sharing was off for a minute
        card.Apply(Snap.Sharing());
        Assert.False(card.NothingPlaying);

        card.Apply(Snap.Sharing() with { Source = Snap.Source(status: CaptureStatus.Missing) });
        clock.Now += 60_000; // the source was away for a minute
        card.Apply(Snap.Sharing());
        Assert.False(card.NothingPlaying);
    }

    [Fact]
    public void A_missing_source_and_lost_audio_are_explained()
    {
        card.Apply(Snap.Sharing() with { Source = Snap.Source(status: CaptureStatus.Missing) });
        Assert.Equal("Not connected. Sharing resumes when it's back.", card.StatusText);

        card.Apply(Snap.Sharing() with { Source = Snap.Source(losses: 2) });
        Assert.Null(card.StatusText);
        Assert.Equal("Audio from the source skipped 2 times", card.LossesText);
    }
}
