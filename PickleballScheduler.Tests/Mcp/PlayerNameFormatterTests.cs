using PickleballScheduler.Mcp;

namespace PickleballScheduler.Tests.Mcp;

public class PlayerNameFormatterTests
{
    [Theory]
    [InlineData("Chris Caruso", "Chris C.")]
    [InlineData("Mary Ann Smith", "Mary S.")]
    [InlineData("Cher", "Cher")]
    [InlineData("Chris C.", "Chris C.")]
    [InlineData("Chris C", "Chris C")]
    [InlineData("  chris   caruso ", "chris C.")]
    [InlineData("Bob Smith Jr.", "Bob S.")]
    [InlineData("Bob Smith III", "Bob S.")]
    [InlineData("Ann O'Neil", "Ann O.")]
    [InlineData("Li Wei-Chen", "Li W.")]
    [InlineData("Chris Caruso (Guest)", "Chris C.")]
    [InlineData("Chris Caruso [Waitlist]", "Chris C.")]
    [InlineData("Chris Caruso *", "Chris C.")]
    [InlineData("Caruso, Chris", "Chris C.")]
    [InlineData("Smith Jr., Bob", "Bob S.")]
    public void ShortensSingleName(string input, string expected)
        => Assert.Equal(new[] { expected }, PlayerNameFormatter.ShortenAll(new[] { input }));

    [Theory]
    [InlineData(new[] { "Chris Caruso", "Chris Cole" }, new[] { "Chris Ca.", "Chris Co." })]
    [InlineData(new[] { "Chris Cole", "Chris Coleman" }, new[] { "Chris Cole", "Chris Colem." })]
    [InlineData(new[] { "Chris Caruso", "Chris Caruso" }, new[] { "Chris C.", "Chris C." })]
    [InlineData(new[] { "Chris C.", "Chris Caruso" }, new[] { "Chris C.", "Chris C." })]
    [InlineData(new[] { "Ann Lee", "Bo Lee" }, new[] { "Ann L.", "Bo L." })]
    [InlineData(new[] { "chris caruso", "Chris Cole", "Ann Lee" }, new[] { "chris Ca.", "Chris Co.", "Ann L." })]
    public void ResolvesCollisions(string[] input, string[] expected)
        => Assert.Equal(expected, PlayerNameFormatter.ShortenAll(input));
}
