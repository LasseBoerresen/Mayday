using System.Numerics;
using Generic;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using static Generic.UnitsNetExtensions;
using Length = UnitsNet.Length;

namespace Mayday.Domain;

/// <summary>
/// Maps any 3d tip position to a set of leg postures
/// </summary>
public record LegPostureByPositionMapDictImpl : LegPostureByPositionMap
{
    public LegPostureByPositionMapDictImpl(IReadOnlyDictionary<Xyz, List<MaydayLegPosture>> Map)
    {
        this.Map = Map;
    }

    public class EmptyMapException : Exception;

    // TODO handle that loaded map could be different cellSize, which would mess everything up
    /// <summary>The side of a cell: cells are centred on its multiples, and the map holds postures per cell.</summary>
    public static readonly Length CellSize = Length.FromMeters(1.0 / 128.0); // binary number for 100% float accuracy

    public IReadOnlyDictionary<Xyz, List<MaydayLegPosture>> Map 
    { 
        get;
        init
        {
            if (value.Count == 0)
                throw new EmptyMapException();
                
            field = value;
            _posturesByCell = PosturesByCell(value);
        }
    }

    // The map by cell, for the lookups: finding an Xyz in Map hashes and compares its lengths with their units, many
    // times slower than whole numbers.
    readonly Dictionary<Cell, List<MaydayLegPosture>> _posturesByCell = [];

    // A key that is no cell centre is left out, as no lookup asks for it.
    static Dictionary<Cell, List<MaydayLegPosture>> PosturesByCell(
        IReadOnlyDictionary<Xyz, List<MaydayLegPosture>> map) =>
        map.Where(kvp => CellOf(kvp.Key).Centre == kvp.Key).ToDictionary(kvp => CellOf(kvp.Key), kvp => kvp.Value);

    /// <summary>Whether <paramref name="other"/> holds the same <see cref="Map"/>, which is all a map consists of.</summary>
    public virtual bool Equals(LegPostureByPositionMapDictImpl? other) =>
        other is not null && EqualityContract == other.EqualityContract && Equals(Map, other.Map);

    /// <inheritdoc />
    public override int GetHashCode() => Map.GetHashCode();

    /// <summary>
    /// A map with a single mapping, from the origin to <see cref="MaydayLegPosture.Neutral"/>, for legs that
    /// never need real posture lookups, such as echo legs. Any other tip position falls back to the current posture.
    /// </summary>
    /// <remarks>An empty map is rejected with <see cref="EmptyMapException"/>, so it cannot stand in here.</remarks>
    public static LegPostureByPositionMap CreateNeutral() =>
        new LegPostureByPositionMapDictImpl(
            new Dictionary<Xyz, List<MaydayLegPosture>> { [Xyz.Zero] = [MaydayLegPosture.Neutral] });

