using System.Globalization;
using System.Runtime.CompilerServices;
using Mayday.Domain.Components;
using RobotDomain.Geometry;
using UnitsNet;

namespace Mayday.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Where each leg can put its foot, per leg in the leg's own frame, as the leg is fixed to the thorax:
/// <list type="bullet">
/// <item><b>Coverage</b>: the tip positions the leg's reach covers, clear of the body and of the other legs.</item>
/// <item><b>Hard region</b>: the coverage less its outermost layer of cells, where the reach covers every point; no
/// foot leaves it in normal operation.</item>
/// <item><b>Soft region</b>: the part of the hard region at least a margin from its edge, where feet stay while
/// walking steadily.</item>
/// </list>
/// Built once from a <see cref="LegReach"/>; every query is a grid read, never a posture lookup. Immutable.
/// </summary>
/// <remarks>
/// Ground points are seen from the leg through a lean, the thorax's pose in the ground frame, so a lean uses up a
/// foot's room exactly as walking does.
/// </remarks>
public sealed class LegRegions
{
    // Twice the posture map's 1/128 m cell, so every cell centre is a map cell centre. A grid as fine as the map
    // would make the build, already about 2 s, eight times slower.
    /// <summary>The side of one grid cell.</summary>
    public static readonly Length CellSize = Length.FromMeters(1.0 / 64.0);

    /// <summary>How far a foot is marched along its drift path between region checks.</summary>
    public static readonly Length TravelStep = Length.FromCentimeters(0.5);

    /// <summary>
    /// The travel reported when a foot does not drift, or does not leave its region within this distance, as
    /// along a small circle inside it: farther than any step.
    /// </summary>
    public static readonly Length TravelLimit = Length.FromCentimeters(50);

    // Coverage filter: the tip at least this far beyond the leg's mount along its outward direction, the leg frame's
    // x axis. Without it, every leg's coverage reaches far under the body (knowledge/findings/leg-step-room.md).
    static readonly Length LeastDistanceBeyondMount = Length.FromCentimeters(6);

    static readonly Dictionary<MaydayLegId, Transform> Mounts =
        MaydayLegId.AllLegIds.ToDictionary(l => l, Thorax.TransformFor);

    /// <summary>
    /// The version of <see cref="Survey"/>. Bump it whenever the survey of an unchanged posture map can change: its
    /// grid, conditions or probing here, or how <see cref="PostureMapLegReach"/> and the posture map it reads answer.
    /// Saved surveys of another version are then built anew.
    /// </summary>
    public const int BuildVersion = 1;

    /// <summary>
    /// Names everything a <see cref="Survey"/> depends on besides the posture map's contents: the
    /// <see cref="BuildVersion"/>, the grid and the coverage conditions. A survey saved under another key is not
    /// loaded.
    /// </summary>
    public static string BuildKey => string.Format(
        CultureInfo.InvariantCulture,
        "LegRegions v{0}; cell {1} m; {2}; beyond mount {3} m; lowest femur {4} rev",
        BuildVersion,
        CellSize.Meters,
        Grid.Box,
        LeastDistanceBeyondMount.Meters,
        LegReach.LowestSafeFemurAngle.Revolutions);

    // A lazy value per map, because the table may run its callback once per caller that asks at the same time: planners
    // started together, as tests running in parallel do, each built the regions, about 2 s of every core.
    static readonly ConditionalWeakTable<LegPostureByPositionMap, Lazy<LegRegions>> ByMap = new();

    readonly Dictionary<MaydayLegId, Grid> _grids;

    LegRegions(Dictionary<MaydayLegId, Grid> grids) => _grids = grids;

