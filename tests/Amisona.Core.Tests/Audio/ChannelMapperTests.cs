using Amisona.Core.Audio;

namespace Amisona.Core.Tests.Audio;

public class ChannelMapperTests
{
    [Fact]
    public void Stereo_to_mono_averages_the_channels()
    {
        var destination = new float[2];

        Assert.Equal(2, ChannelMapper.Map([0.2f, 0.4f, 1f, 0f], 2, destination, 1));
        Assert.Equal(0.3, destination[0], 5);
        Assert.Equal(0.5, destination[1], 5);
    }

    [Fact]
    public void Mono_to_stereo_duplicates_the_channel()
    {
        var destination = new float[4];

        Assert.Equal(4, ChannelMapper.Map([0.1f, 0.2f], 1, destination, 2));
        Assert.Equal(new[] { 0.1f, 0.1f, 0.2f, 0.2f }, destination);
    }

    [Fact]
    public void Same_channel_count_copies()
    {
        var destination = new float[2];

        ChannelMapper.Map([0.1f, 0.2f], 2, destination, 2);
        Assert.Equal(new[] { 0.1f, 0.2f }, destination);
    }

    [Fact]
    public void Stereo_to_six_channels_repeats_left_and_right()
    {
        var destination = new float[6];

        ChannelMapper.Map([0.1f, 0.2f], 2, destination, 6);
        Assert.Equal(new[] { 0.1f, 0.2f, 0.1f, 0.2f, 0.1f, 0.2f }, destination);
    }

    [Fact]
    public void Six_channels_to_stereo_keeps_the_front_pair()
    {
        var destination = new float[2];

        ChannelMapper.Map([0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f], 6, destination, 2);
        Assert.Equal(new[] { 0.1f, 0.2f }, destination);
    }

    [Fact]
    public void Throws_when_the_destination_is_too_small()
    {
        Assert.Throws<ArgumentException>(() => ChannelMapper.Map([0.1f, 0.2f], 1, new float[3], 2));
    }

    [Fact]
    public void A_trailing_partial_frame_is_dropped()
    {
        var destination = new float[5];

        Assert.Equal(2, ChannelMapper.Map([1f, 1f, 1f, 1f, 9f], 2, destination, 1));
        Assert.Equal(new[] { 1f, 1f, 0f, 0f, 0f }, destination);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_a_non_positive_source_channel_count(int sourceChannels)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => ChannelMapper.Map([0.1f, 0.2f], sourceChannels, new float[4], 2));
        Assert.Equal("sourceChannels", exception.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_a_non_positive_destination_channel_count(int destinationChannels)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => ChannelMapper.Map([0.1f, 0.2f], 2, new float[4], destinationChannels));
        Assert.Equal("destinationChannels", exception.ParamName);
    }
}
