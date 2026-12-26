using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Small geometry shared by the weapon collaborators (J1/J2): the swept-proximity test's
/// point-to-segment distance and the angle between two unit directions (the gate's aspect
/// math).
/// </summary>
internal static class WeaponsGeometry
{
    internal static double PointToSegment(Vec3 p, Vec3 a, Vec3 b)
    {
        var ab = b - a;
        var lengthSquared = Vec3.Dot(ab, ab);
        if (lengthSquared == 0.0) return (p - a).Length;
        var t = MathUtil.Clamp(Vec3.Dot(p - a, ab) / lengthSquared, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>
    /// Distance from a point to an aircraft's true airframe envelope. A model with no
    /// declared dimensions keeps the legacy center-point distance; a declared envelope
    /// is an oriented box centered on <see cref="Aircraft.Pos"/>.
    /// </summary>
    internal static double PointToAircraft(Vec3 p, Aircraft target)
    {
        if (!target.Model.HasDimensions)
            return (p - target.Pos).Length;
        return PointToBox(p, MakeBox(target, target.Pos, target.Heading, target.Pitch, target.Roll));
    }

    /// <summary>
    /// Distance between the missile's path and an aircraft's true airframe envelope during
    /// one tick. With no declared dimensions this retains center-point target semantics but
    /// uses the synchronized segment-to-segment distance. A declared envelope uses the true
    /// previous/current position and attitude.
    /// Fixed orientation is solved exactly as a relative segment against a fixed oriented box.
    /// While the attitude rotates, the missile point and envelope are evaluated at the same
    /// interpolation time. An adaptive branch-and-bound search uses a Lipschitz lower bound
    /// for each interval, so a narrow crossing between samples cannot be hidden; the returned
    /// value is an actual synchronized distance, certified to numerical tolerance rather than
    /// a fixed-pose or asynchronous crossing. When <paramref name="cutoff"/> is supplied,
    /// +infinity means that every synchronized distance is greater than or equal to that
    /// cutoff; a finite result is below it. The cutoff is a strict search bound, not a
    /// substitute distance for telemetry.
    /// </summary>
    internal static double SweptDistanceToAircraft(Vec3 missilePrev, Vec3 missilePos, Aircraft target,
        double? cutoff = null) =>
        SweptDistanceToAircraft(missilePrev, missilePos, target, cutoff, cutoff, out _);

    /// <summary>
    /// Cutoff query with separate telemetry and fuze thresholds. <paramref name="cutoff"/>
    /// controls whether the result can be rejected as +infinity; <paramref name="fuzeCutoff"/>
    /// controls when a tolerance-based stop is safe for the strict fuze. The out parameter is
    /// false only when the refinement budget was exhausted or an interval could not be split;
    /// an inconclusive result is an actual sampled distance, never a certified rejection.
    /// </summary>
    internal static double SweptDistanceToAircraft(Vec3 missilePrev, Vec3 missilePos, Aircraft target,
        double? cutoff, double? fuzeCutoff, out bool certified) =>
        SweptDistanceToAircraft(missilePrev, missilePos, target, cutoff, fuzeCutoff, out certified,
            MaxRefinements);

    /// <summary>
    /// The budget-explicit overload: <paramref name="maxRefinements"/> exists so the
    /// inconclusive path can be exercised deterministically in tests (an exhausted search
    /// must report a sampled distance, never a certified rejection or a fabricated hit).
    /// Production callers use the default budget.
    /// </summary>
    internal static double SweptDistanceToAircraft(Vec3 missilePrev, Vec3 missilePos, Aircraft target,
        double? cutoff, double? fuzeCutoff, out bool certified, int maxRefinements)
    {
        certified = true;
        double Finish(double value, bool isCertified = true)
        {
            if (isCertified && cutoff is { } limit && value >= limit)
                return double.PositiveInfinity;
            // A positive near-zero measurement is not snapped when a cutoff is present:
            // doing so could turn a distance above a smaller cutoff into a fuze hit.
            if (isCertified && cutoff is null && value <= ZeroDistanceTolerance)
                return 0.0;
            return value;
        }

        var hasPrevious = target.PrevStateValid && target.Alive && !target.Landed;
        var startPos = hasPrevious ? target.PrevPos : target.Pos;
        var startHeading = hasPrevious ? target.PrevHeading : target.Heading;
        var startPitch = hasPrevious ? target.PrevPitch : target.Pitch;
        var startRoll = hasPrevious ? target.PrevRoll : target.Roll;

        if (!target.Model.HasDimensions)
        {
            // A point target has no envelope to orient, but its two paths still have to be
            // compared at the same interpolation time. In the target-relative frame the
            // missile center is one segment; the distance from the origin to that segment
            // is therefore the synchronized minimum. (SegmentToSegment itself would allow
            // the two objects to meet at different times and is not a substitute.) The old
            // four-endpoint approximation could report a false zero for the same reason.
            var pointDistance = PointToSegment(Vec3.Zero, missilePrev - startPos, missilePos - target.Pos);
            return Finish(pointDistance);
        }

        var headingDelta = MathUtil.WrapAngle(target.Heading - startHeading);
        var pitchDelta = target.Pitch - startPitch;
        var rollDelta = MathUtil.WrapAngle(target.Roll - startRoll);
        var relativeStart = missilePrev - startPos;
        var relativeEnd = missilePos - target.Pos;
        var halfLength = target.Model.Length * 0.5;
        var halfWidth = target.Model.Wingspan * 0.5;
        var halfHeight = target.Model.Height * 0.5;
        var boxRadius = Math.Sqrt(halfLength * halfLength + halfWidth * halfWidth + halfHeight * halfHeight);
        if (cutoff is { } limit
            && PointToSegment(Vec3.Zero, relativeStart, relativeEnd) - boxRadius >= limit)
        {
            // Every point in the envelope is within boxRadius of its center. If even the
            // synchronized center-path minimum cannot beat the cutoff, neither the fuze nor
            // the closest-approach tracker can need this tick's exact surface distance.
            return double.PositiveInfinity;
        }
        if (headingDelta == 0.0 && pitchDelta == 0.0 && rollDelta == 0.0)
        {
            // In the target's frame the relative missile position is linear when the
            // center translates and the orientation is fixed: exact, including crossings
            // between any fixed-pose samples.
            var box = MakeBox(target, Vec3.Zero, startHeading, startPitch, startRoll);
            var fixedDistance = SegmentToBox(relativeStart, relativeEnd, box);
            return Finish(fixedDistance);
        }

        var relativeDelta = relativeEnd - relativeStart;
        var angleTravel = Math.Abs(headingDelta) + Math.Abs(pitchDelta) + Math.Abs(rollDelta);
        // d(t) is a distance to a moving solid, hence it is Lipschitz. The relative point
        // moves by at most |relativeDelta| per unit t. For the envelope, corresponding
        // points in two interpolated poses differ by at most the relative rotation angle
        // times the box-corner radius: each Euler factor contributes at most its absolute
        // angle, and every local box coordinate is within that radius. This is a rigorous
        // (and much tighter than a sum-of-half-dimensions) bound for interval pruning.
        var lipschitz = relativeDelta.Length + boxRadius * angleTravel;
        var synchronizedIntervals = Math.Max(4, SweptIntervalCount(
            target, startPos, startHeading, startPitch, startRoll));
        var pending = new SortedSet<SearchInterval>(SearchIntervalComparer.Instance);
        var best = double.PositiveInfinity;
        var bestTime = 0.0;

        double DistanceAt(double t)
        {
            var heading = LerpAngle(startHeading, target.Heading, t);
            var pitch = MathUtil.Lerp(startPitch, target.Pitch, t);
            var roll = LerpAngle(startRoll, target.Roll, t);
            var box = MakeBox(target, Vec3.Zero, heading, pitch, roll);
            return PointToBox(relativeStart + relativeDelta * t, box);
        }

        // Bound the actual point-to-box expression over an interval, rather than only
        // bounding its rate of change. Interval trigonometry and interval vector arithmetic
        // contain every intermediate value on the interval; the minimum residual on each
        // body axis then gives a rigorous (sometimes much tighter) distance lower bound.
        // In particular, a pure roll about the nose does not make a point on the nose
        // appear to approach the wing axes, which would force billions of Lipschitz
        // subdivisions for an otherwise constant distance.
        double IntervalDistanceLowerBound(double left, double right)
        {
            // Center each body coordinate at the midpoint and bound its variation with a
            // coordinate-specific Lipschitz constant. Unlike a full interval dot product,
            // this does not treat the relative position and every attitude axis as
            // independent variables. The axis rates also reflect the actual Euler channels:
            // in particular, roll does not move the nose axis at all.
            var middle = left + (right - left) * 0.5;
            var box = MakeBox(target, Vec3.Zero,
                LerpAngle(startHeading, target.Heading, middle),
                MathUtil.Lerp(startPitch, target.Pitch, middle),
                LerpAngle(startRoll, target.Roll, middle));
            var relativeMiddle = relativeStart + relativeDelta * middle;
            var maxRadius = Math.Max(
                (relativeStart + relativeDelta * left).Length,
                (relativeStart + relativeDelta * right).Length);
            var relativeTravel = relativeDelta.Length;
            var noseRate = Math.Abs(headingDelta) + Math.Abs(pitchDelta);
            var rotatedRate = 2.0 * Math.Abs(headingDelta) + Math.Abs(pitchDelta)
                + Math.Abs(rollDelta);
            var halfInterval = (right - left) * 0.5;

            double Residual(Vec3 axis, double halfExtent, double axisRate, out bool exact)
            {
                var coordinate = Vec3.Dot(axis, relativeMiddle);
                var radius = (axisRate * maxRadius + relativeTravel) * halfInterval;
                if (radius == 0.0)
                {
                    // Neither the axis nor the relative point varies on this interval. Do
                    // not manufacture an outward rounding gap around a constant coordinate:
                    // besides being unnecessary, it makes a constant distance exactly on a
                    // cutoff impossible to certify (e.g. a point on the nose axis in pure
                    // roll). The coordinate is constant by construction in this branch.
                    exact = true;
                    return Math.Max(0.0, Math.Abs(coordinate) - halfExtent);
                }
                var interval = new NumberInterval(Down(coordinate - radius), Up(coordinate + radius));
                var residual = ResidualLower(interval, halfExtent);
                // Zero is always a valid lower bound, regardless of interval roundoff.
                exact = residual == 0.0;
                return residual;
            }

            var noseResidual = Residual(box.Nose, halfLength, noseRate, out var noseExact);
            var rightResidual = Residual(box.Right, halfWidth, rotatedRate, out var rightExact);
            var upResidual = Residual(box.Up, halfHeight, rotatedRate, out var upExact);
            var lower = Math.Sqrt(noseResidual * noseResidual + rightResidual * rightResidual
                + upResidual * upResidual);
            var exact = (noseResidual == 0.0 || noseExact)
                && (rightResidual == 0.0 || rightExact)
                && (upResidual == 0.0 || upExact);
            return exact ? lower : Down(lower);
        }

        // A fixed pose at the interval midpoint gives a particularly useful bound: solve
        // the relative segment against that pose exactly, then subtract a Hausdorff bound
        // for the envelope's rotation over the interval. This is conservative, but much
        // tighter than a whole-tick Lipschitz bound for ordinary small attitude changes.
        double FixedPoseLowerBound(double left, double right)
        {
            var middle = left + (right - left) * 0.5;
            var box = MakeBox(target, Vec3.Zero,
                LerpAngle(startHeading, target.Heading, middle),
                MathUtil.Lerp(startPitch, target.Pitch, middle),
                LerpAngle(startRoll, target.Roll, middle));
            var fixedDistance = SegmentToBox(
                relativeStart + relativeDelta * left,
                relativeStart + relativeDelta * right, box);
            var angleBound = angleTravel * (right - left) * 0.5;
            var displacement = angleBound >= Math.PI
                ? 2.0 * boxRadius
                : 2.0 * boxRadius * Math.Sin(angleBound * 0.5);
            // Keep the certificate conservative in the presence of trig and segment-solve
            // roundoff. This margin is only for the lower bound, never for a hit decision.
            var margin = 1e-9 * Math.Max(1.0, Math.Max(fixedDistance, boxRadius));
            return Math.Max(0.0, Down(fixedDistance - displacement - margin));
        }

        double CenterLowerBound(double left, double right)
        {
            var centerDistance = PointToSegment(Vec3.Zero,
                relativeStart + relativeDelta * left,
                relativeStart + relativeDelta * right);
            var margin = 1e-9 * Math.Max(1.0, Math.Max(centerDistance, boxRadius));
            return Math.Max(0.0, Down(centerDistance - boxRadius - margin));
        }

        bool Pruned(double lower)
        {
            // These are strict comparisons. In particular, a lower bound just below the
            // cutoff must not prune a possible crossing just inside it.
            if (lower >= best) return true;
            return cutoff is { } limit && best >= limit && lower >= limit;
        }

        // Improve the upper bound inside one bracket. This is deliberately only a heuristic:
        // the interval certificates below remain responsible for global completeness.
        void Polish(double left, double right, int iterations)
        {
            if (right <= left) return;
            const double golden = 0.6180339887498949;
            var c = right - golden * (right - left);
            var d = left + golden * (right - left);
            var fc = DistanceAt(c);
            var fd = DistanceAt(d);
            if (fc < best) { best = fc; bestTime = c; }
            if (fd < best) { best = fd; bestTime = d; }
            for (var i = 0; i < iterations && best > ZeroDistanceTolerance; i++)
            {
                if (fc < fd)
                {
                    right = d;
                    d = c;
                    fd = fc;
                    c = right - golden * (right - left);
                    fc = DistanceAt(c);
                    if (fc < best) { best = fc; bestTime = c; }
                }
                else
                {
                    left = c;
                    c = d;
                    fc = fd;
                    d = left + golden * (right - left);
                    fd = DistanceAt(d);
                    if (fd < best) { best = fd; bestTime = d; }
                }
            }
        }

        void PushInterval(double left, double right, double distanceLeft, double distanceRight)
        {
            var lower = IntervalLowerBound(distanceLeft, distanceRight,
                Down(lipschitz * (right - left)));
            lower = Math.Max(lower, CenterLowerBound(left, right));
            if (Pruned(lower)) return;
            // The exact fixed-pose solve is more expensive than the cheap bounds, so use
            // it only when those bounds leave a possible improvement or fuze candidate.
            lower = Math.Max(lower, FixedPoseLowerBound(left, right));
            if (Pruned(lower)) return;
            // Interval arithmetic is another independent certificate. It is most useful
            // for coupled roll/pitch cases where the fixed-pose Hausdorff bound is loose.
            lower = Math.Max(lower, IntervalDistanceLowerBound(left, right));
            if (!Pruned(lower))
                pending.Add(new SearchInterval(left, right, distanceLeft, distanceRight, lower));
        }

        if (cutoff is { } initialLimit && initialLimit <= 0.0)
            return double.PositiveInfinity; // distances are nonnegative; none can be below zero

        // The caller keeps fuzeCutoff <= cutoff. The wrapper uses the same threshold for
        // both, while the live path uses the larger of the fuze and previous-best values for
        // telemetry and the proximity value for the strict fuze decision.
        var fuzeLimit = fuzeCutoff ?? cutoff;
        bool AtZero() => best == 0.0 || (cutoff is null && best <= ZeroDistanceTolerance);

        var previousTime = 0.0;
        var previousDistance = DistanceAt(0.0);
        best = previousDistance;
        bestTime = 0.0;
        if (AtZero()) return Finish(best, certified);
        for (var i = 1; i <= synchronizedIntervals; i++)
        {
            var time = (double)i / synchronizedIntervals;
            var distance = DistanceAt(time);
            if (distance < best)
            {
                best = distance;
                bestTime = time;
            }
            if (AtZero()) return Finish(best, certified);
            PushInterval(previousTime, time, previousDistance, distance);
            previousTime = time;
            previousDistance = distance;
        }

        // Polish the best sampled bracket before the global pass. Besides improving ordinary
        // minima, this quickly resolves the numerical zero of a narrow rotating crossing.
        var initialRadius = 1.0 / synchronizedIntervals;
        Polish(Math.Max(0.0, bestTime - initialRadius), Math.Min(1.0, bestTime + initialRadius), 32);
        if (AtZero()) return Finish(best, certified);

        // Best-first branch and bound: always refine the interval with the smallest
        // certified lower bound. A tolerance stop is safe for telemetry only after the
        // strict fuze has either been witnessed or certified impossible.
        var refinements = 0;
        while (pending.Count > 0)
        {
            if (AtZero()) return Finish(best, certified);
            var liveLower = pending.Min.Lower;
            var converged = best - liveLower <= TrackerTolerance(best);
            var fuzeWitnessed = fuzeLimit is { } fuze && best < fuze;
            var fuzeImpossible = fuzeLimit is { } fuzeLimitValue
                && (fuzeLimitValue <= 0.0 || liveLower >= fuzeLimitValue);
            if (fuzeWitnessed && converged) break;
            if (fuzeImpossible)
            {
                if (cutoff is { } telemetryLimit && liveLower >= telemetryLimit) break;
                if (best < (cutoff ?? double.PositiveInfinity) && converged) break;
                if (cutoff is null && converged) break;
            }
            else if (cutoff is null && fuzeLimit is null && best > 1e-6 && converged)
            {
                // With no cutoff or fuze threshold, a stable positive minimum can use the
                // numerical tolerance. Very small values remain in the zero-refinement path.
                break;
            }
            // Both modes are bounded. An exhausted search is inconclusive, not a proof
            // that the cutoff was not crossed.
            if (refinements >= maxRefinements)
            {
                certified = false;
                break;
            }

            var interval = pending.Min;
            pending.Remove(interval);
            refinements++;
            if (Pruned(interval.Lower)) continue;
            var middle = interval.Left + (interval.Right - interval.Left) * 0.5;
            if (middle <= interval.Left || middle >= interval.Right)
            {
                certified = false;
                continue;
            }
            var middleDistance = DistanceAt(middle);
            if (middleDistance < best)
            {
                best = middleDistance;
                bestTime = middle;
            }
            if (AtZero()) return Finish(best, certified);
            Polish(interval.Left, interval.Right, 24);
            if (AtZero()) return Finish(best, certified);
            PushInterval(interval.Left, middle, interval.DistanceLeft, middleDistance);
            PushInterval(middle, interval.Right, middleDistance, interval.DistanceRight);
        }

        // Golden-section polishing is only an upper-bound heuristic. The global pass above
        // has already established which intervals can contain a better value; this pass can
        // accelerate a smooth minimum but is never used to certify a crossing or prune one.
        var mayImprove = cutoff is not { } polishLimit || best < polishLimit;
        if (best > ZeroDistanceTolerance && mayImprove)
        {
            var radius = 1.0 / synchronizedIntervals;
            Polish(Math.Max(0.0, bestTime - radius), Math.Min(1.0, bestTime + radius), 48);
        }
        return Finish(best, certified);
    }

    private const double ZeroDistanceTolerance = 1e-8;
    private const int MaxRefinements = 8192;

    /// <summary>Tight numerical convergence for a reported closest-approach value.</summary>
    private static double TrackerTolerance(double distance) => 1e-5 + 1e-7 * distance;

    /// <summary>
    /// Lower bound on a Lipschitz distance function over one interval. The two endpoint
    /// cones intersect at (d0+d1-Lh)/2; the fallback is used only if roundoff violates
    /// the endpoint Lipschitz inequality and remains conservative.
    /// </summary>
    private static double IntervalLowerBound(double distanceLeft, double distanceRight, double lipschitzWidth)
    {
        if (lipschitzWidth <= 0.0) return Math.Min(distanceLeft, distanceRight);
        if (Math.Abs(distanceRight - distanceLeft) <= lipschitzWidth)
            return Math.Max(0.0, (distanceLeft + distanceRight - lipschitzWidth) * 0.5);
        return Math.Max(0.0, Math.Min(distanceLeft, distanceRight) - lipschitzWidth);
    }

    private readonly struct SearchInterval
    {
        public SearchInterval(double left, double right, double distanceLeft, double distanceRight, double lower)
        {
            Left = left; Right = right;
            DistanceLeft = distanceLeft; DistanceRight = distanceRight;
            Lower = lower;
        }
        public double Left { get; }
        public double Right { get; }
        public double DistanceLeft { get; }
        public double DistanceRight { get; }
        public double Lower { get; }
    }

    /// <summary>Deterministic best-first ordering, including a stable geometric tie-break.</summary>
    private sealed class SearchIntervalComparer : IComparer<SearchInterval>
    {
        internal static readonly SearchIntervalComparer Instance = new();

        public int Compare(SearchInterval x, SearchInterval y)
        {
            var result = x.Lower.CompareTo(y.Lower);
            if (result != 0) return result;
            result = Math.Min(x.DistanceLeft, x.DistanceRight).CompareTo(
                Math.Min(y.DistanceLeft, y.DistanceRight));
            if (result != 0) return result;
            result = x.Left.CompareTo(y.Left);
            if (result != 0) return result;
            result = x.Right.CompareTo(y.Right);
            if (result != 0) return result;
            result = x.DistanceLeft.CompareTo(y.DistanceLeft);
            if (result != 0) return result;
            return x.DistanceRight.CompareTo(y.DistanceRight);
        }
    }

    /// <summary>A closed coordinate interval used by the rotating-envelope certificate.</summary>
    private readonly struct NumberInterval
    {
        public NumberInterval(double low, double high)
        {
            Low = low;
            High = high;
        }

        public double Low { get; }
        public double High { get; }
    }

    /// <summary>Lower bound for max(0, abs(coordinate) - halfExtent) over an interval.</summary>
    private static double ResidualLower(NumberInterval coordinate, double halfExtent)
    {
        var minimumAbsolute = coordinate.Low <= 0.0 && coordinate.High >= 0.0
            ? 0.0
            : Math.Min(Math.Abs(coordinate.Low), Math.Abs(coordinate.High));
        return Math.Max(0.0, Down(minimumAbsolute - halfExtent));
    }

    private static double Down(double value) => double.IsFinite(value) ? double.BitDecrement(value) : value;
    private static double Up(double value) => double.IsFinite(value) ? double.BitIncrement(value) : value;

    /// <summary>Build the aircraft's body axes and oriented envelope at one attitude.</summary>
    private static Box MakeBox(Aircraft target, Vec3 center, double heading, double pitch, double roll)
    {
        var cp = Math.Cos(pitch);
        var sp = Math.Sin(pitch);
        var sh = Math.Sin(heading);
        var ch = Math.Cos(heading);
        var nose = new Vec3(sh * cp, ch * cp, sp);
        var levelRight = new Vec3(ch, -sh, 0);
        var levelUp = new Vec3(-sh * sp, -ch * sp, cp);
        var cr = Math.Cos(roll);
        var sr = Math.Sin(roll);
        // Positive roll puts the right wing down: rotate the body right/up axes about
        // the nose, rather than treating Bank alone as the complete attitude.
        var right = levelRight * cr - levelUp * sr;
        var up = levelUp * cr + levelRight * sr;
        return new Box(center, nose, right, up,
            target.Model.Length * 0.5, target.Model.Wingspan * 0.5, target.Model.Height * 0.5);
    }

    /// <summary>Exact distance from a point to a solid oriented box (zero inside it).</summary>
    private static double PointToBox(Vec3 p, Box box)
    {
        var relative = p - box.Center;
        var nose = Vec3.Dot(relative, box.Nose);
        var right = Vec3.Dot(relative, box.Right);
        var up = Vec3.Dot(relative, box.Up);
        // Measure the residual in the box's own coordinates. Reconstructing a world-space
        // closest point and subtracting it from p can leave a few ulps even for a strict
        // interior point, which would make an interior crossing look like a face approach.
        var dn = nose - MathUtil.Clamp(nose, -box.HalfLength, box.HalfLength);
        var dr = right - MathUtil.Clamp(right, -box.HalfWidth, box.HalfWidth);
        var du = up - MathUtil.Clamp(up, -box.HalfHeight, box.HalfHeight);
        return Math.Sqrt(dn * dn + dr * dr + du * du);
    }

    /// <summary>
    /// Exact distance between a segment and a solid oriented box. Work in the box's local
    /// coordinates: a slab test handles intersection, endpoint distances handle endpoint
    /// minima, parallel faces handle interior-to-face minima, and the twelve edges handle
    /// the remaining interior segment/edge minima. This avoids six redundant rectangle
    /// solves (and their twenty-four edge pairs) on every fixed-attitude missile tick.
    /// </summary>
    private static double SegmentToBox(Vec3 a, Vec3 b, Box box)
    {
        var localA = ToBoxLocal(a - box.Center, box);
        var localB = ToBoxLocal(b - box.Center, box);
        if (SegmentIntersectsBox(localA, localB, box)) return 0.0;

        var min = Math.Min(PointToBoxLocal(localA, box), PointToBoxLocal(localB, box));
        var direction = localB - localA;
        for (var axis = 0; axis < 3; axis++)
        {
            // An interior segment/face closest pair must be parallel to that face;
            // otherwise moving along the segment would reduce the normal distance.
            if (Component(direction, axis) != 0.0) continue;
            // The face plane sits at ±HalfExtent(box, axis), so the residual to the
            // face is |c| - halfExtent, not |c| (the distance to the box's mid-plane).
            // Redundant by design - the endpoint term covers an endpoint inside the
            // face shadow and the edge term a shadow-boundary crossing - but honest.
            var uAxis = (axis + 1) % 3;
            var vAxis = (axis + 2) % 3;
            if (SegmentIntersectsRectangle2DLocal(localA, localB, uAxis, vAxis,
                    HalfExtent(box, uAxis), HalfExtent(box, vAxis)))
                min = Math.Min(min, Math.Abs(Component(localA, axis)) - HalfExtent(box, axis));
        }

        // Every edge is obtained by fixing the other two local coordinates. Corner bits
        // 0/1/2 are the nose/right/up axes respectively.
        for (var axis = 0; axis < 3; axis++)
        {
            var bit = 1 << axis;
            for (var mask = 0; mask < 8; mask++)
            {
                if ((mask & bit) != 0) continue;
                var edgeA = BoxCorner(box, mask);
                var edgeB = BoxCorner(box, mask | bit);
                min = Math.Min(min, SegmentToSegment(localA, localB, edgeA, edgeB));
                if (min == 0.0) return 0.0;
            }
        }
        return min;
    }

    private static Vec3 ToBoxLocal(Vec3 relative, Box box) => new(
        Vec3.Dot(relative, box.Nose), Vec3.Dot(relative, box.Right), Vec3.Dot(relative, box.Up));

    private static double Component(Vec3 value, int axis) =>
        axis == 0 ? value.X : axis == 1 ? value.Y : value.Z;

    private static double HalfExtent(Box box, int axis) =>
        axis == 0 ? box.HalfLength : axis == 1 ? box.HalfWidth : box.HalfHeight;

    private static Vec3 BoxCorner(Box box, int mask) => new(
        (mask & 1) == 0 ? -box.HalfLength : box.HalfLength,
        (mask & 2) == 0 ? -box.HalfWidth : box.HalfWidth,
        (mask & 4) == 0 ? -box.HalfHeight : box.HalfHeight);

    private static bool SegmentIntersectsBox(Vec3 a, Vec3 b, Box box)
    {
        var t0 = 0.0;
        var t1 = 1.0;
        for (var axis = 0; axis < 3; axis++)
        {
            if (!ClipAxis(Component(a, axis), Component(b, axis),
                    -HalfExtent(box, axis), HalfExtent(box, axis), ref t0, ref t1)) return false;
        }
        return true;
    }

    private static double PointToBoxLocal(Vec3 p, Box box)
    {
        var dn = Math.Max(0.0, Math.Abs(p.X) - box.HalfLength);
        var dr = Math.Max(0.0, Math.Abs(p.Y) - box.HalfWidth);
        var du = Math.Max(0.0, Math.Abs(p.Z) - box.HalfHeight);
        return Math.Sqrt(dn * dn + dr * dr + du * du);
    }

    private static bool SegmentIntersectsRectangle2DLocal(Vec3 a, Vec3 b, int uAxis, int vAxis,
        double halfU, double halfV)
    {
        var t0 = 0.0;
        var t1 = 1.0;
        if (!ClipAxis(Component(a, uAxis), Component(b, uAxis), -halfU, halfU, ref t0, ref t1)) return false;
        return ClipAxis(Component(a, vAxis), Component(b, vAxis), -halfV, halfV, ref t0, ref t1);
    }

    /// <summary>Distance between a segment and a filled rectangle in 3D.</summary>
    internal static double SegmentToRectangle(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        var direction = b - a;
        if (Vec3.Dot(direction, rectangle.Normal) == 0.0)
            return ParallelSegmentToRectangle(a, b, rectangle);
        if (SegmentCrossesRectangle(a, b, rectangle))
            return 0.0;

        var min = Math.Min(PointToRectangle(a, rectangle), PointToRectangle(b, rectangle));
        return Math.Min(min, SegmentToRectangleEdges(a, b, rectangle));
    }

    /// <summary>
    /// A segment parallel to a rectangle's plane has a constant normal offset. Its exact
    /// distance is the normal offset combined with the 2D segment/rectangle distance;
    /// this is the interior-to-face case the edge-only test cannot represent.
    /// </summary>
    private static double ParallelSegmentToRectangle(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        var normalDistance = Vec3.Dot(a - rectangle.Center, rectangle.Normal);
        var planar = SegmentToRectangle2D(
            ProjectToRectanglePlane(a, rectangle), ProjectToRectanglePlane(b, rectangle), rectangle);
        return Math.Sqrt(normalDistance * normalDistance + planar * planar);
    }

    /// <summary>Exact distance between a projected segment and a filled 2D rectangle.</summary>
    private static double SegmentToRectangle2D(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        if (SegmentIntersectsRectangle2D(a, b, rectangle))
            return 0.0;
        var min = Math.Min(PointToRectangle2D(a, rectangle), PointToRectangle2D(b, rectangle));
        return Math.Min(min, SegmentToRectangleEdges(a, b, rectangle));
    }

    /// <summary>Slab test for a segment against the rectangle's projected filled area.</summary>
    private static bool SegmentIntersectsRectangle2D(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        var t0 = 0.0;
        var t1 = 1.0;
        if (!ClipAxis(Vec3.Dot(a - rectangle.Center, rectangle.U), Vec3.Dot(b - rectangle.Center, rectangle.U),
                -rectangle.HalfU, rectangle.HalfU, ref t0, ref t1)) return false;
        if (!ClipAxis(Vec3.Dot(a - rectangle.Center, rectangle.V), Vec3.Dot(b - rectangle.Center, rectangle.V),
                -rectangle.HalfV, rectangle.HalfV, ref t0, ref t1)) return false;
        return t0 <= t1;
    }

    /// <summary>Clip one local axis of a segment to a closed interval.</summary>
    private static bool ClipAxis(double start, double end, double min, double max, ref double t0, ref double t1)
    {
        var delta = end - start;
        if (delta == 0.0)
            return start >= min && start <= max;
        var near = (min - start) / delta;
        var far = (max - start) / delta;
        if (near > far)
        {
            var swap = near;
            near = far;
            far = swap;
        }
        t0 = Math.Max(t0, near);
        t1 = Math.Min(t1, far);
        return t0 <= t1;
    }

    /// <summary>Whether a non-parallel segment crosses the filled rectangle.</summary>
    private static bool SegmentCrossesRectangle(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        var da = Vec3.Dot(a - rectangle.Center, rectangle.Normal);
        var db = Vec3.Dot(b - rectangle.Center, rectangle.Normal);
        if (da == 0.0 && db == 0.0)
            return SegmentIntersectsRectangle2D(a, b, rectangle);
        if (da * db > 0.0) return false;
        var denominator = da - db;
        if (denominator == 0.0) return false;
        var t = da / denominator;
        if (t < 0.0 || t > 1.0) return false;
        var p = a + (b - a) * t;
        var u = Vec3.Dot(p - rectangle.Center, rectangle.U);
        var v = Vec3.Dot(p - rectangle.Center, rectangle.V);
        return Math.Abs(u) <= rectangle.HalfU
            && Math.Abs(v) <= rectangle.HalfV;
    }

    /// <summary>Exact distance from a point to a filled rectangle in 3D.</summary>
    private static double PointToRectangle(Vec3 p, Rectangle rectangle)
    {
        var relative = p - rectangle.Center;
        var u = Vec3.Dot(relative, rectangle.U);
        var v = Vec3.Dot(relative, rectangle.V);
        var normal = Vec3.Dot(relative, rectangle.Normal);
        // The rectangle is a plane, so its closest normal coordinate is zero. Keep the
        // residual local: reconstructing a world-space point reintroduces roundoff for
        // points that are already inside the filled rectangle.
        var du = u - MathUtil.Clamp(u, -rectangle.HalfU, rectangle.HalfU);
        var dv = v - MathUtil.Clamp(v, -rectangle.HalfV, rectangle.HalfV);
        return Math.Sqrt(du * du + dv * dv + normal * normal);
    }

    /// <summary>Distance in the rectangle's plane, ignoring its normal offset.</summary>
    private static double PointToRectangle2D(Vec3 p, Rectangle rectangle)
    {
        var relative = p - rectangle.Center;
        var u = Vec3.Dot(relative, rectangle.U);
        var v = Vec3.Dot(relative, rectangle.V);
        var du = u - MathUtil.Clamp(u, -rectangle.HalfU, rectangle.HalfU);
        var dv = v - MathUtil.Clamp(v, -rectangle.HalfV, rectangle.HalfV);
        return Math.Sqrt(du * du + dv * dv);
    }

    /// <summary>Project a point onto the rectangle's plane, preserving its in-plane coordinates.</summary>
    private static Vec3 ProjectToRectanglePlane(Vec3 p, Rectangle rectangle)
    {
        var relative = p - rectangle.Center;
        return rectangle.Center + rectangle.U * Vec3.Dot(relative, rectangle.U)
            + rectangle.V * Vec3.Dot(relative, rectangle.V);
    }

    /// <summary>Minimum segment distance to the rectangle's four boundary edges.</summary>
    private static double SegmentToRectangleEdges(Vec3 a, Vec3 b, Rectangle rectangle)
    {
        var c00 = rectangle.Center - rectangle.U * rectangle.HalfU - rectangle.V * rectangle.HalfV;
        var c10 = rectangle.Center + rectangle.U * rectangle.HalfU - rectangle.V * rectangle.HalfV;
        var c11 = rectangle.Center + rectangle.U * rectangle.HalfU + rectangle.V * rectangle.HalfV;
        var c01 = rectangle.Center - rectangle.U * rectangle.HalfU + rectangle.V * rectangle.HalfV;
        return Math.Min(
            Math.Min(SegmentToSegment(a, b, c00, c10), SegmentToSegment(a, b, c10, c11)),
            Math.Min(SegmentToSegment(a, b, c11, c01), SegmentToSegment(a, b, c01, c00)));
    }

    /// <summary>Exact closest distance between two finite 3D segments.</summary>
    internal static double SegmentToSegment(Vec3 p1, Vec3 q1, Vec3 p2, Vec3 q2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        var a = Vec3.Dot(d1, d1);
        var e = Vec3.Dot(d2, d2);
        if (a == 0.0 && e == 0.0) return (p1 - p2).Length;
        if (a == 0.0) return PointToSegment(p1, p2, q2);
        if (e == 0.0) return PointToSegment(p2, p1, q1);

        // The closest pair is either on the boundary (an endpoint of one segment to the
        // other) or at the unique interior stationary pair. Testing all four endpoint
        // candidates also handles parallel and collinear segments without an epsilon:
        // their overlap always contains an endpoint of one segment.
        var best = Math.Min(
            Math.Min(PointToSegment(p1, p2, q2), PointToSegment(q1, p2, q2)),
            Math.Min(PointToSegment(p2, p1, q1), PointToSegment(q2, p1, q1)));

        // Solve in unit-direction coordinates, not in the raw segment lengths. The raw
        // determinant a*e-b*b subtracts nearly equal large numbers for nearly parallel
        // segments; |u x v|^2 is the same determinant after normalization and remains
        // meaningful when the segments are long and their directions differ only slightly.
        var length1 = Math.Sqrt(a);
        var length2 = Math.Sqrt(e);
        var u = d1 / length1;
        var v = d2 / length2;
        var cross = new Vec3(
            u.Y * v.Z - u.Z * v.Y,
            u.Z * v.X - u.X * v.Z,
            u.X * v.Y - u.Y * v.X);
        var denominator = Vec3.Dot(cross, cross);
        if (denominator == 0.0) return best; // parallel: the endpoint candidates are exact

        var f = Vec3.Dot(v, r);
        var c = Vec3.Dot(u, r);
        var b = Vec3.Dot(u, v);
        // S and T are distances along the unit directions. If either lies outside its
        // finite segment, the boundary candidates above are the minimum.
        var along1 = (b * f - c) / denominator;
        var along2 = (f - b * c) / denominator;
        if (along1 < 0.0 || along1 > length1 || along2 < 0.0 || along2 > length2)
            return best;
        var s = along1 / length1;
        var t = along2 / length2;
        return Math.Min(best, (p1 + d1 * s - (p2 + d2 * t)).Length);
    }

    /// <summary>Shortest-arc interpolation for heading and roll.</summary>
    private static double LerpAngle(double start, double end, double t) =>
        start + MathUtil.WrapAngle(end - start) * t;

    /// <summary>Choose 1–7 intervals (2–8 synchronized poses) for a rotating envelope.</summary>
    internal static int SweptIntervalCount(Aircraft target, Vec3 startPos, double startHeading,
        double startPitch, double startRoll)
    {
        var travel = (target.Pos - startPos).Length;
        var rotation = Math.Max(
            Math.Abs(MathUtil.WrapAngle(target.Heading - startHeading)),
            Math.Max(Math.Abs(target.Pitch - startPitch), Math.Abs(MathUtil.WrapAngle(target.Roll - startRoll))));
        var smallestDimension = Math.Min(target.Model.Length, Math.Min(target.Model.Wingspan, target.Model.Height));
        var byTravel = travel / Math.Max(1.0, smallestDimension);
        var byRotation = rotation / 0.35;
        // Seven intervals plus the start pose gives the intended eight-pose upper bound.
        return (int)MathUtil.Clamp(Math.Ceiling(Math.Max(1.0, Math.Max(byTravel, byRotation))), 1, 7);
    }

    private readonly struct Box
    {
        public Box(Vec3 center, Vec3 nose, Vec3 right, Vec3 up, double halfLength, double halfWidth, double halfHeight)
        {
            Center = center; Nose = nose; Right = right; Up = up;
            HalfLength = halfLength; HalfWidth = halfWidth; HalfHeight = halfHeight;
        }
        public Vec3 Center { get; }
        public Vec3 Nose { get; }
        public Vec3 Right { get; }
        public Vec3 Up { get; }
        public double HalfLength { get; }
        public double HalfWidth { get; }
        public double HalfHeight { get; }
    }

    internal readonly struct Rectangle
    {
        public Rectangle(Vec3 center, Vec3 u, Vec3 v, Vec3 normal, double halfU, double halfV)
        {
            Center = center; U = u; V = v; Normal = normal; HalfU = halfU; HalfV = halfV;
        }
        public Vec3 Center { get; }
        public Vec3 U { get; }
        public Vec3 V { get; }
        public Vec3 Normal { get; }
        public double HalfU { get; }
        public double HalfV { get; }
    }

    /// <summary>The angle between two unit directions (rad).</summary>
    internal static double AngleBetween(Vec3 a, Vec3 b) =>
        Math.Acos(MathUtil.Clamp(Vec3.Dot(a, b), -1, 1));

    /// <summary>
    /// F1: the seeker gimbal test - can the seeker track the target? The seeker is fixed
    /// on the missile's axis (boresight); it can only track while the target stays within
    /// the gimbal limit (look angle, <see cref="MissileType.GimbalLimit"/>) of that axis.
    /// A zero limit means no gimbal (the documented unlimited sentinel); a degenerate
    /// vector (a stalled missile, a coincident position) imposes no constraint.
    ///
    /// <para><b>The single policy source (the B1 lesson).</b> The live fly-out
    /// (<see cref="MissileGuidance"/>) and the gate's two-body prediction
    /// (<see cref="MissileIntercept"/>) both ask this one test, so the two can never
    /// disagree on the geometry that decides lock. The <i>consequence</i> of a lost lock
    /// differs by design (the live fly-out falls through to its midcourse/pitbull/coast
    /// machinery; the gate's IR missile flies straight - it models no datalink - while a
    /// radar-guided one keeps the predictor steer, the coarse stand-in for the launcher's
    /// midcourse picture), but the cone itself is one policy, one card.</para>
    /// </summary>
    /// <param name="missileAxis">The missile's axis (raw; normalized here) - the seeker boresight.</param>
    /// <param name="toTarget">The missile -> target direction (raw; normalized here).</param>
    /// <param name="gimbalLimit">The seeker's gimbal limit (rad, half-angle); 0 = unlimited.</param>
    /// <returns>true when the seeker can track the target (inside the cone, or no limit).</returns>
    internal static bool SeekerInGimbal(Vec3 missileAxis, Vec3 toTarget, double gimbalLimit)
    {
        if (gimbalLimit <= 0) return true; // no gimbal limit declared (the unlimited sentinel)
        var axisLen = missileAxis.Length;
        var targetLen = toTarget.Length;
        if (axisLen < 1e-9 || targetLen < 1e-9) return true; // a degenerate geometry: no constraint
        return AngleBetween(missileAxis / axisLen, toTarget / targetLen) <= gimbalLimit;
    }
}
