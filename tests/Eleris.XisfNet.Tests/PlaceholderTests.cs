using Eleris.XisfNet;

namespace Eleris.XisfNet.Tests;

public class PlaceholderTests
{
    [Fact]
    public void NameIsXisf() => Assert.Equal("XISF", Placeholder.Name);
}
