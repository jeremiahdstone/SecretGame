using System;
using System.Collections.Generic;
using Cell = System.ValueTuple<int, int>;

public enum LevelPreset { Riverbend = 0, DenseForest = 1, Islands = 2 }
public enum LevelSize { Small, Medium, Large }
public enum RiverDirection { Random, NorthSouth, EastWest }

[Serializable]
public sealed class RiverSettings
{
    public RiverDirection direction;
    [UnityEngine.Range(1, 4)] public int riverRadius = 2;
    [UnityEngine.Range(0, 4)] public int meander = 3;
    [UnityEngine.Range(0, 6)] public int ponds = 3;
    [UnityEngine.Range(2, 5)] public float trailWidth = 3.5f;
    [UnityEngine.Range(0, 6), UnityEngine.Tooltip("Roaming path patrols on Small maps; Medium adds one and Large adds two.")]
    public int crossingPatrols = 3;
    [UnityEngine.Range(2, 4)] public int crossings = 2;
    [UnityEngine.Range(0, 1)] public float flankTrailChance = .5f;
    [UnityEngine.Range(1, 4)] public int mailboxes = 2;
    [UnityEngine.Range(1, 4)] public int manholes = 2;
    [UnityEngine.Range(0, 1)] public float propDensity = .54f;
    [UnityEngine.Range(0, 1)] public float largeFrogChance = 0.25f;
    [UnityEngine.Range(0, 1), UnityEngine.Tooltip("Chance for the high-tier frog zone to be Legendary instead of Rare.")]
    public float legendaryZoneChance = .25f;
    [UnityEngine.Range(0, 2)] public int extraPatrolsPerHabitat = 1;
    [UnityEngine.Range(0, 5)] public int pathFenceRunsPerHabitat = 3;
    [UnityEngine.Range(4, 12)] public int pathFenceSpacing = 7;
    [UnityEngine.Tooltip("Available habitat tiers. Include Legendary to enable the legendary-zone roll. Size determines the number of habitats.")]
    public FrogRarity[] habitats = { FrogRarity.Common, FrogRarity.Common, FrogRarity.Common, FrogRarity.Uncommon, FrogRarity.Rare, FrogRarity.Legendary };
}

// Plan all terrain types in local cells; the scene builder applies the final orientation.
internal sealed class RiverLevelPlan
{
    internal readonly int HalfWidth, HalfLength;
    internal readonly bool Transpose;
    internal readonly Cell Spawn;
    internal readonly HashSet<Cell> Water = new(), Deck = new(), Paths = new(), Hedges = new(), Fences = new();
    internal readonly HashSet<Cell> VerticalDeck = new(), Meadows = new(), IslandLand = new();
    internal readonly List<Cell> IslandCenters = new();
    internal readonly List<Cell> Mailboxes = new(), Manholes = new(), Props = new();
    internal readonly List<(Cell center, FrogRarity rarity, Cell size)> Habitats = new();
    internal readonly List<Cell[]> Patrols = new();
    internal readonly List<(Cell position, Cell facing)> Sentries = new();
    internal readonly List<Cell> CoverPockets = new();
    internal readonly List<Cell[]> PathFenceRuns = new();
    internal readonly List<Cell> Checkpoints = new();

    private readonly HashSet<Cell> reserved = new();
    private readonly Random random;
    private readonly RiverSettings settings;
    private readonly double phase, ripple;
    private readonly LevelPreset preset;
    private readonly int siteColumn;
    private readonly int roamingPatrolLimit;
    private readonly HashSet<Cell> gardens = new();
    private readonly HashSet<Cell> patrolStarts = new();

