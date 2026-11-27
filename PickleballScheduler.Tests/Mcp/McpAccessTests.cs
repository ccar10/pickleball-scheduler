using PickleballScheduler.Mcp;

namespace PickleballScheduler.Tests.Mcp;

public class McpAccessTests
{
    [Theory]
    [InlineData(null, "x")]
    [InlineData("", "")]
    [InlineData("k", null)]
    [InlineData("k", "")]
    [InlineData("Key", "key")]
    [InlineData("k", "k2")]
    public void Rejects(string? configured, string? provided)
        => Assert.False(McpAccess.IsAuthorized(configured, provided));

    [Fact]
    public void AcceptsExactMatch()
        => Assert.True(McpAccess.IsAuthorized("k", "k"));
}