    /// <summary>
    /// The regions of <paramref name="reach"/>'s posture map, worked out on the first call for that map instance and
    /// shared after; callers that ask at the same time wait for one. The first call works them out from the survey
    /// <paramref name="repo"/> holds under <see cref="BuildKey"/>, without asking the map; when it holds none, it
    /// builds them and stores their survey in <paramref name="repo"/> under <see cref="BuildKey"/>. Later calls for
    /// the same map instance use neither their reach nor their repo.
    /// </summary>
    public static LegRegions For(PostureMapLegReach reach, LegRegionsRepo repo) =>
        ByMap.GetValue(reach.LeftLegMap, _ => new Lazy<LegRegions>(() => From(SavedOrNewSurvey(reach, repo)))).Value;

    static LegReachSurvey SavedOrNewSurvey(LegReach reach, LegRegionsRepo repo) =>
        repo.Load(BuildKey).IfNone(() =>
        {
            var survey = Survey(reach);
            repo.Store(BuildKey, survey);
            return survey;
        });

    /// <summary>
    /// Builds the regions of <paramref name="reach"/>. Per leg, a grid of cells <see cref="CellSize"/> on a side,
    /// centred on whole multiples of it in the leg's frame, over a box 50 cm across in x and y around the mount and
    /// from 20 cm below the mount to 5 cm above it. A cell is in the leg's coverage when:
    /// <list type="bullet">
    /// <item>its centre is at least 6 cm beyond the mount along the leg's outward direction;</item>
    /// <item><paramref name="reach"/> covers its points toward at least one neighbour, and where it covers the centre,
    /// does so with a femur at <see cref="LegReach.LowestSafeFemurAngle"/> or above in the posture from
    /// <see cref="MaydayLegPosture.Standing"/>;</item>
    /// <item>no other leg whose mount is nearer, seen from above in the thorax frame, passes the first two.</item>
    /// </list>
    /// A point is looked up at its nearest cell centre; a point outside the box is in no region. Asks
    /// <paramref name="reach"/> for a posture only where it covers.
    /// </summary>
    /// <remarks>
    /// A posture map covers a point when it holds the point's cell and, off the cell's centre, the neighbour cell
    /// nearest the point, so the reach is asked once per cell and neighbour, at a point inside the cell toward that
    /// neighbour.
    /// <see cref="InCoverage"/> then answers as the reach would at the point itself, to within one posture map cell
    /// at the edge of the reach where a grid cell spans more than one map cell; a hard cell is covered at every point
    /// toward every neighbour.
    /// </remarks>
    public static LegRegions Build(LegReach reach) => From(Survey(reach));

    /// <summary>
    /// The slow part of <see cref="Build"/>: per leg, the grid cells that pass the first two of its coverage
    /// conditions, each with the neighbours toward which <paramref name="reach"/> covers its points. Asks
    /// <paramref name="reach"/> for a posture only where it covers.
    /// </summary>
    public static LegReachSurvey Survey(LegReach reach) =>
        // Legs are independent until their shares are split, and probing the reach is most of the work.
        new(MaydayLegId.AllLegIds.AsParallel()
            .ToDictionary(l => l, IReadOnlyList<ReachedCell> (l) => Grid.Reached(l, reach).ReachedCells()));

    /// <summary>
    /// The regions <see cref="Build"/> gives for a reach whose <see cref="Survey"/> is <paramref name="survey"/>:
    /// splits the legs' shares and erodes the hard regions, without asking a reach anything.
    /// </summary>
    /// <exception cref="KeyNotFoundException">The survey lacks a leg.</exception>
    /// <exception cref="ArgumentException">A cell's centre is not the centre of a cell of the grid.</exception>
    public static LegRegions From(LegReachSurvey survey)
    {
        var reached = MaydayLegId.AllLegIds.ToDictionary(l => l, l => Grid.FromReachedCells(survey.Legs[l]));
        var grids = MaydayLegId.AllLegIds.ToDictionary(l => l, l => reached[l].SharedWith(l, reached).Eroded());

        return new LegRegions(grids);
    }

    /// <summary>
    /// Whether every leg's coverage, hard region and clearance, and so its soft region, are the same as in
    /// <paramref name="other"/>.
    /// </summary>
    public bool HasSameRegionsAs(LegRegions other) => MaydayLegId.AllLegIds.All(l => _grids[l].IsSameAs(other._grids[l]));

