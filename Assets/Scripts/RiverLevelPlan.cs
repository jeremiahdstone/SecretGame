using System;
using System.Collections.Generic;
using Cell = System.ValueTuple<int, int>;

public enum LevelPreset { Riverbend = 0, WillowMarsh = 1, BriarKeep = 2 }
public enum LevelSize { Small, Medium, Large }
public enum RiverDirection { Random, NorthSouth, EastWest }

[Serializable]
public sealed class RiverSettings
{
    public RiverDirection direction;
    [UnityEngine.Range(1, 4)] public int riverRadius = 2;
    [UnityEngine.Range(0, 4)] public int meander = 3;
    [UnityEngine.Range(20, 28)] public int siteSpacing = 21;
    [UnityEngine.Range(0, 6)] public int ponds = 3;
    [UnityEngine.Range(2, 5)] public float trailWidth = 3.5f;
    [UnityEngine.Range(3, 5)] public int minClearing = 3;
    [UnityEngine.Range(3, 5)] public int maxClearing = 5;
    [UnityEngine.Range(0, 2)] public int crossingPatrols = 1;
    [UnityEngine.Range(2, 4)] public int crossings = 2;
    [UnityEngine.Range(0, 1)] public float flankTrailChance = .5f;
    [UnityEngine.Range(1, 4)] public int mailboxes = 2;
    [UnityEngine.Range(1, 4)] public int manholes = 2;
    [UnityEngine.Range(0, 1)] public float propDensity = .54f;
    [UnityEngine.Range(1, 6)] public int frogsPerHabitat = 3;
    [UnityEngine.Range(0, 1)] public float largeFrogChance = 0.25f;
    [UnityEngine.Range(0, 2)] public int extraPatrolsPerHabitat;
    [UnityEngine.Tooltip("One entry per habitat, shuffled across the banks. Uses up to seven entries.")]
    public FrogRarity[] habitats = { FrogRarity.Common, FrogRarity.Uncommon, FrogRarity.Rare };
}

// Plan in river-relative cells. Only the scene builder needs to know which way is north.
internal sealed class RiverLevelPlan
{
    internal readonly int HalfWidth, HalfLength;
    internal readonly bool Transpose;
    internal readonly Cell Spawn;
    internal readonly HashSet<Cell> Water = new(), Deck = new(), Paths = new(), Hedges = new(), Fences = new();
    internal readonly List<Cell> Mailboxes = new(), Manholes = new(), Props = new();
    internal readonly List<(Cell center, FrogRarity rarity, Cell size)> Habitats = new();
    internal readonly List<Cell[]> Patrols = new();
    internal readonly List<Cell> Checkpoints = new();

    private readonly HashSet<Cell> reserved = new();
    private readonly Random random;
    private readonly RiverSettings settings;
    private readonly double phase, ripple;
    private readonly int bank;
    private readonly HashSet<Cell> gardens = new();
    private readonly HashSet<Cell> patrolStarts = new();

