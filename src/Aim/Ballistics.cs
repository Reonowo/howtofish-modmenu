using UnityEngine;

namespace HowToFish.ModMenu.Aim;

public readonly struct InterceptSolution
{
    public readonly bool HasSolution;
    public readonly float FlightTime;
    public readonly Vector3 LaunchDirection;   // unit by construction: |r(t)| = s t
    public readonly Vector3 InterceptPoint;    // where the target will be, not where the shot goes

    public InterceptSolution(float flightTime, Vector3 launchDirection, Vector3 interceptPoint)
    {
        HasSolution = true;
        FlightTime = flightTime;
        LaunchDirection = launchDirection;
        InterceptPoint = interceptPoint;
    }

    // a property, not a static field: src/aim holds no mutable static state
    public static InterceptSolution None => default;
}

// gravity is algebraically identical to negative target acceleration, so lead and drop solve
// simultaneously as one quartic in flight time - no coupled iteration
public static class Ballistics
{
    public const float MarchStepSeconds = 0.02f;
    public const int MarchStepDivisor = 64;
    public const int GoldenSectionSteps = 3;
    public const int MaxNewtonIterations = 6;
    public const float TangencyToleranceFactor = 1e-4f;   // multiplied by s^2

    // a hard stop on the march, unreachable at any sane ceiling (200 samples at the defaults).
    // finite inputs already bound the loop; this is what makes that guarantee independent of the
    // guards above ever being weakened
    public const int MaxMarchSamples = 1 << 20;

    private const float InverseGolden = 0.61803398875f;
    private const float NewtonConvergenceStep = 1e-7f;

    /// <summary>
    /// Solves for the launch direction that intercepts a target moving at constant velocity,
    /// against the engine's own discrete projectile integrator.
    /// </summary>
    /// <param name="searchCeiling">
    /// A heuristic search bound, not a physical lifetime. Set it generously (2 x maxRange / speed):
    /// overshooting costs only march steps, undershooting silently deletes long solutions.
    /// </param>
    public static InterceptSolution Solve(Vector3 muzzle, Vector3 aimPoint, Vector3 targetVelocity,
        float projectileSpeed, float gravity, float fixedDeltaTime, float searchCeiling)
    {
        var d = aimPoint - muzzle;
        var distanceSquared = d.sqrMagnitude;
        // every scalar is tested for finiteness explicitly rather than left to the ordering guards
        // beside it: `x <= 0f` is FALSE for nan, so a nan speed or ceiling sails straight through
        // one. a nan ceiling is the dangerous one - it makes march's `t > ceiling` false forever
        // and turns the solve into a main-thread hang rather than a wrong answer
        if (!IsFinite(distanceSquared) || distanceSquared < 1e-6f
            || !IsFinite(projectileSpeed) || projectileSpeed <= 0f
            || !IsFinite(searchCeiling) || searchCeiling <= 0f
            || !IsFinite(gravity) || !IsFinite(fixedDeltaTime)
            || !IsFinite(targetVelocity.sqrMagnitude))
            return InterceptSolution.None;

        var halfGravity = 0.5f * gravity;
        // the entire drop correction. the engine integrates position BEFORE the gravity kick, so
        // its true drop is 1/2 g (t^2 - h t), which is exactly the parabola of a projectile
        // launched with an extra upward 1/2 g h. solving the textbook form instead shoots high by
        // 1/2 g h t - a strictly signed bias that never averages out
        var velocityEffective = targetVelocity - new Vector3(0f, halfGravity * fixedDeltaTime, 0f);
        var quartic = new Quartic(d, velocityEffective, halfGravity, projectileSpeed);
        var seed = Mathf.Sqrt(distanceSquared) / projectileSpeed;

        var flightTime = halfGravity * halfGravity < 1e-12f
            ? SolveZeroGravity(quartic, searchCeiling)
            : SolveWithMarch(quartic, projectileSpeed, searchCeiling, seed);

        if (float.IsNaN(flightTime) || flightTime <= 0f)
            return InterceptSolution.None;

        var reach = d + velocityEffective * flightTime
            + new Vector3(0f, halfGravity * flightTime * flightTime, 0f);
        return new InterceptSolution(flightTime, reach / (projectileSpeed * flightTime),
            aimPoint + targetVelocity * flightTime);
    }