    /// <summary>
    /// Whether <paramref name="legFramePoint"/> is in the leg's coverage: at least 6 cm beyond the mount, its cell in
    /// coverage, and the reach covering it.
    /// </summary>
    public bool InCoverage(MaydayLegId legId, Xyz legFramePoint) => _grids[legId].InCoverage(legFramePoint);

    /// <summary>
    /// Whether <paramref name="legFramePoint"/> is in the leg's hard region: a coverage cell the reach covers at every
    /// point, whose six face neighbours are in coverage too.
    /// </summary>
    public bool InHard(MaydayLegId legId, Xyz legFramePoint) => _grids[legId].InHard(legFramePoint);

    /// <summary>
    /// How far <paramref name="legFramePoint"/>'s cell lies inside the leg's hard region: from its centre to the
    /// nearest edge of a cell outside the region. Zero outside the hard region.
    /// </summary>
    public Length Clearance(MaydayLegId legId, Xyz legFramePoint) => _grids[legId].Clearance(legFramePoint);

    /// <summary>
    /// How far the floor point under a grounded foot at <paramref name="groundPoint"/> can drift along its drift
    /// path, at <paramref name="twist"/> and the thorax at <paramref name="lean"/>, before it leaves the leg's soft
    /// region (<see cref="WalkingParameters.SoftRegionMargin"/>), to <see cref="TravelStep"/>. Zero when it is
    /// outside already; <see cref="TravelLimit"/> when it does not drift or does not leave.
    /// </summary>
    public Length RemainingTravel(
        MaydayLegId legId, Xyz groundPoint, Twist twist, Transform lean, WalkingParameters parameters) =>
        Travel(legId, groundPoint, twist, lean, p => _grids[legId].Clearance(p) >= parameters.SoftRegionMargin);

    /// <summary>As <see cref="RemainingTravel"/>, to the edge of the leg's hard region.</summary>
    public Length HardTravel(MaydayLegId legId, Xyz groundPoint, Twist twist, Transform lean) =>
        Travel(legId, groundPoint, twist, lean, _grids[legId].InHard);

    /// <summary>
    /// The longest step the leg has room for at <paramref name="footprint"/>: twice the smaller of its soft-region
    /// travel forward and backward along the drift path, at most <see cref="WalkingParameters.MaxStepLength"/>.
    /// </summary>
    public Length MaxStep(
        MaydayLegId legId, Xyz footprint, Twist twist, Transform lean, WalkingParameters parameters)
    {
        var forward = RemainingTravel(legId, footprint, twist, lean, parameters);
        var backward = RemainingTravel(legId, footprint, GroundMotion.Reversed(twist), lean, parameters);
        var room = 2 * (forward < backward ? forward : backward);

        return room < parameters.MaxStepLength ? room : parameters.MaxStepLength;
    }

    static Length Travel(MaydayLegId legId, Xyz groundPoint, Twist twist, Transform lean, Func<Xyz, bool> inside)
    {
        var inLegFrame = LegFrame.ViewOf(legId, lean);
        if (!inside(inLegFrame(groundPoint)))
            return Length.Zero;

        var steps = (int)(TravelLimit / TravelStep);
        var taken = GroundMotion.March(groundPoint, twist, TravelStep)
            .Take(steps)
            .TakeWhile(p => inside(inLegFrame(p)))
            .Count();

        // Fewer steps than marched means one left the region; none marched means the point does not drift.
        var marched = GroundMotion.DriftSpeed(groundPoint, twist) > Speed.Zero ? steps : 0;
        return taken < marched ? TravelStep * taken : TravelLimit;
    }

    // One leg's grid. Cell (i, j, k) is centred at (i, j, k) cell sizes in the leg's frame.
    sealed class Grid
    {
        const int MinXy = -16, MaxXy = 16, MinZ = -12, MaxZ = 3;
        const int SizeXy = MaxXy - MinXy + 1, SizeZ = MaxZ - MinZ + 1;

