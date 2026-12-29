using JetBrains.Annotations;
using Mayday.Domain;
using RobotDomain.Structures;
using Xunit;
using static Mayday.Domain.MaydayLegId;

namespace MaydayTests.Unit.Domain;

[TestSubject(typeof(MaydayStructureSet<>))]
public class MaydayStructureSetTests
{
    static readonly MaydayStructureSet<string> Set = new(RF: "RF", RC: "RC", RB: "RB", LF: "LF", LC: "LC", LB: "LB");

    [Fact]
    public void GivenAValuePerLeg_WhenIndexedByEachLegId_ThenIsThatLegsValue()
    {
        // When, Then
        Assert.Equal("RF", Set[RightFront]);
        Assert.Equal("RC", Set[RightCenter]);
        Assert.Equal("RB", Set[RightBack]);
        Assert.Equal("LF", Set[LeftFront]);
        Assert.Equal("LC", Set[LeftCenter]);
        Assert.Equal("LB", Set[LeftBack]);
    }

    [Fact]
    public void GivenAnIdOfNoLeg_WhenIndexed_ThenThrowsKeyNotFoundException()
    {
        // Given
        var noLeg = new MaydayLegId((Side)2, SidePosition.Front);

        // When, Then
        Assert.Throws<KeyNotFoundException>(() => Set[noLeg]);
    }

    [Fact]
    public void GivenAValuePerLeg_WhenEnumeratedAndMapped_ThenKeepsTheOrderOfToLegDictAndEveryLegsValue()
    {
        // When
        var mapped = Set.Map(v => v.ToLowerInvariant());

        // Then
        Assert.Equal(Set.ToLegDict().Values, Set);
        Assert.Equal(new MaydayStructureSet<string>("rf", "rc", "rb", "lf", "lc", "lb"), mapped);
    }
}
