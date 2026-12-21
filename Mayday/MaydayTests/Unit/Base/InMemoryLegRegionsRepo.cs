using LanguageExt;
using Mayday.Domain.MotionPlanning;
using static LanguageExt.Prelude;

namespace MaydayTests.Unit.Base;

/// <summary>
/// A <see cref="LegRegionsRepo"/> held in memory, for any map: loads the survey last stored, or given, under the same
/// build key, and counts the stores. Starts empty unless given a survey.
/// </summary>
public sealed class InMemoryLegRegionsRepo : LegRegionsRepo
{
    readonly Lock _lock = new();
    (string Key, LegReachSurvey Survey)? _saved;
    int _stores;

    public InMemoryLegRegionsRepo()
    {
    }

    /// <summary>A repo holding <paramref name="survey"/> under <paramref name="buildKey"/>.</summary>
    public InMemoryLegRegionsRepo(string buildKey, LegReachSurvey survey) => _saved = (buildKey, survey);

    /// <summary>How many times <see cref="Store"/> was called.</summary>
    public int Stores
    {
        get
        {
            lock (_lock)
                return _stores;
        }
    }

    public Option<LegReachSurvey> Load(string buildKey)
    {
        lock (_lock)
            return _saved is var (key, survey) && key == buildKey ? Some(survey) : None;
    }

    public void Store(string buildKey, LegReachSurvey survey)
    {
        lock (_lock)
        {
            _saved = (buildKey, survey);
            _stores++;
        }
    }
}