        const int AllNeighbours = (1 << 26) - 1;

        // Plain metres, kept inside this type: walking and the tests ask where every point they check lies.
        static readonly double CellMeters = CellSize.Meters;
        static readonly double LeastMetersBeyondMount = LeastDistanceBeyondMount.Meters;

        // The grid's box, as the build key names it.
        public static string Box => string.Create(
            CultureInfo.InvariantCulture, $"cells x and y {MinXy} to {MaxXy}, z {MinZ} to {MaxZ}");

        // Per cell, one bit per neighbour offset: whether the reach covers the cell's points toward that neighbour,
        // zero for a cell the filters reject. The cells in the leg's share; the hard region; each hard cell's
        // clearance.
        readonly int[] _reached;
        readonly bool[] _coverage;
        readonly bool[] _hard;
        readonly double[] _clearanceMeters;

        Grid(int[] reached, bool[] coverage, bool[] hard, double[] clearanceMeters) =>
            (_reached, _coverage, _hard, _clearanceMeters) = (reached, coverage, hard, clearanceMeters);

        // The 26 neighbour offsets, in the order the posture map tries them, which breaks ties between them. The
        // offset at index n is the opposite of the one at 25 - n.
        static readonly (int I, int J, int K)[] NeighbourOffsets =
        [
            .. from i in new[] { -1, 0, 1 }
               from j in new[] { -1, 0, 1 }
               from k in new[] { -1, 0, 1 }
               where (i, j, k) != (0, 0, 0)
               select (i, j, k),
        ];

        static IEnumerable<(int I, int J, int K)> Cells =>
            from i in Enumerable.Range(MinXy, SizeXy)
            from j in Enumerable.Range(MinXy, SizeXy)
            from k in Enumerable.Range(MinZ, SizeZ)
            select (i, j, k);

        static Xyz CentreOf((int I, int J, int K) c) =>
            new(c.I * CellSize.Meters, c.J * CellSize.Meters, c.K * CellSize.Meters);

        static bool InBox((int I, int J, int K) c) =>
            c.I is >= MinXy and <= MaxXy && c.J is >= MinXy and <= MaxXy && c.K is >= MinZ and <= MaxZ;

        static int IndexOf((int I, int J, int K) c) => ((c.I - MinXy) * SizeXy + (c.J - MinXy)) * SizeZ + (c.K - MinZ);

        static (int I, int J, int K) CellOf(Xyz point) =>
            (Nearest(point.X), Nearest(point.Y), Nearest(point.Z));

        // Round half up, as the posture map finds its cells on its own, finer grid.
        static int Nearest(Length coordinate) => (int)Math.Floor(coordinate.Meters / CellMeters + 0.5);

        // The index of the neighbour offset whose segment from the cell's centre passes nearest the point, as the
        // posture map picks the cell it blends with on its own, finer grid.
        static int NearestNeighbour(Xyz point, (int I, int J, int K) cell)
        {
            // A plain loop over plain numbers, for the same reason as CellMeters.
            var d = (X: point.X.Meters / CellMeters - cell.I, Y: point.Y.Meters / CellMeters - cell.J,
                Z: point.Z.Meters / CellMeters - cell.K);
            var nearest = 0;
            var nearestSquared = double.MaxValue;
            for (var n = 0; n < NeighbourOffsets.Length; n++)
            {
                var squared = SquaredDistanceToSegment(d, NeighbourOffsets[n]);
                if (squared >= nearestSquared)
                    continue;

                nearest = n;
                nearestSquared = squared;
            }

            return nearest;
        }

        // A point inside the cell whose nearest neighbour is the one at offset o.
        static Xyz TowardNeighbour((int I, int J, int K) cell, (int I, int J, int K) o) =>
            new(CellSize * (cell.I + 0.45 * o.I), CellSize * (cell.J + 0.45 * o.J), CellSize * (cell.K + 0.45 * o.K));

