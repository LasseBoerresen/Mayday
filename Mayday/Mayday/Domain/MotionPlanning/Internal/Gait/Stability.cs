using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Whether the grounded feet hold the robot up: where its centre of mass is, and how far inside their support area it
/// stays while a leg swings.
/// </summary>
public static class Stability
{
    /// <summary>
    /// The centre of mass in the ground frame: <see cref="WalkingParameters.CenterOfMassOffset"/> from the thorax
    /// origin, carried by the whole <paramref name="lean"/>.
    /// </summary>
    /// <remarks>
    /// The legs stay near their footprints rather than moving with the thorax, so this overstates how far the centre
    /// of mass shifts toward an edge, by under 1 cm (MAY-121 design, "Stability").
    /// </remarks>
    public static Xyz CenterOfMass(Transform lean, WalkingParameters parameters) =>
        (lean + Transform.FromXyz(parameters.CenterOfMassOffset)).Xyz;

    /// <summary>
    /// The smallest distance the centre of mass, at <paramref name="lean"/>, stays inside the support area of
    /// <paramref name="groundedFeet"/> while the body moves at <paramref name="twist"/> for
    /// <paramref name="duration"/>, checked every <paramref name="sampleInterval"/> and at the end: negative when it
    /// leaves the area.
    /// </summary>
    /// <param name="groundedFeet">The feet that hold the robot meanwhile, where they stand now, in the ground frame.</param>
    /// <param name="duration">How long they must hold it: a swing's duration.</param>
    /// <param name="twist">How fast the body moves meanwhile; the feet ride the ground at its inverse.</param>
    /// <param name="lean">The thorax's pose in the ground frame, held meanwhile.</param>
    /// <param name="parameters">Where the centre of mass is, from the thorax.</param>
    /// <param name="sampleInterval">How often the margin is checked.</param>
    public static Length MarginOverSwing(
        IReadOnlyCollection<Xyz> groundedFeet,
        TimeSpan duration,
        Twist twist,
        Transform lean,
        WalkingParameters parameters,
        TimeSpan sampleInterval)
    {
        var centreOfMass = CenterOfMass(lean, parameters);
        return Samples(duration, sampleInterval)
            .Select(t => SupportArea.Of(groundedFeet.Select(f => GroundMotion.Moved(f, twist, t)))
                .SignedDistance(centreOfMass))
            .Min();
    }

    // From now, every interval, through the end.
    static IEnumerable<TimeSpan> Samples(TimeSpan duration, TimeSpan interval)
    {
        for (var t = TimeSpan.Zero; t < duration; t += interval)
            yield return t;
        yield return duration;
    }
}
