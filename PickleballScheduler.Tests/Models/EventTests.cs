using PickleballScheduler.Models;

namespace PickleballScheduler.Tests.Models;

public class EventTests
{
    private static Event WithRounds(params int[] byesPerRound) => new()
    {
        Name = "E",
        Rounds = byesPerRound.Select((n, i) => new Round
        {
            RoundNumber = i + 1,
            Byes = Enumerable.Range(1, n).Select(p => new Bye { PlayerId = p }).ToList(),
        }).ToList(),
    };

    [Fact]
    public void HasAnyByes_FalseWhenNoRoundHasByes() => Assert.False(WithRounds(0, 0, 0).HasAnyByes());

    [Fact]
    public void HasAnyByes_TrueWhenOneRoundHasABye() => Assert.True(WithRounds(0, 2, 0).HasAnyByes());

    [Fact]
    public void HasAnyByes_FalseWithNoRounds() => Assert.False(WithRounds().HasAnyByes());
}
