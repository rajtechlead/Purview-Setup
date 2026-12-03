using PurviewCopilot.Infrastructure.Deployment;
using Xunit;

namespace PurviewCopilot.Tests;

public class BoundedTextTests
{
    [Fact]
    public async Task ReadsEverythingWhenTheOutputIsWithinTheCap()
    {
        using var reader = new StringReader("line one\nline two");

        var text = await BoundedText.ReadAsync(reader, 1024);

        Assert.Equal("line one\nline two", text);
        Assert.DoesNotContain(BoundedText.TruncationMarker, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TruncatesAtTheCapAndMarksTheOutput()
    {
        using var reader = new StringReader(new string('a', 5000));

        var text = await BoundedText.ReadAsync(reader, 100);

        Assert.StartsWith(new string('a', 100), text, StringComparison.Ordinal);
        Assert.EndsWith(BoundedText.TruncationMarker, text, StringComparison.Ordinal);
        Assert.Equal(100 + BoundedText.TruncationMarker.Length, text.Length);
    }

    [Fact]
    public async Task DoesNotMarkOutputThatExactlyFillsTheCap()
    {
        using var reader = new StringReader(new string('b', 100));

        var text = await BoundedText.ReadAsync(reader, 100);

        Assert.Equal(100, text.Length);
        Assert.DoesNotContain(BoundedText.TruncationMarker, text, StringComparison.Ordinal);
    }
}
