using RobotDomain.Geometry;
using RobotDomain.Structures;

namespace Mayday.Domain;

/// <summary>
/// Read-only queries on Mayday's body: where its links are and what posture each leg is in. Positions, orientations
/// and transforms are seen from the thorax link. Querying moves nothing.
/// </summary>
public interface MaydayStructureView
{
    /// <summary>The current posture of every leg.</summary>
    MaydayStructureSet<MaydayLegPosture> GetPostures();

    /// <summary>The current posture of the leg <paramref name="legId"/>.</summary>
    MaydayLegPosture GetPostureOf(MaydayLegId legId);

    /// <summary>The position of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Xyz> GetPositionsOf(LinkName linkName);

    /// <summary>The position of the link <paramref name="linkName"/> on the leg <paramref name="legId"/>.</summary>
    Xyz GetPositionOf(LinkName linkName, MaydayLegId legId);

    /// <summary>The orientation of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Q> GetOrientationsOf(LinkName linkName);

    /// <summary>The full transform, position and orientation, of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Transform> GetTransformsOf(LinkName linkName);
}