    /// <summary>
    /// The Ornstein-Uhlenbeck horizon shrink t_eff / t, used as the blend weight on target
    /// velocity. Large trust recovers the pure intercept.
    /// </summary>
    public static float HorizonWeight(float flightTime, float predictionTrust)
    {
        if (flightTime <= 0f)
            return 1f;
        if (predictionTrust <= 0f)
            return 0f;
        return predictionTrust * (1f - Mathf.Exp(-flightTime / predictionTrust)) / flightTime;
    }

    /// <summary>
    /// Solves once for the flight time, derives the horizon weight from it, then solves again with
    /// the target's velocity de-rated. One extra solve; convergence is unaffected.
    /// </summary>
    public static InterceptSolution SolveDamped(Vector3 muzzle, Vector3 aimPoint, Vector3 targetVelocity,
        float projectileSpeed, float gravity, float fixedDeltaTime, float searchCeiling, float predictionTrust)
    {
        var first = Solve(muzzle, aimPoint, targetVelocity, projectileSpeed, gravity, fixedDeltaTime, searchCeiling);
        if (!first.HasSolution)
            return first;
        // a second solve, not a re-normalisation. the weight multiplies v only: folding it into
        // v_eff would scale the 1/2 g h integrator bias too, and lead-off would delete it outright
        var weight = HorizonWeight(first.FlightTime, predictionTrust);
        return Solve(muzzle, aimPoint, targetVelocity * weight, projectileSpeed, gravity,
            fixedDeltaTime, searchCeiling);
    }

    /// <summary>
    /// Reachability is decided after the solve, on the intercept point. Testing the candidate's
    /// present position instead means nothing for a target running out of range or diving during
    /// the projectile's flight.
    /// </summary>
    /// <param name="waterFloor">WaterHeight - 0.5 + WaterMargin.</param>
    public static bool IsReachable(in InterceptSolution solution, Vector3 muzzle,
        float maxProjectileRange, float maxRangeFraction, float waterFloor)
    {
        if (!solution.HasSolution)
            return false;
        var limit = maxRangeFraction * maxProjectileRange;
        if ((solution.InterceptPoint - muzzle).sqrMagnitude > limit * limit)
            return false;
        return solution.InterceptPoint.y >= waterFloor;
    }

    // f(t) = |r(t)|^2 - (s t)^2 where r(t) = d + v_eff t + e t^2 and e = (0, g/2, 0)
    private readonly struct Quartic
    {
        private readonly float _a4, _a3, _a2, _a1, _a0;

        public Quartic(Vector3 d, Vector3 velocityEffective, float halfGravity, float speed)
        {
            _a4 = halfGravity * halfGravity;
            _a3 = 2f * halfGravity * velocityEffective.y;
            _a2 = velocityEffective.sqrMagnitude + 2f * halfGravity * d.y - speed * speed;
            _a1 = 2f * Vector3.Dot(d, velocityEffective);
            _a0 = d.sqrMagnitude;
        }

        public float Eval(float t) => (((_a4 * t + _a3) * t + _a2) * t + _a1) * t + _a0;
        public float Slope(float t) => ((4f * _a4 * t + 3f * _a3) * t + 2f * _a2) * t + _a1;
        public float Quadratic(out float b, out float c)
        {
            b = _a1;
            c = _a0;
            return _a2;
        }
    }

    private static float SolveZeroGravity(in Quartic quartic, float ceiling)
    {
        var a = quartic.Quadratic(out var b, out var c);
        if (Mathf.Abs(a) < 1e-9f)
        {
            // target speed matches the projectile exactly: the quadratic collapses to a line
            if (Mathf.Abs(b) < 1e-9f)
                return float.NaN;
            var linear = -c / b;
            return linear > 0f && linear <= ceiling ? linear : float.NaN;
        }
        var discriminant = b * b - 4f * a * c;
        if (discriminant < 0f)
            return float.NaN;
        var root = Mathf.Sqrt(discriminant);
        return SmallestPositive((-b + root) / (2f * a), (-b - root) / (2f * a), ceiling);
    }

    private static float SmallestPositive(float first, float second, float ceiling)
    {
        var best = float.NaN;
        if (first > 0f && first <= ceiling)
            best = first;
        if (second > 0f && second <= ceiling && (float.IsNaN(best) || second < best))
            best = second;
        return best;
    }