    internal RiverLevelPlan(RiverSettings settings, int seed, LevelSize size, LevelPreset preset = LevelPreset.Riverbend)
    {
        this.settings = settings;
        this.preset = preset;
        roamingPatrolLimit = settings.crossingPatrols > 0 ? settings.crossingPatrols + (int)size : 0;
        random = new Random(seed);
        phase = random.NextDouble() * 2 * Math.PI;
        ripple = random.NextDouble() * 2 * Math.PI;
        Transpose = settings.direction == RiverDirection.EastWest ||
            settings.direction == RiverDirection.Random && random.Next(2) == 0;
        // Presets share bounds and population. Only terrain and routing change between them.
        HalfWidth = HalfLength = size switch { LevelSize.Small => 25, LevelSize.Large => 31, _ => 28 };
        siteColumn = size switch { LevelSize.Small => 14, LevelSize.Large => 16, _ => 15 };
        if (preset == LevelPreset.Islands) siteColumn -= 2;
        int spacing = size == LevelSize.Large ? 18 : 16;
        var tiers = new List<FrogRarity>();
        int count = 3 + (int)size;
        int commonCount = size == LevelSize.Small ? 2 : count - 2;
        for (int i = 0; i < commonCount; i++) tiers.Add(FrogRarity.Common);
        if (size != LevelSize.Small) tiers.Add(FrogRarity.Uncommon);
        var highest = FrogRarity.Rare;
        if (settings.habitats != null)
            foreach (var tier in settings.habitats) if (tier > highest) highest = tier;
        // A separate roll keeps ordinary generation rolls stable when this chance is tuned.
        if (highest == FrogRarity.Legendary &&
            new Random(seed ^ 0x1e6e7d).NextDouble() >= settings.legendaryZoneChance)
            highest = FrogRarity.Rare;
        tiers.Add(highest);
        var sites = new List<Cell>();
        foreach (int side in new[] { -1, 1 })
            if (size == LevelSize.Small)
            {
                sites.Add((side * siteColumn, -12));
                sites.Add((side * siteColumn, 12));
            }
            else
                for (int row = -1; row <= 1; row++) sites.Add((side * siteColumn, row * spacing));
        if (preset == LevelPreset.DenseForest)
        {
            sites.Clear();
            if (size == LevelSize.Small)
            {
                double angleOffset = random.NextDouble() * .5;
                for (int i = 0; i < 4; i++)
                {
                    double angle = angleOffset + i * Math.PI / 2;
                    sites.Add(((int)Math.Round(Math.Cos(angle) * 15), (int)Math.Round(Math.Sin(angle) * 15)));
                }
            }
            else
                foreach (int side in new[] { -1, 1 })
                {
                    int row = size == LevelSize.Large ? 20 : 17;
                    int column = size == LevelSize.Large ? 12 : 10;
                    sites.Add((side * column + random.Next(-1, 2), -row));
                    sites.Add((side * (HalfWidth - 10), 0));
                    sites.Add((side * column + random.Next(-1, 2), row));
                }
        }
        if (preset == LevelPreset.Islands)
            for (int i = 0; i < sites.Count; i++)
            {
                var p = sites[i];
                int column = Math.Max(12, Math.Min(HalfWidth - 11, Math.Abs(p.Item1) + random.Next(-2, 3)));
                sites[i] = (Math.Sign(p.Item1) * column, p.Item2);
            }
        Shuffle(sites);
        // Keep the largest structure away from the map's outer rows on compact maps.
        if (size != LevelSize.Small && highest == FrogRarity.Legendary)
        {
            int middle = 1;
            for (int i = 2; i < sites.Count; i++)
                if (Math.Max(Math.Abs(sites[i].Item1), Math.Abs(sites[i].Item2)) <
                    Math.Max(Math.Abs(sites[middle].Item1), Math.Abs(sites[middle].Item2))) middle = i;
            (sites[count], sites[middle]) = (sites[middle], sites[count]);
            if (preset == LevelPreset.Islands)
            {
                var legendarySite = sites[count];
                sites[count] = (Math.Sign(legendarySite.Item1) * Math.Max(13, Math.Abs(legendarySite.Item1)), legendarySite.Item2);
            }
        }
        Spawn = sites[0];
        var radii = new Dictionary<Cell, int> { [Spawn] = 3 };
        for (int i = 0; i < count; i++) radii[sites[i + 1]] = HabitatRadius(tiers[i]);
        foreach (var site in sites) if (!radii.ContainsKey(site)) radii[site] = 3;
        if (preset == LevelPreset.Islands) BuildIslands(sites, radii);
        if (preset == LevelPreset.Riverbend)
        {
            var crossings = new List<int>();
            int crossingCount = Math.Max(2, settings.crossings);
            for (int i = 0; i < crossingCount; i++)
                crossings.Add(-HalfLength / 2 + HalfLength * i / (crossingCount - 1));
            River(crossings);
        }
        Clearing(Spawn);
        if (sites.Count > count + 1) Clearing(sites[count + 1]);
        var patterns = new List<int> { 0, 1 };
        Shuffle(patterns);
        var habitatSizes = new List<Cell> { (2, 4), (3, 3), (3, 4), (4, 4) };
        Shuffle(habitatSizes);
        for (int i = 0; i < count; i++)
        {
            Cell dimensions = habitatSizes[i % habitatSizes.Count];
            if (tiers[i] >= FrogRarity.Rare && dimensions.Item1 * dimensions.Item2 < 9) dimensions = (3, 4);
            Garden(sites[i + 1], tiers[i], patterns[i % patterns.Count], dimensions);
        }
        if (preset == LevelPreset.Islands) ConnectIslands();
        ConnectClearings(sites);
        Paths.ExceptWith(Hedges);
        Paths.ExceptWith(Fences);
        var pathAnchors = new HashSet<Cell>();
        foreach (var point in Checkpoints) if (Paths.Contains(point)) pathAnchors.Add(point);
        foreach (var (x, y) in Deck)
            foreach (var (dx, dy) in Directions)
                if (Paths.Contains((x + dx, y + dy))) pathAnchors.Add((x + dx, y + dy));
        NarrowPaths(Paths, pathAnchors);
        PlaceServices();
        if (preset == LevelPreset.Riverbend) Ponds();
        PathsideFences(seed);
        Forest();
    }

    private readonly List<List<Cell>> islandSites = new();
    private int splitSide, splitY;

