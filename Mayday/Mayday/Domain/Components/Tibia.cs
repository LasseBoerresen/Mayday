using RobotDomain.Geometry;

namespace Mayday.Domain.Components;

public record Tibia
{
    public static Xyz TibiaMountTranslation => new(-0.017, 0.025, 0);
}