    // marches [step, ceiling] and resolves every interior local minimum in chronological order
    // before falling back on the negative bracket. the first sampled f < 0 does NOT identify the
    // smallest root: an early tangency can hide between two positive samples, and marching past it
    // returns a root many times too late. a minimum that turns out not to be a root must continue
    // the search, not abort it
    private static float SolveWithMarch(in Quartic quartic, float speed, float ceiling, float seed)
    {
        var step = Mathf.Min(MarchStepSeconds, ceiling / MarchStepDivisor);
        if (step <= 0f)
            return float.NaN;
        var tolerance = TangencyToleranceFactor * speed * speed;

        float previousTime = 0f, previousValue = 0f, olderTime = 0f, olderValue = 0f;
        var samples = 0;

        // indexed rather than accumulated so a long march does not drift off the grid, and bounded
        // by a sample count rather than by the ceiling test alone - the latter is a float compare,
        // and a float compare is exactly what a non-finite bound defeats
        for (var i = 1; i <= MaxMarchSamples; i++)
        {
            var t = i * step;
            if (t > ceiling)
                return float.NaN;
            var f = quartic.Eval(t);
            samples++;

            if (samples >= 3 && previousValue < olderValue && previousValue < f)
            {
                // refine before judging: a sample half a march step from a double root carries a
                // residual set by f's curvature over that half-step, which comfortably exceeds the
                // tolerance at realistic steps and speeds
                var refined = GoldenSectionMinimum(quartic, olderTime, t);
                var residual = quartic.Eval(refined);
                if (residual < 0f)
                {
                    // the refinement fell into a negative well the samples straddled. this is a
                    // bracket, not a root: returning it would hand back a point where |r| != s t,
                    // making the launch direction non-unit
                    var root = SolveBracket(quartic, olderTime, refined, seed);
                    if (!float.IsNaN(root))
                        return root;
                }
                else if (residual <= tolerance)
                {
                    // a true tangency: f'(refined) is ~0, so the minimiser is the root to within
                    // the residual, and no bisection is either possible or needed
                    return refined;
                }
                // otherwise this minimum simply is not a root - fall through and keep marching
            }

            if (f < 0f)
                return SolveBracket(quartic, samples >= 2 ? previousTime : 0f, t, seed);

            olderTime = previousTime;
            olderValue = previousValue;
            previousTime = t;
            previousValue = f;
        }
        return float.NaN;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static float GoldenSectionMinimum(in Quartic quartic, float low, float high)
    {
        var x1 = high - InverseGolden * (high - low);
        var x2 = low + InverseGolden * (high - low);
        var f1 = quartic.Eval(x1);
        var f2 = quartic.Eval(x2);
        for (var i = 0; i < GoldenSectionSteps; i++)
        {
            if (f1 < f2)
            {
                high = x2;
                x2 = x1;
                f2 = f1;
                x1 = high - InverseGolden * (high - low);
                f1 = quartic.Eval(x1);
            }
            else
            {
                low = x1;
                x1 = x2;
                f1 = f2;
                x2 = low + InverseGolden * (high - low);
                f2 = quartic.Eval(x2);
            }
        }
        return f1 < f2 ? x1 : x2;
    }

    // safeguarded newton: seeded at |d|/s, falling back to bisection whenever an iterate leaves
    // the bracket - which is well defined precisely because the bracket really does change sign
    private static float SolveBracket(in Quartic quartic, float low, float high, float seed)
    {
        var fLow = quartic.Eval(low);
        var fHigh = quartic.Eval(high);
        if (fLow == 0f)
            return low;
        if (fHigh == 0f)
            return high;
        if (fLow > 0f == fHigh > 0f)
            return float.NaN;

        var t = seed > low && seed < high ? seed : 0.5f * (low + high);
        for (var i = 0; i < MaxNewtonIterations; i++)
        {
            var f = quartic.Eval(t);
            if (f > 0f == fLow > 0f)
                low = t;
            else
                high = t;

            var slope = quartic.Slope(t);
            var next = slope != 0f ? t - f / slope : float.NaN;
            // a converged step must be returned before the containment test below rejects it for
            // landing exactly on the bracket endpoint the same iteration just created; without
            // this the search bisects away from a root it had already found
            if (!float.IsNaN(next) && Mathf.Abs(next - t) <= NewtonConvergenceStep)
                return next;
            if (float.IsNaN(next) || next <= low || next >= high)
                next = 0.5f * (low + high);
            t = next;
        }
        return t;
    }
}
