using RobotDomain.Geometry;

namespace Mayday.Domain.Components;

public record Thorax
{
    public static Transform LeftFrontTransform   { get; } = new(new Xyz(0.085, 0.075, 0), Q.FromRpy(new Rpy(0, 0, 0.125)));
    public static Transform LeftCenterTransform  { get; } = new(new Xyz(0.000, 0.100, 0), Q.FromRpy(new Rpy(0, 0, 0.25)));
    public static Transform LeftBackTransform    { get; } = new(new Xyz(-0.085, 0.075, 0), Q.FromRpy(new Rpy(0, 0, 0.375)));
    public static Transform RightFrontTransform  { get; } = new(new Xyz(0.085, -0.075, 0), Q.FromRpy(new Rpy(0, 0, -0.125)));
    public static Transform RightCenterTransform { get; } = new(new Xyz(0.000, -0.100, 0), Q.FromRpy(new Rpy(0, 0, -0.25)));
    public static Transform RightBackTransform   { get; } = new(new Xyz(-0.085, -0.075, 0), Q.FromRpy(new Rpy(0, 0, -0.375)));

    public static Transform TransformFor(MaydayLegId legId)
    {
        if (legId == MaydayLegId.LeftFront) return LeftFrontTransform;
        if (legId == MaydayLegId.LeftCenter) return LeftCenterTransform;
        if (legId == MaydayLegId.LeftBack) return LeftBackTransform;
        if (legId == MaydayLegId.RightFront) return RightFrontTransform;
        if (legId == MaydayLegId.RightCenter) return RightCenterTransform;
        if (legId == MaydayLegId.RightBack) return RightBackTransform;
        
        throw new ArgumentOutOfRangeException(nameof(legId), legId, null);
    }

    public static Func<Xyz, Xyz> XyzViewedAs(MaydayLegId legId)
    {
        // The mount is inverted once: walking and the tests view a point from a leg for every one they check.
        var mount = TransformFor(legId);
        var toLeg = Q.Inverse(mount.Q);
        return xyz => toLeg.Rotate(xyz - mount.Xyz);
    }

    public Transform Origin => Transform.Zero;    
}

public static class ThoraxExtensions
{
    public static Xyz ViewedFrom(this Xyz xyz, MaydayLegId legId)
    {
        return Thorax.XyzViewedAs(legId)(xyz);
    }
}