using System.Text.Json;
using JetBrains.Annotations;
using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using Xunit;

namespace MaydayTests.Unit.DataAccess;

[TestSubject(typeof(LegRegionsFileRepo))]
public sealed class LegRegionsFileRepoTests : IDisposable
{
    const string BuildKey = "LegRegions v1; test";

    // Each leg reaches two cells, in no particular order, each toward some of its neighbours.
    static readonly LegReachSurvey Survey = new(MaydayLegId.AllLegIds.ToDictionary(
        l => l,
        IReadOnlyList<ReachedCell> (l) =>
        [
            new ReachedCell(new Xyz(0.125, -0.015625, -0.09375), (1 << 26) - 1),
            new ReachedCell(new Xyz(0.140625, l.Value() * 0.015625, 0), 1 << l.Value() % 26),
        ]));

    // A directory of its own per test, holding a stand-in for the posture map file: the repo only hashes it.
    readonly DirectoryInfo _directory = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "MaydayTests", nameof(LegRegionsFileRepoTests), Guid.NewGuid().ToString()));

    public LegRegionsFileRepoTests() => File.WriteAllText(MapPath, "{ \"map\": 1 }");

    public void Dispose() => _directory.Delete(recursive: true);

    string MapPath => Path.Combine(_directory.FullName, LegPostureByPositionMapFileRepo.DefaultMapFileName);

    string RegionsPath => Path.Combine(_directory.FullName, LegRegionsFileRepo.DefaultRegionsFileName);

    [Fact]
    public void GivenNoRegionsFile_WhenLoad_ThenNone()
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);

        // When
        var loaded = repo.Load(BuildKey);

        // Then
        Assert.True(loaded.IsNone);
    }

    [Fact]
    public void GivenStoredSurvey_WhenLoadUnderTheSameKey_ThenGivesTheSameCellsBesideTheMap()
    {
        // Given
        LegRegionsFileRepo.ForDefaultMapIn(_directory).Store(BuildKey, Survey);

        // When
        var loaded = LegRegionsFileRepo.ForDefaultMapIn(_directory).Load(BuildKey);

        // Then
        Assert.True(File.Exists(RegionsPath));
        Assert.True(loaded.IsSome);
        AssertSameCells(Survey, loaded.First());
    }

    [Fact]
    public void GivenStoredSurvey_WhenLoadUnderAnotherBuildKey_ThenNone()
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);
        repo.Store(BuildKey, Survey);

        // When
        var loaded = repo.Load("LegRegions v2; test");

        // Then
        Assert.True(loaded.IsNone);
    }

    [Fact]
    public void GivenStoredSurvey_WhenTheMapFileChangesAndLoad_ThenNone()
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);
        repo.Store(BuildKey, Survey);
        File.WriteAllText(MapPath, "{ \"map\": 2 }");

        // When
        var loaded = repo.Load(BuildKey);

        // Then
        Assert.True(loaded.IsNone);
    }

    [Fact]
    public void GivenStoredSurvey_WhenStoreAnotherUnderANewKey_ThenReplacesItAndLeavesNoOtherFile()
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);
        repo.Store(BuildKey, Survey);
        var noCells = new LegReachSurvey(
            MaydayLegId.AllLegIds.ToDictionary(l => l, IReadOnlyList<ReachedCell> (_) => []));

        // When
        repo.Store("LegRegions v2; test", noCells);

        // Then
        Assert.True(repo.Load(BuildKey).IsNone);
        AssertSameCells(noCells, repo.Load("LegRegions v2; test").First());
        Assert.Equal(
            [LegPostureByPositionMapFileRepo.DefaultMapFileName, LegRegionsFileRepo.DefaultRegionsFileName],
            _directory.GetFiles().Select(f => f.Name).Order());
    }

    [Fact]
    public void GivenRegionsFileWithAnUnknownLegName_WhenLoad_ThenThrowsFormatException()
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);
        repo.Store(BuildKey, Survey);
        File.WriteAllText(RegionsPath, File.ReadAllText(RegionsPath).Replace("LeftFront", "LeftMiddle"));

        // When
        Action load = () => repo.Load(BuildKey);

        // Then
        Assert.Throws<FormatException>(load);
    }

    [Theory]
    [InlineData("null", typeof(InvalidOperationException))]
    [InlineData("[1, 2]", typeof(JsonException))]
    public void GivenRegionsFileThatIsNoSavedRegions_WhenLoad_ThenThrows(string content, Type expected)
    {
        // Given
        var repo = LegRegionsFileRepo.ForDefaultMapIn(_directory);
        File.WriteAllText(RegionsPath, content);

        // When
        Action load = () => repo.Load(BuildKey);

        // Then
        Assert.Throws(expected, load);
    }

    static void AssertSameCells(LegReachSurvey expected, LegReachSurvey actual)
    {
        Assert.Equal(expected.Legs.Keys.Order(), actual.Legs.Keys.Order());
        foreach (var (legId, cells) in expected.Legs)
            Assert.Equal(cells, actual.Legs[legId]);
    }
}
