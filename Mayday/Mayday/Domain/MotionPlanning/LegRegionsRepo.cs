using LanguageExt;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Where the legs' regions worked out from one posture map are saved, as their <see cref="LegReachSurvey"/>, so a
/// planner started again on the same map and the same build loads them in milliseconds instead of building them,
/// which takes seconds. Each implementation is for one posture map, the one its planner is given.
/// </summary>
public interface LegRegionsRepo
{
    /// <summary>
    /// The survey saved under <paramref name="buildKey"/> for this repo's posture map as it is now; none when nothing
    /// is saved, or what is saved was saved under another build key or for other map contents.
    /// </summary>
    Option<LegReachSurvey> Load(string buildKey);

    /// <summary>
    /// Saves <paramref name="survey"/> under <paramref name="buildKey"/> for this repo's posture map as it is now,
    /// replacing what was saved.
    /// </summary>
    void Store(string buildKey, LegReachSurvey survey);
}