    internal RiverLevelPlan(RiverSettings settings, int seed, LevelSize size)
    {
        this.settings = settings;
        random = new Random(seed);
        phase = random.NextDouble() * 2 * Math.PI;
        ripple = random.NextDouble() * 2 * Math.PI;
        Transpose = settings.direction == RiverDirection.EastWest ||
            settings.direction == RiverDirection.Random && random.Next(2) == 0;
        var tiers = settings.habitats;
        if (tiers == null || tiers.Length == 0) tiers = new[] { FrogRarity.Common };
        int count = Math.Min(7, tiers.Length);
        int rows = Math.Max(2, (count + 2) / 2);
        // Each garden needs an eight-cell approach on either side. Change travel
        // distances and map edges while preserving that footprint and the POI count.
        var (rowDelta, siteMin, siteMax, margin) = size switch
        {
            LevelSize.Small => (-4, 10, 11, 2),
            LevelSize.Large => (5, 14, 17, 5),
            _ => (0, 11, 13, 3)
        };
        int spacing = Math.Max(18, settings.siteSpacing + rowDelta);
        int first = -(rows - 1) * spacing / 2;
        int last = first + (rows - 1) * spacing;
        bank = settings.riverRadius + settings.meander + 5;
        HalfWidth = bank + siteMax + 7 + margin;
        HalfLength = rows * spacing / 2 + margin;

        var crossings = new List<int>();
        for (int i = 0; i < settings.crossings; i++)
        {
            int y = first + (last - first) * i / (settings.crossings - 1);
            crossings.Add(y + random.Next(-1, 2));
        }
        River(crossings);

        var sites = new List<Cell>();
        var posts = new List<Cell>();
        var exits = new List<Cell>();
        foreach (int side in new[] { -1, 1 })
        {
            for (int y = first - 7; y <= last + 7; y++)
            {
                double taper = Math.Min(1, Math.Min(y - first + 9, last + 9 - y) * .19);
                Curve(Bank(side, y), Bank(side, y + 1), 0, taper);
            }
            for (int row = 0; row < rows; row++)
            {
                int y = first + row * spacing;
                int shift = Math.Min(3, (spacing - 18) / 2);
                sites.Add((side * (bank + random.Next(siteMin, siteMax + 1)), y + random.Next(-shift, shift + 1)));
                int sign = random.Next(2) == 0 ? -1 : 1;
                posts.Add(Bank(side, y + sign * 6));
                exits.Add(Bank(side, y - sign * 5));
            }
        }

        Shuffle(sites);
        Spawn = sites[0];
        Clearing(Spawn);
        if (sites.Count > count + 1) Clearing(sites[count + 1]);
        var patterns = new List<int> { 0, 1, 2 };
        Shuffle(patterns);
        for (int i = 0; i < count; i++)
            Garden(sites[i + 1], tiers[i], patterns[i % patterns.Count]);

        foreach (int y in crossings)
        {
            int side = random.Next(2) == 0 ? 1 : -1;
            int drift = y > 0 ? -1 : 1;
            for (int i = 0; i < settings.crossingPatrols; i++)
            {
                // A sentry leaves the crossing to inspect the trail on the opposite shore.
                Patrol(Bank(side, y + 4 * drift), Bank(side, y), Bank(-side, y),
                    Bank(-side, y + 6 * drift), Bank(-side, y - 3 * drift), Bank(side, y));
                side *= -1;
            }
        }
        Shuffle(posts);
        Shuffle(exits);
        foreach (var exit in exits.GetRange(0, settings.manholes))
        {
            Manholes.Add(exit);
            Checkpoints.Add(exit);
            Reserve(exit, 2);
        }
        foreach (var (x, y) in posts.GetRange(0, settings.mailboxes))
        {
            int side = Math.Sign(x);
            // Use the verge, leaving all painted and patrolled routes unobstructed.
            for (int j = 0; j <= 12; j++)
            {
                int row = y + (j + 1) / 2 * (j % 2 == 0 ? 1 : -1);
                if (row < first - 7 || row > last + 7) continue;
                int start = Bank(side, row).Item1;
                bool placed = false;
                foreach (int direction in new[] { side, -side })
                {
                    for (int distance = 1; distance <= 6; distance++)
                    {
                        Cell post = (start + direction * distance, row);
                        if (Blocked(post) || gardens.Contains(post) || Mailboxes.Contains(post)) break;
                        if (reserved.Contains(post)) continue;
                        Mailboxes.Add(post);
                        Checkpoints.Add((post.Item1 - direction, row));
                        Reserve(post, 1);
                        ClearCanopy(post);
                        placed = true;
                        break;
                    }
                    if (placed) break;
                }
                if (placed) break;
            }
        }
        Paths.ExceptWith(Hedges);
        Paths.ExceptWith(Fences);
        Ponds();
        Forest();
    }

    private int Bend(int y) => (int)Math.Round(settings.meander *
        (.72 * Math.Sin(y * .18 + phase) + .28 * Math.Sin(y * .39 + ripple)));

    private Cell Bank(int side, int y)
    {
        double wander = 2.3 * Math.Sin(y * .26 + side * phase) + .9 * Math.Cos(y * .41 + ripple);
        int x = Math.Min(bank + 2, Math.Max(settings.riverRadius + 3 + side * Bend(y),
            (int)Math.Round(bank - 1 + wander + side * Bend(y) * .45)));
        return (side * x, y);
    }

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
                Curve(landing, Bank(side, y), Math.Sin(y * .37 + phase) * .65, .95);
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

