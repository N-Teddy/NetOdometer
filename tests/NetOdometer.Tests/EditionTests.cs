using NetOdometer.Core;

namespace NetOdometer.Tests;

public class EditionTests
{
    /// <summary>The tests are built like anything else from the code, so they see what a developer runs.</summary>
    [Fact]
    public void A_build_from_the_code_keeps_apart_from_the_released_app()
    {
        Assert.True(Edition.IsDev);
        Assert.NotEqual("NetOdometer", Edition.Name);
        Assert.NotEqual("netodometer", Edition.Id);
        Assert.Equal(Path.Combine("data", "NetOdometer Dev", "usage.db"), Edition.DatabaseIn("data"));
        Assert.Equal("Open NetOdometer Dev", Words.Get("tray.open", Words.English));
    }
}