        // From d to the segment from the origin to o, in cells, squared.
        static double SquaredDistanceToSegment((double X, double Y, double Z) d, (int I, int J, int K) o)
        {
            var t = Math.Clamp((d.X * o.I + d.Y * o.J + d.Z * o.K) / (o.I * o.I + o.J * o.J + o.K * o.K), 0, 1);
            var (x, y, z) = (d.X - t * o.I, d.Y - t * o.J, d.Z - t * o.K);
            return x * x + y * y + z * z;
        }

        static (int I, int J, int K)[] FaceNeighbours((int I, int J, int K) c) =>
        [
            (c.I - 1, c.J, c.K), (c.I + 1, c.J, c.K), (c.I, c.J - 1, c.K),
            (c.I, c.J + 1, c.K), (c.I, c.J, c.K - 1), (c.I, c.J, c.K + 1),
        ];

        // The cells the leg reaches past the first two filters, before the overlap with other legs is split.
        public static Grid Reached(MaydayLegId legId, LegReach reach)
        {
            var toward = Toward(legId, reach);
            foreach (var cell in Cells.Where(c => toward[IndexOf(c)] != 0 && !PassesFilters(legId, reach, c)))
                toward[IndexOf(cell)] = 0;

            return new Grid(toward, [.. toward.Select(r => r != 0)], [], []);
        }

        // The reached cells, each with its neighbour bits.
        public List<ReachedCell> ReachedCells() =>
            [
                .. Cells.Where(c => _reached[IndexOf(c)] != 0)
                    .Select(c => new ReachedCell(CentreOf(c), _reached[IndexOf(c)])),
            ];

        // The grid Reached gave for these cells.
        public static Grid FromReachedCells(IEnumerable<ReachedCell> cells)
        {
            var toward = new int[SizeXy * SizeXy * SizeZ];
            foreach (var reachedCell in cells)
            {
                var cell = CellOf(reachedCell.Centre);
                if (!InBox(cell) || CentreOf(cell) != reachedCell.Centre)
                    throw new ArgumentException($"Not the centre of a cell of the grid: {reachedCell.Centre}.");

                toward[IndexOf(cell)] = reachedCell.TowardNeighbours;
            }

            return new Grid(toward, [.. toward.Select(r => r != 0)], [], []);
        }

        // Per cell, whether the reach covers its points toward each neighbour. Covering toward a neighbour needs both
        // cells, so one probe answers for the cell toward the neighbour and for the neighbour back toward the cell.
        static int[] Toward(MaydayLegId legId, LegReach reach)
        {
            var toward = new int[SizeXy * SizeXy * SizeZ];
            var lowestX = LeastDistanceBeyondMount - CellSize;
            var pairs =
                from cell in Cells.Where(c => CentreOf(c).X >= lowestX)
                from n in Enumerable.Range(0, NeighbourOffsets.Length / 2)
                let neighbour = (cell.I + NeighbourOffsets[n].I, cell.J + NeighbourOffsets[n].J, cell.K + NeighbourOffsets[n].K)
                where InBox(neighbour) && reach.Covers(legId, TowardNeighbour(cell, NeighbourOffsets[n]))
                select (cell, n, neighbour);
            foreach (var (cell, n, neighbour) in pairs)
            {
                toward[IndexOf(cell)] |= 1 << n;
                toward[IndexOf(neighbour)] |= 1 << (NeighbourOffsets.Length - 1 - n);
            }

            return toward;
        }

        // A cell the reach covers only in part, toward a neighbour, may have an uncovered centre: there the femur is not
        // looked up, as the lookup would fall back to Standing, whose femur passes anyway, and print a miss.
        static bool PassesFilters(MaydayLegId legId, LegReach reach, (int I, int J, int K) cell)
        {
            var centre = CentreOf(cell);
            return centre.X >= LeastDistanceBeyondMount
                && (!reach.Covers(legId, centre)
                    || reach.PostureFor(legId, centre, MaydayLegPosture.Standing).FemurAngle
                    >= LegReach.LowestSafeFemurAngle);
        }