    // Sample a curved centreline with a continuously changing radius. Sub-cell samples
    // keep narrow diagonal sections connected, and branches widen where they meet.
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
            double radius = Math.Max(.82, scale * settings.trailWidth * width / 2);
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
        var (x, y) = point;
        int side = Math.Sign(x);
        int sign = random.Next(2) == 0 ? -1 : 1;
        Curve(Bank(side, y - 5 * sign), point, -1.7 * side * sign, .9);
        Curve(point, Bank(side, y + 5 * sign), -2.2 * side * sign, .74);
        Reserve(point, 2);
        Checkpoints.Add(point);
    }

    private bool Blocked(Cell p) => Water.Contains(p) || Deck.Contains(p) || Hedges.Contains(p) || Fences.Contains(p);

    private void Forest()
    {
        for (int y = -HalfLength; y <= HalfLength; y++)
            for (int x = -HalfWidth; x <= HalfWidth; x++)
            {
                Cell p = (x, y);
                if (reserved.Contains(p) || Blocked(p)) continue;
                double grove = .98 + .35 * Math.Sin(.63 * x + .31 * y + phase)
                    + .32 * Math.Cos(.47 * y - .38 * x + ripple)
                    + .19 * Math.Sin(.91 * y - .77 * x + phase);
                if (gardens.Contains(p)) grove *= .37;
                if (Math.Abs(x) >= HalfWidth - 1 || Math.Abs(y) >= HalfLength - 1) grove = 1.5;
                if (random.NextDouble() < settings.propDensity * grove) Props.Add(p);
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


    // Local coordinates keep the river on the left. Mirror and rotate the hedge
    // patterns independently of the approaches so the same garden plays differently.
    private void Garden(Cell center, FrogRarity tier, int pattern)
    {
        var (x, y) = center;
        int side = Math.Sign(x);
        int flip = random.Next(2) == 0 ? 1 : -1;
        int turns = random.Next(4);
        int min = Math.Min(settings.minClearing, settings.maxClearing);
        int max = Math.Max(settings.minClearing, settings.maxClearing);
        int width = random.Next(min, max + 1), depth = random.Next(min, max + 1);
        if (Habitats.Count > 0 && min < max && Habitats[Habitats.Count - 1].size == (width, depth))
            width = width == max ? min : width + 1;

        // The 24-pixel hedge sprites extend into the cell above their roots.
        // Stretch the inner turns around wider openings, including after transposition.
        int Fit(int value, int span, bool vertical)
        {
            if (Math.Abs(value) != 3) return value;
            return span == 5 || (vertical && value < 0 && span >= 4) ? Math.Sign(value) * 4 : value;
        }
        Cell Local(int u, int v) => (x + side * u, y + flip * v);
        Cell Rotate(int u, int v)
        {
            for (int i = 0; i < turns; i++) (u, v) = (-v, u);
            return (x + Fit(side * u, width, Transpose), y + Fit(flip * v, depth, !Transpose));
        }
        Habitats.Add((center, tier, (width, depth)));
        Checkpoints.Add(center);
        Reserve(center, 2);
        for (int u = -7; u <= 7; u++)
            for (int v = -7; v <= 7; v++)
                gardens.Add(Local(u, v));

        void Run(HashSet<Cell> tiles, params Cell[] corners)
        {
            var (u, v) = Rotate(corners[0].Item1, corners[0].Item2);
            tiles.Add((u, v));
            foreach (var (a, b) in corners)
            {
                var (endU, endV) = Rotate(a, b);
                while (u != endU || v != endV)
                {
                    u += Math.Sign(endU - u);
                    v += Math.Sign(endV - v);
                    tiles.Add((u, v));
                }
            }
        }

        switch (pattern)
        {
            case 0: // Forked orchard
                Run(Hedges, (-7, 4), (-4, 4), (-4, -1), (-6, -1));
                Run(Hedges, (-4, 2), (-3, 2), (-3, 5), (1, 5));
                Run(Hedges, (0, -3), (4, -3), (4, 1), (6, 1));
                Run(Hedges, (2, -3), (2, -6), (5, -6));
                Run(Fences, (-6, -5), (-3, -5), (-3, -3));
                Run(Fences, (2, 3), (5, 3), (5, 6));
                break;
            case 1: // Staggered switchbacks
                Run(Hedges, (-6, 1), (-6, -4), (-2, -4), (-2, -6));
                Run(Hedges, (-4, -2), (-4, 3), (0, 3), (0, 6), (-3, 6));
                Run(Hedges, (3, 5), (3, 0), (6, 0), (6, -3));
                Run(Fences, (-7, 5), (-6, 5), (-6, 3));
                Run(Fences, (0, -5), (4, -5), (4, -2), (3, -2));
                Run(Hedges, (3, 3), (6, 3));
                break;
            default: // Offset courtyards
                Run(Hedges, (-7, 2), (-5, 2), (-5, 6), (-1, 6));
                Run(Hedges, (-3, 4), (2, 4), (2, 6));
                Run(Hedges, (-3, 1), (-3, -3), (-6, -3), (-6, -5));
                Run(Hedges, (-1, -5), (3, -5), (3, -1), (5, -1));
                Run(Hedges, (5, -3), (7, -3), (7, 3), (5, 3));
                Run(Fences, (-4, -5), (-4, -7), (0, -7));
                Run(Fences, (3, 1), (5, 1));
                break;
        }
        if (tier >= FrogRarity.Uncommon) Run(Hedges, (-7, -7), (-7, -6), (-5, -6));
        if (tier >= FrogRarity.Rare) Run(Fences, (0, 7), (5, 7), (5, 5));
        if (tier == FrogRarity.Legendary) Run(Hedges, (7, 5), (7, -5), (6, -5));
        Fences.ExceptWith(Hedges);

        // Trace walkable corridors back to the clearing. Keep both infiltration
        // routes open even when only one is marked with dirt.
        var back = new Dictionary<Cell, Cell> { [center] = center };
        var queue = new Queue<Cell>();
        queue.Enqueue(center);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var (du, dv) in Directions)
            {
                Cell p = (current.Item1 + du, current.Item2 + dv);
                if (Math.Abs(p.Item1 - x) > 8 || Math.Abs(p.Item2 - y) > 8 ||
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
                if (paint && (Math.Abs(p.Item1 - x) > 2 || Math.Abs(p.Item2 - y) > 2))
                    Curve(p, back[p], 0, .73);
                p = back[p];
            }
        }

        Cell front = Local(-8, random.Next(-5, 1));
        Cell flank = Local(random.Next(-3, 6), 8);
        Cell fork = Bank(side, y - flip * 4);
        Curve(fork, front, .8 * side * flip, .91);
        Corridor(front, true);
        bool worn = random.NextDouble() < settings.flankTrailChance;
        var corner = Local(-8, 8);
        Curve(Bank(side, y + flip * 6), corner, -.6 * side * flip, .7);
        Curve(corner, flank, .75 * side * flip, .66);
        Corridor(flank, worn);
        Checkpoints.Add(front);
        Checkpoints.Add(flank);

        // Select reachable watch points near each bend. The AI navigates between
        // them on the scanned collision grid, including trips out to the bank.
        Cell Watch(int u, int v)
        {
            var target = Local(u, v);
            for (int radius = 0; radius <= 8; radius++)
                foreach (var (du, dv) in Directions)
                {
                    Cell p = (target.Item1 + du * radius, target.Item2 + dv * radius);
                    if (!back.ContainsKey(p) || patrolStarts.Contains(p)) continue;
                    Corridor(p, false);
                    return p;
                }
            return front;
        }

        Patrol(Watch(-5, -4), front, fork, Bank(side, y + flip * 6), corner, Watch(-4, 4));
        Patrol(Watch(5, 2), Watch(1, 4), flank, Watch(6, 6), Watch(6, -4), Watch(1, -4));
        if (tier >= FrogRarity.Uncommon)
            Patrol(Watch(-3, 2), Watch(2, 3), Watch(4, -2), Watch(-1, -3), Watch(-5, -1));
        if (tier >= FrogRarity.Rare)
            Patrol(Watch(3, -6), Watch(-2, -6), Watch(-6, -5), front, Watch(0, -3));
        if (tier == FrogRarity.Legendary)
            Patrol(Watch(-2, 6), Watch(-5, 3), Watch(-2, 1), Watch(3, 2), flank);
        for (int i = 0; i < settings.extraPatrolsPerHabitat; i++)
        {
            int sign = i == 0 ? 1 : -1;
            Patrol(Watch(7, 5 * sign), Watch(4, sign), Watch(1, 5 * sign),
                Watch(-5, 5 * sign), Watch(-2, 2 * sign));
        }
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