    private void BuildIslands(List<Cell> sites, Dictionary<Cell, int> radii)
    {
        bool three = random.Next(2) == 0;
        splitSide = random.Next(2) == 0 ? -1 : 1;
        var sorted = new List<Cell>(sites.FindAll(p => Math.Sign(p.Item1) == splitSide));
        sorted.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        int splitIndex = three ? sorted.Count - 1 : 1;
        int lower = int.MinValue;
        for (int i = 0; i < splitIndex; i++)
            lower = Math.Max(lower, sorted[i].Item2 + radii[sorted[i]] + 1);
        int upper = sorted[splitIndex].Item2 - radii[sorted[splitIndex]] - 1;
        splitY = (lower + upper) / 2;
        if (upper - lower < 2) three = false;
        islandSites.Add(new List<Cell>());
        islandSites.Add(new List<Cell>());
        if (three) islandSites.Add(new List<Cell>());
        int Region(Cell p)
        {
            if (Math.Sign(p.Item1) != splitSide) return 0;
            if (three) return p.Item2 > splitY ? 2 : 1;
            return p.Item2 > splitY ? 1 : 0;
        }
        foreach (var site in sites) islandSites[Region(site)].Add(site);
        for (int island = 0; island < islandSites.Count; island++)
        {
            var group = islandSites[island];
            group.Sort((a, b) => a.Item2.CompareTo(b.Item2));
            int cx = 0, cy = 0;
            foreach (var p in group) { cx += p.Item1; cy += p.Item2; }
            IslandCenters.Add((cx / group.Count, cy / group.Count));
            double noiseX = phase * 101 + island * 37.7;
            double noiseY = ripple * 101 - island * 53.1;
            double stretch = .85 + random.NextDouble() * .3;
            var joins = new List<(Cell a, Cell b)>();
            var joined = new HashSet<int> { 0 };
            while (joined.Count < group.Count)
            {
                double best = double.MaxValue;
                int from = 0, to = 0;
                foreach (int a in joined)
                    for (int b = 0; b < group.Count; b++)
                    {
                        if (joined.Contains(b)) continue;
                        double dx = group[a].Item1 - group[b].Item1, dy = group[a].Item2 - group[b].Item2;
                        if (dx * dx + dy * dy < best) { best = dx * dx + dy * dy; from = a; to = b; }
                    }
                joins.Add((group[from], group[to]));
                joined.Add(to);
            }
            for (int x = -HalfWidth + 2; x <= HalfWidth - 2; x++)
                for (int y = -HalfLength + 2; y <= HalfLength - 2; y++)
                {
                    // Water channels separate broad, overlapping lobes into two or three bodies.
                    int channel = Math.Max(-1, Math.Min(1, (int)Math.Round(Perlin(noiseX + y * .055, noiseY) * 2)));
                    if (((three || y >= splitY) && Math.Abs(x - channel) <= 1) || Region((x, y)) != island) continue;
                    if (Math.Sign(x) == splitSide && y == splitY) continue;
                    double elevation = double.NegativeInfinity;
                    bool protectedGround = false;
                    double warpX = Perlin(noiseX + x * .065, noiseY + y * .065) * 3;
                    double warpY = Perlin(noiseY + x * .065, noiseX + y * .065) * 3;
                    for (int i = 0; i < group.Count; i++)
                    {
                        var p = group[i];
                        double dx = x + warpX - p.Item1, dy = y + warpY - p.Item2;
                        double radius = radii[p] + 6;
                        double rx = radius * stretch, ry = radius / stretch;
                        elevation = Math.Max(elevation, 1 - Math.Sqrt(dx * dx / (rx * rx) + dy * dy / (ry * ry)));
                        // Preserve room for the camp after evaluating the coastline's elevation.
                        double dryRadius = radii[p] + 5;
                        double dryX = x - p.Item1, dryY = y - p.Item2;
                        if (dryX * dryX + dryY * dryY <= dryRadius * dryRadius) protectedGround = true;
                    }
                    foreach (var (a, b) in joins)
                    {
                        double dx = b.Item1 - a.Item1, dy = b.Item2 - a.Item2;
                        double t = Math.Max(0, Math.Min(1, ((x + warpX - a.Item1) * dx + (y + warpY - a.Item2) * dy) / (dx * dx + dy * dy)));
                        double distanceX = x + warpX - a.Item1 - t * dx, distanceY = y + warpY - a.Item2 - t * dy;
                        elevation = Math.Max(elevation, 1 - Math.Sqrt(distanceX * distanceX + distanceY * distanceY) / 9);
                    }
                    elevation += Perlin(noiseX + x * .055, noiseY + y * .055) * .65
                        + Perlin(noiseX + x * .12, noiseY + y * .12) * .22;
                    // A falloff to deep water keeps the low-frequency noise in large island bodies.
                    double edge = Math.Min(HalfWidth - Math.Abs(x), HalfLength - Math.Abs(y));
                    elevation -= Math.Max(0, (4 - edge) * .32);
                    if (elevation > 0 || protectedGround)
                    { IslandLand.Add((x, y)); islandRegions[(x, y)] = island; }
                }
        }
        // Keep only the connected bodies containing the clearing centers.
        var connected = new HashSet<Cell>(sites);
        var queue = new Queue<Cell>(sites);
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            foreach (var (dx, dy) in Directions)
            {
                Cell next = (p.Item1 + dx, p.Item2 + dy);
                if (IslandLand.Contains(next) && connected.Add(next)) queue.Enqueue(next);
            }
        }
        IslandLand.IntersectWith(connected);
        for (int x = -HalfWidth; x <= HalfWidth; x++)
            for (int y = -HalfLength; y <= HalfLength; y++)
                if (!IslandLand.Contains((x, y))) Water.Add((x, y));
    }

    // Seeded offsets sample a continuous gradient-noise elevation field, independent of Unity's RNG.
    private static double Perlin(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy;
        double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
        double Gradient(int gx, int gy, double dx, double dy)
        {
            uint hash = unchecked((uint)gx * 0x8da6b343u ^ (uint)gy * 0xd8163841u);
            hash ^= hash >> 13;
            hash *= 0x85ebca6bu;
            return (hash & 7) switch
            {
                0 => dx, 1 => -dx, 2 => dy, 3 => -dy,
                4 => (dx + dy) * .7071, 5 => (dx - dy) * .7071,
                6 => (-dx + dy) * .7071, _ => (-dx - dy) * .7071
            };
        }
        double u = Fade(fx), v = Fade(fy);
        double a = Gradient(ix, iy, fx, fy), b = Gradient(ix + 1, iy, fx - 1, fy);
        double c = Gradient(ix, iy + 1, fx, fy - 1), d = Gradient(ix + 1, iy + 1, fx - 1, fy - 1);
        return ((a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v) * 1.4142;
    }

    private readonly Dictionary<Cell, int> islandRegions = new();

    private void ConnectIslands()
    {
        bool Clear(Cell p) => !Water.Contains(p) && !Hedges.Contains(p) && !Fences.Contains(p);
        bool Bridge(int from, int to)
        {
            int shortest = int.MaxValue;
            Cell start = default, finish = default, heading = default;
            foreach (var pair in islandRegions)
            {
                if (pair.Value != from || !Clear(pair.Key)) continue;
                var p = pair.Key;
                foreach (var (dx, dy) in Directions)
                {
                    Cell behind = (p.Item1 - dx, p.Item2 - dy);
                    if (!Clear(behind) || !Water.Contains((p.Item1 + dx, p.Item2 + dy))) continue;
                    for (int step = 1; step < shortest && step < HalfWidth * 2; step++)
                    {
                        Cell end = (p.Item1 + dx * step, p.Item2 + dy * step);
                        if (Math.Abs(end.Item1) >= HalfWidth - 2 || Math.Abs(end.Item2) >= HalfLength - 2) break;
                        if (Water.Contains(end)) continue;
                        if (islandRegions.TryGetValue(end, out int region) && region == to && Clear(end) &&
                            Clear((end.Item1 + dx, end.Item2 + dy)))
                        {
                            // All three landing cells must be free of maze walls and old bridges.
                            bool safe = true;
                            foreach (var landing in new[] { p, end, behind, (end.Item1 + dx, end.Item2 + dy) })
                                for (int offset = -1; offset <= 1; offset++)
                                {
                                    Cell cell = (landing.Item1 - dy * offset, landing.Item2 + dx * offset);
                                    if (!Clear(cell) || Deck.Contains(cell)) safe = false;
                                }
                            if (safe) { shortest = step; start = p; finish = end; heading = (dx, dy); }
                        }
                        break;
                    }
                }
            }
            if (shortest == int.MaxValue) return false;
            for (int step = 0; step <= shortest; step++)
                for (int offset = -1; offset <= 1; offset++)
                {
                    Cell cell = (start.Item1 + heading.Item1 * step - heading.Item2 * offset,
                        start.Item2 + heading.Item2 * step + heading.Item1 * offset);
                    Deck.Add(cell);
                    if (heading.Item2 != 0) VerticalDeck.Add(cell);
                    Reserve(cell, 1);
                }
            Checkpoints.Add(start); Checkpoints.Add(finish);
            return true;
        }
        for (int island = 1; island < islandSites.Count; island++)
            if (!Bridge(0, island) && !Bridge(island - 1, island))
                throw new InvalidOperationException("No clear bridge landing between islands.");
        if (islandSites.Count == 3) Bridge(1, 2);
    }
    internal readonly List<(Cell start, Cell end)> PathLinks = new();

    private void ConnectClearings(List<Cell> sites)
    {
        // A spanning tree provides connectivity; extra local links form a web of alternate routes.
        var linked = new HashSet<int> { 0 };
        var edges = new HashSet<(int, int)>();
        long Distance(Cell a, Cell b) => (long)(a.Item1 - b.Item1) * (a.Item1 - b.Item1)
            + (long)(a.Item2 - b.Item2) * (a.Item2 - b.Item2);
        void Link(int a, int b)
        {
            if (a > b) (a, b) = (b, a);
            if (!edges.Add((a, b))) return;
            Route(sites[a], sites[b]);
            PathLinks.Add((sites[a], sites[b]));
        }
        while (linked.Count < sites.Count)
        {
            long best = long.MaxValue;
            int a = 0, b = 0;
            foreach (int from in linked)
                for (int to = 0; to < sites.Count; to++)
                    if (!linked.Contains(to) && Distance(sites[from], sites[to]) < best)
                    { best = Distance(sites[from], sites[to]); a = from; b = to; }
            Link(a, b);
            linked.Add(b);
        }
        // Close the outside ring, then cross the middle through a winding path.
        var ring = new List<int>();
        for (int i = 0; i < sites.Count; i++) ring.Add(i);
        ring.Sort((a, b) => Math.Atan2(sites[a].Item2, sites[a].Item1).CompareTo(Math.Atan2(sites[b].Item2, sites[b].Item1)));
        for (int i = 0; i < ring.Count; i++) Link(ring[i], ring[(i + 1) % ring.Count]);
        if (preset == LevelPreset.DenseForest && sites.Count > 4) Link(ring[1], ring[ring.Count - 2]);
    }

    private void Route(Cell start, Cell end)
    {
        // Smooth spatial costs bend routes through the forest instead of drawing a central trunk.
        var costs = new Dictionary<Cell, double> { [start] = 0 };
        var back = new Dictionary<Cell, Cell>();
        var open = new SortedSet<(double cost, int sequence, Cell point)>();
        int sequence = 0;
        open.Add((0, sequence++, start));
        while (open.Count > 0)
        {
            var current = open.Min;
            open.Remove(current);
            Cell p = current.point;
            if (current.cost > costs[p]) continue;
            if (p == end) break;
            foreach (var (dx, dy) in Directions)
            {
                Cell next = (p.Item1 + dx, p.Item2 + dy);
                if (Math.Abs(next.Item1) >= HalfWidth - 1 || Math.Abs(next.Item2) >= HalfLength - 1 ||
                    Hedges.Contains(next) || Fences.Contains(next) || (Water.Contains(next) && !Deck.Contains(next))) continue;
                // Shore rails leave only the middle lane of a bridge walkable.
                if (Deck.Contains(next))
                {
                    var across = VerticalDeck.Contains(next) ? (1, 0) : (0, 1);
                    if (!Deck.Contains((next.Item1 + across.Item1, next.Item2 + across.Item2)) ||
                        !Deck.Contains((next.Item1 - across.Item1, next.Item2 - across.Item2))) continue;
                }
                double flow = Math.Sin(next.Item1 * .22 + phase) * Math.Cos(next.Item2 * .19 + ripple);
                double cost = current.cost + 1.5 + flow * .85;
                if (gardens.Contains(next)) cost += 1;
                if (costs.TryGetValue(next, out double known) && cost >= known) continue;
                costs[next] = cost;
                back[next] = p;
                open.Add((cost, sequence++, next));
            }
        }
        if (!back.ContainsKey(end)) throw new InvalidOperationException($"No route from {start} to {end}.");
        Cell cell = end;
        var patrol = new List<Cell>();
        while (cell != start)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    Cell pathCell = (cell.Item1 + dx, cell.Item2 + dy);
                    if (dx * dx + dy * dy > 1 || Blocked(pathCell) || gardens.Contains(pathCell)) continue;
                    Paths.Add(pathCell);
                    Reserve(pathCell, 1);
                }
            reserved.Add(cell);
            if (!gardens.Contains(cell) && !Blocked(cell)) patrol.Add(cell);
            cell = back[cell];
        }
        if (PathLinks.Count < roamingPatrolLimit && patrol.Count >= 4)
            Patrol(patrol[0], patrol[patrol.Count / 3], patrol[patrol.Count * 2 / 3], patrol[patrol.Count - 1]);
    }

    private void PlaceServices()
    {
        var paths = new List<Cell>(Paths);
        Shuffle(paths);
        var manholeSites = new List<(Cell point, Cell approach)>();
        foreach (var p in paths)
        {
            if (Math.Abs(p.Item1) >= HalfWidth - 3 || Math.Abs(p.Item2) >= HalfLength - 3 ||
                gardens.Contains(p) || Blocked(p)) continue;
            manholeSites.Add((p, p));
        }

        foreach (var site in SpreadServiceSites(manholeSites, settings.manholes))
        {
            Manholes.Add(site.point);
            Checkpoints.Add(site.approach);
            Reserve(site.point, 2);
        }

        var mailboxSites = new List<(Cell point, Cell approach)>();
        var mailboxCells = new HashSet<Cell>();
        foreach (var (p, _) in manholeSites)
        {
            foreach (var (dx, dy) in Directions)
            {
                for (int offset = 1; offset <= 4; offset++)
                {
                    Cell post = (p.Item1 + dx * offset, p.Item2 + dy * offset);
                    if (Math.Abs(post.Item1) >= HalfWidth - 1 || Math.Abs(post.Item2) >= HalfLength - 1 ||
                        Blocked(post) || gardens.Contains(post))
                        break;
                    if (Paths.Contains(post) || Manholes.Exists(other => DistanceSquared(other, post) < 36))
                        continue;
                    if (mailboxCells.Add(post))
                        mailboxSites.Add((post, p));
                }
            }
        }

        foreach (var site in SpreadServiceSites(mailboxSites, settings.mailboxes))
        {
            Mailboxes.Add(site.point);
            Checkpoints.Add(site.approach);
            Reserve(site.approach, 1);
            Reserve(((site.point.Item1 + site.approach.Item1) / 2, (site.point.Item2 + site.approach.Item2) / 2), 1);
            Reserve(site.point, 1);
            ClearCanopy(site.point);
        }
    }

    private List<(Cell point, Cell approach)> SpreadServiceSites(
        List<(Cell point, Cell approach)> candidates, int count)
    {
        var selected = new List<(Cell point, Cell approach)>(count);
        // Higher instance counts still need room on compact and split maps.
        int minimumSpacing = Math.Max(12, HalfWidth * 3 / (2 * Math.Max(2, count)));
        int minimumSquared = minimumSpacing * minimumSpacing;
        // Prefer sites far from the spawn and each other. Try other starting sites if a group runs out of room.
        for (int first = -1; first < candidates.Count; first++)
        {
            selected.Clear();
            if (first >= 0)
                selected.Add(candidates[first]);
            while (selected.Count < count)
            {
                int best = -1;
                int bestDistance = selected.Count == 0 ? -1 : minimumSquared - 1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    Cell point = candidates[i].point;
                    int distance = selected.Count == 0 ? DistanceSquared(Spawn, point) : int.MaxValue;
                    foreach (var site in selected)
                        distance = Math.Min(distance, DistanceSquared(site.point, point));
                    if (distance <= bestDistance)
                        continue;
                    best = i;
                    bestDistance = distance;
                }
                if (best < 0)
                    break;
                selected.Add(candidates[best]);
            }
            if (selected.Count == count)
                return selected;
        }
        throw new InvalidOperationException($"Could not place {count} accessible service sites at least {minimumSpacing} cells apart.");
    }

    private static int DistanceSquared(Cell a, Cell b)
    {
        int dx = a.Item1 - b.Item1;
        int dy = a.Item2 - b.Item2;
        return dx * dx + dy * dy;
    }
    private void PathsideFences(int seed)
    {
        int limit = Habitats.Count * settings.pathFenceRunsPerHabitat;
        if (limit <= 0) return;
        // Trace the actual painted path boundary, including its stair-step bends.
        var contours = PathContours();
        var fenceRandom = new Random(seed ^ 0x5fe1ce);
        var candidates = new List<(int Contour, int Index)>();
        for (int contour = 0; contour < contours.Count; contour++)
            for (int index = 0; index < contours[contour].Count; index++)
                candidates.Add((contour, index));
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = fenceRandom.Next(i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }
        var chainGaps = new HashSet<Cell>();
        bool CanFence(Cell point)
        {
            if (Math.Abs(point.Item1) >= HalfWidth - 1 || Math.Abs(point.Item2) >= HalfLength - 1 ||
                Paths.Contains(point) || reserved.Contains(point) || gardens.Contains(point) ||
                Blocked(point) || chainGaps.Contains(point)) return false;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (Deck.Contains((point.Item1 + dx, point.Item2 + dy))) return false;
            return true;
        }
        foreach (var candidate in candidates)
        {
            var contour = contours[candidate.Contour];
            Cell start = contour[candidate.Index];
            if (!CanFence(start)) continue;
            int targetLength = fenceRandom.Next(8, 15);
            var segment = new LinkedList<Cell>();
            var used = new HashSet<Cell> { start };
            segment.AddLast(start);
            void Extend(int direction)
            {
                Cell previous = start;
                for (int i = candidate.Index + direction; i >= 0 && i < contour.Count && segment.Count < targetLength; i += direction)
                {
                    Cell point = contour[i];
                    if (Math.Abs(point.Item1 - previous.Item1) + Math.Abs(point.Item2 - previous.Item2) != 1 ||
                        used.Contains(point) || !CanFence(point)) break;
                    if (direction > 0) segment.AddLast(point);
                    else segment.AddFirst(point);
                    used.Add(point);
                    previous = point;
                }
            }
            int first = fenceRandom.Next(2) == 0 ? -1 : 1;
            Extend(first);
            Extend(-first);
            if (segment.Count < 6) continue;
            var chain = new Cell[segment.Count];
            segment.CopyTo(chain, 0);
            if (!MostlyStraightFence(chain)) continue;
            PathFenceRuns.Add(chain);
            int gap = Math.Max(4, settings.pathFenceSpacing);
            foreach (var point in chain)
            {
                Fences.Add(point);
                Reserve(point, 1);
                for (int dx = -gap; dx <= gap; dx++)
                    for (int dy = -gap; dy <= gap; dy++) chainGaps.Add((point.Item1 + dx, point.Item2 + dy));
            }
            if (PathFenceRuns.Count >= limit) return;
        }
    }

    private static bool MostlyStraightFence(Cell[] chain)
    {
        var first = chain[0];
        var last = chain[chain.Length - 1];
        int dx = last.Item1 - first.Item1, dy = last.Item2 - first.Item2;
        bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
        int forward = Math.Sign(horizontal ? dx : dy);
        int majorTravel = Math.Max(Math.Abs(dx), Math.Abs(dy));
        // Allow occasional pixel steps, but reject L-turns, hairpins, and curled edges.
        if (majorTravel * 5 < (chain.Length - 1) * 4) return false;
        int minorMin = int.MaxValue, minorMax = int.MinValue;
        var used = new HashSet<Cell>();
        for (int i = 0; i < chain.Length; i++)
        {
            var point = chain[i];
            int minor = horizontal ? point.Item2 : point.Item1;
            minorMin = Math.Min(minorMin, minor);
            minorMax = Math.Max(minorMax, minor);
            if (minorMax - minorMin > 2) return false;
            if (i > 0)
            {
                var previous = chain[i - 1];
                int step = horizontal ? point.Item1 - previous.Item1 : point.Item2 - previous.Item2;
                if (step * forward < 0) return false;
                foreach (var (nx, ny) in Directions)
                {
                    Cell neighbor = (point.Item1 + nx, point.Item2 + ny);
                    if (neighbor != previous && used.Contains(neighbor)) return false;
                }
            }
            used.Add(point);
        }
        return true;
    }

    private readonly struct PathEdge
    {
        internal readonly Cell Start, End, Outside;
        internal PathEdge(Cell start, Cell end, Cell outside) { Start = start; End = end; Outside = outside; }
    }

    private List<List<Cell>> PathContours()
    {
        var edges = new List<PathEdge>();
        var outgoing = new Dictionary<Cell, List<int>>();
        void Edge(Cell start, Cell end, Cell outside)
        {
            if (Paths.Contains(outside)) return;
            if (!outgoing.TryGetValue(start, out var list)) outgoing.Add(start, list = new List<int>());
            list.Add(edges.Count);
            edges.Add(new PathEdge(start, end, outside));
        }
        foreach (var (x, y) in Paths)
        {
            // Every edge keeps the path on its left and the fence on its right.
            Edge((x, y), (x + 1, y), (x, y - 1));
            Edge((x + 1, y), (x + 1, y + 1), (x + 1, y));
            Edge((x + 1, y + 1), (x, y + 1), (x, y + 1));
            Edge((x, y + 1), (x, y), (x - 1, y));
        }
        var visited = new bool[edges.Count];
        var contours = new List<List<Cell>>();
        for (int first = 0; first < edges.Count; first++)
        {
            if (visited[first]) continue;
            var cells = new List<Cell>();
            int current = first;
            while (current >= 0 && !visited[current])
            {
                var edge = edges[current];
                visited[current] = true;
                if (cells.Count == 0 || cells[cells.Count - 1] != edge.Outside)
                {
                    if (cells.Count > 0)
                    {
                        Cell previous = cells[cells.Count - 1];
                        if (Math.Abs(previous.Item1 - edge.Outside.Item1) == 1 && Math.Abs(previous.Item2 - edge.Outside.Item2) == 1)
                        {
                            // Fill the exterior corner so RuleTile fences turn as a connected L, never diagonally.
                            Cell corner = (previous.Item1, edge.Outside.Item2);
                            if (Paths.Contains(corner)) corner = (edge.Outside.Item1, previous.Item2);
                            if (!Paths.Contains(corner)) cells.Add(corner);
                        }
                    }
                    cells.Add(edge.Outside);
                }
                int next = -1, bestTurn = -1;
                int dx = edge.End.Item1 - edge.Start.Item1, dy = edge.End.Item2 - edge.Start.Item2;
                if (outgoing.TryGetValue(edge.End, out var options))
                    foreach (int option in options)
                    {
                        if (visited[option]) continue;
                        var candidate = edges[option];
                        int nx = candidate.End.Item1 - candidate.Start.Item1, ny = candidate.End.Item2 - candidate.Start.Item2;
                        int cross = dx * ny - dy * nx, dot = dx * nx + dy * ny;
                        int turn = cross > 0 ? 3 : dot > 0 ? 2 : cross < 0 ? 1 : 0;
                        if (turn > bestTurn) { bestTurn = turn; next = option; }
                    }
                current = next;
            }
            if (cells.Count > 0) contours.Add(cells);
        }
        return contours;
    }

    private int Bend(int y) => (int)Math.Round(Math.Min(1, settings.meander) *
        (.72 * Math.Sin(y * .18 + phase) + .28 * Math.Sin(y * .39 + ripple)));

    private void River(List<int> crossings)
    {
        for (int y = -HalfLength; y <= HalfLength; y++)
        {
            int bend = Bend(y);
            int left = settings.riverRadius + (Math.Sin(y * .45 + phase) > .4 ? 1 : 0);
            int right = settings.riverRadius + (Math.Cos(y * .32 + ripple) > .35 ? 1 : 0);
            foreach (int crossing in crossings)
                if (Math.Abs(y - crossing) <= 1)
                {
                    bend = Bend(crossing);
                    left = right = settings.riverRadius;
                }
            for (int x = bend - left; x <= bend + right; x++) Water.Add((x, y));
        }
        foreach (int y in crossings)
        {
            int reach = settings.riverRadius + 1;
            int bend = Bend(y);
            for (int x = bend - reach; x <= bend + reach; x++)
            {
                for (int dy = -1; dy <= 1; dy++) Deck.Add((x, y + dy));
                Checkpoints.Add((x, y));
            }
            foreach (int side in new[] { -1, 1 })
            {
                Cell landing = (bend + side * reach, y);
                Reserve(landing, 1);
                ClearCanopy(landing);
            }
        }
    }

    // Tree crowns extend upwards in world space even on east-west rivers.
    private void ClearCanopy(Cell point)
    {
        for (int i = -1; i <= 1; i++)
            for (int j = 1; j <= 3; j++)
                reserved.Add(Transpose ? (point.Item1 - j, point.Item2 + i) : (point.Item1 + i, point.Item2 - j));
    }

    // Thin the combined paint before restoring a three-cell track. This handles overlapping
    // strokes together, so parallel approaches and junctions cannot accumulate broad dirt patches.
    private static void NarrowPaths(HashSet<Cell> paths, HashSet<Cell> anchors)
    {
        var skeleton = new HashSet<Cell>(paths);
        var remove = new List<Cell>();
        Cell[] around = { (0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1) };
        var neighbors = new bool[8];
        bool changed;
        do
        {
            changed = false;
            for (int pass = 0; pass < 2; pass++)
            {
                remove.Clear();
                foreach (var (x, y) in skeleton)
                {
                    if (anchors.Contains((x, y))) continue;
                    int count = 0, transitions = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        neighbors[i] = skeleton.Contains((x + around[i].Item1, y + around[i].Item2));
                        if (neighbors[i]) count++;
                    }
                    if (count < 2 || count > 6) continue;
                    for (int i = 0; i < 8; i++)
                        if (!neighbors[i] && neighbors[(i + 1) % 8]) transitions++;
                    if (transitions != 1) continue;
                    bool n = neighbors[0], e = neighbors[2], s = neighbors[4], w = neighbors[6];
                    if (pass == 0 ? (n && e && s) || (e && s && w) : (n && e && w) || (n && s && w)) continue;
                    remove.Add((x, y));
                }
                if (remove.Count == 0) continue;
                skeleton.ExceptWith(remove);
                changed = true;
            }
        } while (changed);
        var narrowed = new HashSet<Cell>(skeleton);
        foreach (var (x, y) in skeleton)
            foreach (var (dx, dy) in Directions)
                if (paths.Contains((x + dx, y + dy))) narrowed.Add((x + dx, y + dy));
        paths.IntersectWith(narrowed);
    }

    // Sub-cell samples keep bends connected; the final pass limits combined stroke widths.
    private void Curve(Cell start, Cell end, double arc, double scale)
    {
        var (x, y) = start;
        int dx = end.Item1 - x, dy = end.Item2 - y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        int steps = (int)Math.Ceiling((length + 2 * Math.Abs(arc)) * 4);
        if (steps == 0) return;
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            double offset = arc * Math.Sin(Math.PI * t) / length;
            double px = x + dx * t - dy * offset, py = y + dy * t + dx * offset;
            double width = .74 + .18 * Math.Sin(px * .54 + py * .38 + phase)
                + .23 * Math.Cos(py * .48 - px * .32 + ripple);
            double radius = Math.Max(.82, Math.Min(1.45, scale * settings.trailWidth * width / 2));
            for (int a = (int)Math.Ceiling(px - radius); a <= px + radius; a++)
                for (int b = (int)Math.Ceiling(py - radius); b <= py + radius; b++)
                {
                    if ((a - px) * (a - px) + (b - py) * (b - py) > radius * radius) continue;
                    if (Water.Contains((a, b)) || Deck.Contains((a, b))) continue;
                    Paths.Add((a, b));
                    reserved.Add((a, b));
                }
        }
    }

    private void Clearing(Cell point)
    {
        Curve((point.Item1 - 2, point.Item2), (point.Item1 + 2, point.Item2), 0, .9);
        Reserve(point, 3);
        Checkpoints.Add(point);
    }

    private bool Blocked(Cell p) => Water.Contains(p) || Deck.Contains(p) || Hedges.Contains(p) || Fences.Contains(p);

    internal bool HasPropClearing(Cell center, int radius)
    {
        for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -radius; dy <= radius; dy++)
            {
                Cell point = (center.Item1 + dx, center.Item2 + dy);
                if (Math.Abs(point.Item1) >= HalfWidth - 1 || Math.Abs(point.Item2) >= HalfLength - 1 ||
                    reserved.Contains(point) || Blocked(point)) return false;
            }
        return true;
    }

    private void Forest()
    {
        for (int y = -HalfLength; y <= HalfLength; y++)
            for (int x = -HalfWidth; x <= HalfWidth; x++)
            {
                Cell p = (x, y);
                if (reserved.Contains(p) || Blocked(p) || Meadows.Contains(p)) continue;
                double grove = .98 + .35 * Math.Sin(.63 * x + .31 * y + phase)
                    + .32 * Math.Cos(.47 * y - .38 * x + ripple)
                    + .19 * Math.Sin(.91 * y - .77 * x + phase);
                if (gardens.Contains(p)) grove *= .37;
                if (Math.Abs(x) >= HalfWidth - 1 || Math.Abs(y) >= HalfLength - 1) grove = 1.5;
                double density = preset == LevelPreset.DenseForest ? Math.Max(.82, settings.propDensity) : settings.propDensity;
                if (random.NextDouble() < density * grove) Props.Add(p);
            }
    }

    private void Shuffle<T>(List<T> cells)
    {
        for (int i = cells.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (cells[i], cells[j]) = (cells[j], cells[i]);
        }
    }

    private void Reserve(Cell center, int radius)
    {
        var (x, y) = center;
        for (int i = -radius; i <= radius; i++)
            for (int j = -radius; j <= radius; j++)
                reserved.Add((x + i, y + j));
    }

    private void Ponds()
    {
        var candidates = new List<Cell>();
        for (int y = -HalfLength + 4; y <= HalfLength - 4; y += 2)
            for (int x = -HalfWidth + 4; x <= HalfWidth - 4; x += 2)
                if (Math.Abs(x) > settings.riverRadius + 3)
                    candidates.Add((x, y));
        Shuffle(candidates);
        int remaining = settings.ponds;
        foreach (var (x, y) in candidates)
        {
            if (remaining == 0) break;
            if (reserved.Contains((x, y)) || gardens.Contains((x, y))) continue;
            // Overlapping lobes create coves. Keep a dry rim around each pool.
            int sign = random.Next(2) == 0 ? -1 : 1;
            int tilt = random.Next(2) == 0 ? -1 : 1;
            bool rotate = random.Next(2) == 0;
            int reach = random.Next(2, 6);
            int radius = random.Next(4, 9);
            var pool = new List<Cell>();
            bool clear = true;
            for (int u = -2; u <= reach + 1 && clear; u++)
                for (int v = -2; v <= 3 && clear; v++)
                {
                    if (u * u + v * v > radius && (u - reach + 1) * (u - reach + 1) + (v - 1) * (v - 1) > 4)
                        continue;
                    Cell p = rotate ? (x + tilt * v, y + sign * u) : (x + sign * u, y + tilt * v);
                    if (Math.Abs(p.Item1) >= HalfWidth - 1 || Math.Abs(p.Item2) >= HalfLength - 1 ||
                        reserved.Contains(p) || gardens.Contains(p) ||
                        Water.Contains(p) || Deck.Contains(p)) clear = false;
                    foreach (var (dx, dy) in Directions)
                        if (Water.Contains((p.Item1 + dx, p.Item2 + dy))) clear = false;
                    pool.Add(p);
                }
            if (!clear) continue;
            Water.UnionWith(pool);
            foreach (var p in pool) Reserve(p, 1);
            remaining--;
        }
    }


    private int HabitatRadius(FrogRarity tier) => Math.Min(5 + (int)tier, HalfWidth == 25 ? 7 : 8);

    // Two compact, repeatable maze families; mirror them for variety without changing corridor widths.
    private void Garden(Cell center, FrogRarity tier, int pattern, Cell dimensions)
    {
        var (x, y) = center;
        int side = x < 0 ? -1 : 1;
        int flip = random.Next(2) == 0 ? -1 : 1;
        int radius = HabitatRadius(tier);
        int approach = radius + 2;
        if (random.Next(2) == 0) dimensions = (dimensions.Item2, dimensions.Item1);
        const int innerWall = 2;
        Cell Local(int u, int v) => (x + side * u, y + flip * v);
        int west = pattern == 0 ? 0 : radius - 2;
        int east = -west;

        // These are wandering bounds, not a promise that the whole rectangle is empty.
        Habitats.Add((center, tier, dimensions));
        Checkpoints.Add(center);
        Reserve(center, 3);
        for (int u = -approach; u <= approach; u++)
            for (int v = -approach; v <= approach; v++)
            {
                gardens.Add(Local(u, v));
                if (preset == LevelPreset.DenseForest)
                {
                    double meadowRadius = radius + .7 + .5 * Math.Sin(u * .6 + phase) * Math.Cos(v * .5 + ripple);
                    if (u * u + v * v <= meadowRadius * meadowRadius) Meadows.Add(Local(u, v));
                }
            }

        void Run(HashSet<Cell> tiles, int u, int v, int endU, int endV)
        {
            tiles.Add(Local(u, v));
            while (u != endU || v != endV)
            {
                u += Math.Sign(endU - u);
                v += Math.Sign(endV - v);
                tiles.Add(Local(u, v));
            }
        }

        for (int u = -radius; u <= radius; u++)
        {
            Hedges.Add(Local(u, -radius));
            Hedges.Add(Local(u, radius));
        }
        for (int v = -radius + 1; v < radius; v++)
        {
            if (Math.Abs(v - west) > 1) Hedges.Add(Local(-radius, v));
            if (Math.Abs(v - east) > 1) Hedges.Add(Local(radius, v));
        }

        // Hedge and fence pieces may extend inside the habitat bounds; frogs use the clear ground between them.
        if (pattern == 0) // Parallel switchbacks: enter above one arm and leave below the other.
        {
            Run(Hedges, -innerWall, -radius + 2, -innerWall, 1);
            Run(Hedges, innerWall, -1, innerWall, radius - 2);
            // Short returns create blind side alcoves with one open mouth each.
            Run(Hedges, -radius, radius - 2, -radius + 1, radius - 2);
            Run(Hedges, radius, -radius + 2, radius - 1, -radius + 2);
            if (tier >= FrogRarity.Rare)
            {
                Run(Hedges, -innerWall, 1, -radius + 2, 1);
                Run(Hedges, innerWall, -1, radius - 2, -1);
            }
            if (tier == FrogRarity.Legendary)
            {
                Run(Hedges, -radius + 2, -radius + 2, -radius + 2, -2);
                Run(Hedges, radius - 2, 2, radius - 2, radius - 2);
            }
        }
        else // Offset courtyards: staggered crosswalls protect the clearing from both entrances.
        {
            Run(Hedges, -radius + 2, innerWall, innerWall - 2, innerWall);
            Run(Hedges, -innerWall + 2, -innerWall, radius - 2, -innerWall);
            Run(Hedges, -innerWall, -radius, -innerWall, innerWall);
            Run(Hedges, innerWall, -innerWall, innerWall, radius);
            if (tier >= FrogRarity.Rare)
            {
                Run(Hedges, innerWall - 2, innerWall, innerWall - 2, radius - 2);
                Run(Hedges, -innerWall + 2, -innerWall, -innerWall + 2, -radius + 2);
            }
            if (tier == FrogRarity.Legendary)
            {
                Run(Hedges, -radius + 2, radius - 2, -2, radius - 2);
                Run(Hedges, 2, -radius + 2, radius - 2, -radius + 2);
            }
        }
        // Visible fence runs break up opposite hedge edges without replacing the inner maze.
        int fenceLength = 3 + (int)tier;
        for (int i = 0; i < fenceLength; i++)
        {
            foreach (var detail in new[] { Local(-radius, -radius + 1 + i), Local(radius, radius - 1 - i) })
            {
                Hedges.Remove(detail);
                Fences.Add(detail);
            }
        }
        Cell insetDetail = dimensions.Item1 == 4 ? Local(-innerWall, 0) : Local(0, innerWall);
        if ((dimensions.Item1 == 4 || dimensions.Item2 == 4) && Hedges.Remove(insetDetail))
            Fences.Add(insetDetail);
        Fences.ExceptWith(Hedges);

        // Check all corridors from the frog clearing before assigning approaches or guards.
        var back = new Dictionary<Cell, Cell> { [center] = center };
        var queue = new Queue<Cell>();
        queue.Enqueue(center);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var (du, dv) in Directions)
            {
                Cell p = (current.Item1 + du, current.Item2 + dv);
                if (Math.Abs(p.Item1 - x) > approach || Math.Abs(p.Item2 - y) > approach ||
                    back.ContainsKey(p) || Blocked(p)) continue;
                back.Add(p, current);
                queue.Enqueue(p);
            }
        }
        void Corridor(Cell p, bool paint)
        {
            while (p != center)
            {
                reserved.Add(p);
                if (paint && (Math.Abs(p.Item1 - x) > 3 || Math.Abs(p.Item2 - y) > 3))
                    Curve(p, back[p], 0, .73);
                p = back[p];
            }
        }

        void CoverPocket(int u, int v)
        {
            Cell point = Local(u, v);
            Reserve(point, 1);
            CoverPockets.Add(point);
            Checkpoints.Add(point);
            Corridor(point, false);
        }
        if (pattern == 0)
        {
            CoverPocket(-radius + 1, radius - 1);
            CoverPocket(radius - 1, -radius + 1);
        }
        else
        {
            CoverPocket(innerWall - 1, radius - 1);
            CoverPocket(-innerWall + 1, -radius + 1);
        }

        Cell front = Local(-approach, west);
        Cell flank = Local(approach, east);
        Corridor(front, true);
        // The rear approach stays open even when it isn't marked with a dirt trail.
        bool worn = random.NextDouble() < settings.flankTrailChance;
        Cell nearCorner = Local(-approach, approach);
        Cell farCorner = Local(approach, approach);
        Curve(front, nearCorner, -.5 * side, .7);
        Curve(nearCorner, farCorner, .5 * side, .66);
        Curve(farCorner, flank, 0, .66);
        Corridor(flank, worn);
        Checkpoints.Add(front);
        Checkpoints.Add(flank);

        Cell Watch(int u, int v)
        {
            Cell target = Local(u, v);
            for (int reach = 0; reach <= approach; reach++)
                foreach (var (du, dv) in Directions)
                {
                    Cell p = (target.Item1 + du * reach, target.Item2 + dv * reach);
                    if (!back.ContainsKey(p) || patrolStarts.Contains(p)) continue;
                    Corridor(p, false);
                    return p;
                }
            return front;
        }

        Patrol(Watch(-2, -2), Watch(-2, 2), Watch(2, 2), Watch(2, -2));
        if (tier >= FrogRarity.Rare)
            Patrol(Watch(-radius + 1, -radius + 1), Watch(radius - 1, -radius + 1),
                Watch(radius - 1, radius - 1), Watch(-radius + 1, radius - 1));
        for (int i = 0; i < settings.extraPatrolsPerHabitat; i++)
            Patrol(Watch(-radius + 1, 2), Watch(0, radius - 1), Watch(radius - 1, -2), Watch(0, -radius + 1));

        void Sentry(int u, int v, int look)
        {
            Cell point = Local(u, v);
            Cell facing = (side * look, 0);
            Cell behind = (point.Item1 - facing.Item1, point.Item2);
            Sentries.Add((point, facing));
            Reserve(point, 1);
            Reserve(behind, 1);
            ClearCanopy(point);
            Checkpoints.Add(point);
            Checkpoints.Add(behind);
            // Players can circle behind the fixed outward-facing post for takedowns.
            Corridor(point, false);
            Corridor(behind, false);
        }
        Sentry(-radius - 2, west - 2, -1);
        if (tier >= FrogRarity.Uncommon) Sentry(-radius - 2, west + 2, -1);
        if (tier >= FrogRarity.Rare) Sentry(radius + 2, east - 2, 1);
        if (tier == FrogRarity.Legendary) Sentry(radius + 2, east + 2, 1);
    }

    private static readonly Cell[] Directions = { (1, 0), (0, 1), (-1, 0), (0, -1) };

    private void Patrol(params Cell[] points)
    {
        var route = new List<Cell>();
        foreach (var p in points)
        {
            if (route.Count != 0 && route[route.Count - 1] == p) continue;
            route.Add(p);
            reserved.Add(p);
            Checkpoints.Add(p);
        }
        int first = route.FindIndex(p => !patrolStarts.Contains(p));
        if (first < 0) return;
        if (first > 0)
        {
            route.AddRange(route.GetRange(0, first));
            route.RemoveRange(0, first);
        }
        patrolStarts.Add(route[0]);
        Patrols.Add(route.ToArray());
    }
}