        // These reached cells less those that another leg with a nearer mount reaches too.
        public Grid SharedWith(MaydayLegId legId, Dictionary<MaydayLegId, Grid> reached)
        {
            var shared = (bool[])_coverage.Clone();
            foreach (var cell in Cells.Where(c => _coverage[IndexOf(c)]))
            {
                var inThorax = (Mounts[legId] + Transform.FromXyz(CentreOf(cell))).Xyz;
                var distance = HorizontalDistance(inThorax, Mounts[legId].Xyz);
                shared[IndexOf(cell)] = !MaydayLegId.AllLegIds.Any(other =>
                    other != legId
                    && HorizontalDistance(inThorax, Mounts[other].Xyz) < distance
                    && reached[other].Reaches(inThorax.ViewedFrom(other)));
            }

            return new Grid(_reached, shared, [], []);
        }

        // This coverage with its hard region, the coverage less its outermost layer, and each hard cell's clearance.
        public Grid Eroded()
        {
            var hard = new bool[_coverage.Length];
            foreach (var cell in Cells)
                hard[IndexOf(cell)] = _coverage[IndexOf(cell)]
                    && _reached[IndexOf(cell)] == AllNeighbours
                    && FaceNeighbours(cell).All(n => IsSet(_coverage, n));

            // The nearest cell outside the hard region always touches a hard cell by a face: from any other outside
            // cell, a step toward the hard cell is nearer and so would be outside too.
            var hardCells = Cells.Where(c => hard[IndexOf(c)]).ToList();
            var edge = hardCells.SelectMany(FaceNeighbours).Where(n => !IsSet(hard, n)).Distinct().ToList();
            // Compared as squared distances in whole cells, and only the nearest turned into meters: a hard cell has
            // hundreds of edge cells, and this loop is most of the work of working regions out of a survey.
            var clearance = new double[_coverage.Length];
            foreach (var cell in hardCells)
                clearance[IndexOf(cell)] =
                    CellMeters * Math.Sqrt(edge.Min(e => SquaredCentreDistanceInCells(cell, e))) - CellMeters / 2;

            return new Grid(_reached, _coverage, hard, clearance);
        }

        public bool IsSameAs(Grid other) =>
            _reached.SequenceEqual(other._reached)
            && _coverage.SequenceEqual(other._coverage)
            && _hard.SequenceEqual(other._hard)
            && _clearanceMeters.SequenceEqual(other._clearanceMeters);

        bool Reaches(Xyz point)
        {
            var cell = CellOf(point);
            return InBox(cell) && _reached[IndexOf(cell)] != 0;
        }

        public bool InCoverage(Xyz point)
        {
            var cell = CellOf(point);
            return point.X.Meters >= LeastMetersBeyondMount
                && IsSet(_coverage, cell)
                && (_reached[IndexOf(cell)] & 1 << NearestNeighbour(point, cell)) != 0;
        }

        public bool InHard(Xyz point) => IsSet(_hard, CellOf(point));

        public Length Clearance(Xyz point)
        {
            var cell = CellOf(point);
            return Length.FromMeters(InBox(cell) ? _clearanceMeters[IndexOf(cell)] : 0);
        }

        static bool IsSet(bool[] cells, (int I, int J, int K) cell) => InBox(cell) && cells[IndexOf(cell)];

        static int SquaredCentreDistanceInCells((int I, int J, int K) a, (int I, int J, int K) b) =>
            (a.I - b.I) * (a.I - b.I) + (a.J - b.J) * (a.J - b.J) + (a.K - b.K) * (a.K - b.K);

        static double HorizontalDistance(Xyz a, Xyz b) =>
            Math.Sqrt(Math.Pow((a.X - b.X).Meters, 2) + Math.Pow((a.Y - b.Y).Meters, 2));
    }
}