    /// <Inheritdoc />
    public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture)
    {   
        // Find corresponding cell position for tipPosition and closes neighbour
        // and interpolate between them.
        
        var cell = CellOf(tipPosition);
        var neighbour = NearestNeighbourOf(cell, tipPosition);
        var fractionOfProgressBetweenCells = tipPosition.GetFractionOfProgressBetween(cell.Centre, neighbour.Centre);

        var posture = GetClosestFor(cell, currentPosture);

        // On the cell's centre the neighbour gets no weight, so it is not looked up: the neighbour is then only the
        // first of 26 equally near, and need not be mapped.
        if (IsOnCellCentre(fractionOfProgressBetweenCells))
            return posture;

        var postureNeighbor = GetClosestFor(neighbour, currentPosture);
        var postureInterpolated = MaydayLegPosture.InterpolateBetween(posture, postureNeighbor, fractionOfProgressBetweenCells);

        return postureInterpolated;
    }

    /// <Inheritdoc />
    public bool Covers(Xyz tipPosition)
    {
        // The cells GetFor looks up: the tip's cell, and the neighbour it blends with unless the tip is on the centre.
        var cell = CellOf(tipPosition);
        if (!_posturesByCell.ContainsKey(cell))
            return false;

        var neighbour = NearestNeighbourOf(cell, tipPosition);
        return _posturesByCell.ContainsKey(neighbour)
            || IsOnCellCentre(tipPosition.GetFractionOfProgressBetween(cell.Centre, neighbour.Centre));
    }

    // The neighbour's weight is zero only on the cell's centre: anywhere else the nearest neighbour lies ahead of the
    // tip along its segment.
    static bool IsOnCellCentre(Ratio fractionOfProgressBetweenCells) =>
        fractionOfProgressBetweenCells.DecimalFractions == 0.0;

    MaydayLegPosture GetClosestFor(Cell cell, MaydayLegPosture posture)
    {
        // TODO return Result<MaydayLegPosture, NoPostureError> if not found
        //  and force caller to handle that not all input xyz are reachable.  
        if (!_posturesByCell.TryGetValue(cell, out var possiblePostures))
        {
            // TODO write what the cellPosition the current posture has, to figure out how far off the goal is. 
            Console.WriteLine($"No leg posture for cell position {cell.Centre}, using current");
            return posture;
            // throw new InvalidOperationException($"No leg posture for cell position {cellPosition}");
        }
            
        return possiblePostures
            .OrderBy(p => p.DistanceTo(posture))
            .FirstOption()
            .IfNone(() => throw new NotSupportedException($"All 'some' cell position sets should be non-empty."));
        
        // return Map[cellPosition]
        //     .OrderBy(p => p.DistanceTo(posture))
        //     .First();
    }

    // TODO Why would a leg have more than two possible postures? It is
    //  basically only knee direction thaT matters... Find the two best postures, 
    //  which lies closest to the cell center, and throw away others. Maybe it
    //  is even a pair, with optional values, not a list of postures.  
    /// <summary>
    /// Builds a new map for a left leg from an echo leg, stepping each joint through its range by
    /// <paramref name="angleStep"/>: every reachable cell holds, for each distinct way the leg reaches it, the posture
    /// that puts the tip nearest the cell's centre. <see cref="BuildAngleStep"/> builds the robot's map.
    /// </summary>
    public static LegPostureByPositionMapDictImpl BuildNew(Angle angleStep)
    {
        var leg = CreateEchoLeg();
        var samples = new Dictionary<Xyz, List<(MaydayLegPosture Posture, Length FromCentre)>>();

        MaydayLeg.ApplyForJointAngleRanges(AppendPosture, angleStep);

        return new LegPostureByPositionMapDictImpl(
            samples.ToDictionary(kvp => kvp.Key, kvp => DistinctPosturesNearestCentre(kvp.Value)));

        void AppendPosture(MaydayLegPosture posture)
        {
            leg.SetPosture(Timed<MaydayLegPosture>.Passed(posture));

            var position = leg.GetTipPosition();
            var cellPosition = CellOf(position).Centre;

            samples.AppendElement(key: cellPosition, element: (posture, (position - cellPosition).Length));
        }
    }

    // At this step a joint turn moves a tip at full reach about 0.33 cm, under half a 0.78 cm cell, so no cell is
    // missed. The cell count saturates here: 1/512 rev adds 0.2% more cells. At 1/64 rev, a turn moved the tip about
    // 2 cm, more than the 1.56 cm cells the map then had, and the map had holes.
    /// <summary>The joint step the robot's map is built with: fine enough that the map has no holes.</summary>
    public static readonly Angle BuildAngleStep = Angle.FromRevolutions(1.0 / 384);

    // Postures in a cell closer than this in every joint are the same way of reaching it. The two ways a leg reaches
    // a point (femur up or down) differ by far more.
    static readonly Angle SameReachSpacing = Angle.FromRevolutions(0.05);

    // Per cell, greedily from the posture nearest the centre: keep a posture unless a kept one reaches the cell the
    // same way. This keeps the map about the size it was, and puts each kept posture's tip nearer its cell centre.
    static List<MaydayLegPosture> DistinctPosturesNearestCentre(
        List<(MaydayLegPosture Posture, Length FromCentre)> samples)
    {
        var kept = new List<MaydayLegPosture>();
        foreach (var (posture, _) in samples.OrderBy(s => s.FromCentre))
            if (!kept.Any(k => ReachesTheSameWay(k, posture)))
                kept.Add(posture);

        return kept;
    }

    static bool ReachesTheSameWay(MaydayLegPosture a, MaydayLegPosture b) =>
        Abs(a.CoxaAngle - b.CoxaAngle) < SameReachSpacing
        && Abs(a.FemurAngle - b.FemurAngle) < SameReachSpacing
        && Abs(a.TibiaAngle - b.TibiaAngle) < SameReachSpacing;

    static Angle Abs(Angle angle) => angle < Angle.Zero ? -angle : angle;

    static MaydayLeg CreateEchoLeg()
    {
        MaydayLegFactory legFactory = new(new EchoJointFactory(), new EmptyPostureByPositionMapping());
       
        var leg = legFactory.CreateLeg(MaydayLegId.LeftBack);
        return leg;
    }

    static void EnsureCellDensity(Dictionary<Xyz, List<MaydayLegPosture>> map)
    {
        var minimumPosturesPerCell = 1;
        
        if (map.Any(kvp => kvp.Value.Count < minimumPosturesPerCell))
            throw new Exception($"Not enough postures for each cell, min: {minimumPosturesPerCell}.");
    }

    // One cell of the map, by its centre in whole cell sizes.
    readonly record struct Cell(int I, int J, int K)
    {
        public Xyz Centre => new(I * CellSizeMeters, J * CellSizeMeters, K * CellSizeMeters);

        // Exact in float: a cell size is a power of two, and a leg reaches far fewer than 2^24 of them.
        public Vector3 CentreMeters =>
            new((float)(I * CellSizeMeters), (float)(J * CellSizeMeters), (float)(K * CellSizeMeters));
    }

    // Plain numbers instead of UnitsNet types from here on: this runs for all 26 neighbours in every lookup, and the
    // leg regions' build makes about a million lookups.
    static readonly double CellSizeMeters = CellSize.Meters;

    static readonly (int I, int J, int K)[] NeighbourOffsets =
    [
        .. from i in new[] { -1, 0, 1 }
           from j in new[] { -1, 0, 1 }
           from k in new[] { -1, 0, 1 }
           where (i, j, k) != (0, 0, 0)
           select (i, j, k),
    ];

    /// <summary>
    /// Find the single closest neighbouring cell: the one whose segment from the tip's cell centre passes nearest the
    /// tip, the first in offset order on a tie.
    /// </summary>
    static Cell NearestNeighbourOf(Cell cell, Xyz tipPosition)
    {
        var tip = tipPosition.AsVector3Meters();
        var centre = cell.CentreMeters;
        var nearest = cell;
        var nearestDistance = float.MaxValue;

        foreach (var (i, j, k) in NeighbourOffsets)
        {
            var neighbour = new Cell(cell.I + i, cell.J + j, cell.K + k);
            var distance = DistanceToSegment(tip, centre, neighbour.CentreMeters);
            if (distance >= nearestDistance)
                continue;

            nearest = neighbour;
            nearestDistance = distance;
        }

        return nearest;
    }

    static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        var direction = b - a;
        var fraction = Math.Clamp(Vector3.Dot(point - a, direction) / direction.LengthSquared(), 0f, 1f);
        return Vector3.Distance(point, a + fraction * direction);
    }

    static Cell CellOf(Xyz position) =>
        new(NearestCentre(position.X), NearestCentre(position.Y), NearestCentre(position.Z));

    // Round half up, so a coordinate halfway between two cells belongs to the upper one.
    static int NearestCentre(Length coordinate) => (int)Math.Floor(coordinate.Meters / CellSizeMeters + 0.5);

    class EmptyPostureByPositionMapping : LegPostureByPositionMap
    {
        public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture)
        {
            throw new NotSupportedException($"{nameof(EmptyPostureByPositionMapping)} cannot do mappings.");
        }

        public bool Covers(Xyz tipPosition)
        {
            throw new NotSupportedException($"{nameof(EmptyPostureByPositionMapping)} cannot do mappings.");
        }
    }
}
