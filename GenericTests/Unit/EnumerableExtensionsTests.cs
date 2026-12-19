using Generic;
using JetBrains.Annotations;
using Xunit;

namespace GenericTests.Unit;

[TestSubject(typeof(EnumerableExtensions))]
public class EnumerableExtensionsTests
{
    [Fact]
    public void GivenThreeItems_WhenCombinationsOfTwo_ThenReturnsEachPairOnceInOrder()
    {
        // When
        var combinations = new[] { 1, 2, 3 }.Combinations(2).Select(c => c.ToArray()).ToArray();

        // Then
        Assert.Equal([[1, 2], [1, 3], [2, 3]], combinations);
    }

    [Fact]
    public void GivenItems_WhenCombinationsOfNone_ThenReturnsOneEmptyCombination()
    {
        // When
        var combinations = new[] { 1, 2, 3 }.Combinations(0).ToArray();

        // Then
        Assert.Empty(Assert.Single(combinations));
    }
}
