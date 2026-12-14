using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// K1 - the tanker and aerial refueling: a role-tagged airframe that offloads fuel to
/// friendly receivers inside the refueling envelope (the refueling step - pure state, no
/// RNG), and a fuel-critical fighter that diverts to it instead of returning to base,
/// tops off, and resumes its mission.
///
/// <para>The acceptance sequence is pinned end to end on the measured dash-in fixture
/// (seed 1003): a fuel-critical F-16 twelve kilometres astern of a cruising KC-135R
/// diverts on the first ticks, decelerates down the braking-curve dash, arrives matched
/// at the hold point, holds station on the tanker's legs, tops the tank off to capacity,
/// and resumes its Engage mission - with the transfer conserving fuel (the tanker's loss
/// exceeds the jet's gain by exactly the combined burn). A leg-end turn can throw the
/// receiver out of the envelope - the approach law re-intercepts and the top-off
/// completes a turn later - so the milestone <i>times</i> are banded, not pinned exact;
/// the mechanism (prompt diversion, envelope arrival, full tank, prompt resume, the
/// hold geometry, conservation) is what is pinned, never a stochastic outcome.</para>
///
/// <para>The diversion <i>decisions</i> and the <see cref="Refueling.Step"/> guards are
/// pinned as fast tests (no long run); the two long-horizon behaviours - the racetrack
/// speed hold and the full top-off sequence - carry <c>Category=Slow</c> (the 10k-tick
/// convention), so the PR gate runs them and the fast suite stays lean.</para>
///
/// <para><b>The golden is untouched:</b> no canonical scenario fields a tanker (K1 adds
/// the airframe data and the mechanics, not the fielding - a deliberate follow-up unit),
/// so the golden canary is inert to these tests. The refueling step has no RNG draw, so
/// a battle with tankers is exactly as deterministic as one without - pinned by the
/// twin below.</para>
/// </summary>
public class TankerTests
{
    private const double Tick = 0.1;
    private const int Seed = 1003;

    private static readonly Lazy<IReadOnlyDictionary<string, AircraftModel>> Roster = new(
        () => AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir()));

    // --------------------------------------------------------------------------------
    // The diversion decisions (fast - a few seconds of sim, no transfer needed).
    // --------------------------------------------------------------------------------

    /// <summary>
    /// A fuel-critical fighter with a tanker inside the diversion range diverts to the
    /// tanker instead of returning to base: the state becomes <see cref="PilotState.Refuel"/>
    /// (not <see cref="PilotState.Rtb"/>), the radio calls "Bingo fuel" then "Diverting to
    /// tanker", and the fuel event names the diversion. Tanker tasking is faction mission
    /// knowledge (the same principle as the RTB's base position), gated only by the
    /// diversion range - not by a sensor.
    /// </summary>
    [Fact]
    public void Fuel_Critical_Fighter_Diverts_To_Tanker_Instead_Of_Base()
    {
        var (sim, jet, _, pilot) = BuildDiversionFixture(tankerDistance: 6_000, jetFuel: 400);

        for (var i = 0; i < 100; i++) sim.Tick(Tick); // 10 s - well past the reaction gate

        Assert.Equal(PilotState.Refuel, pilot.State);
        var calls = SimFixture.RadioCalls(sim);
        Assert.Contains(calls, c => c.Contains("Bingo fuel"));
        Assert.Contains(calls, c => c.Contains("Diverting to tanker"));
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Fuel && e.Message.Contains("diverting to tanker"));
    }

    /// <summary>
    /// The same fuel-critical fighter with no tanker inside the diversion range keeps the
    /// plain RTB path: the state becomes <see cref="PilotState.Rtb"/>, the radio calls
    /// "Bingo fuel" but never "Diverting to tanker", and the fuel event names the return.
    /// The diversion is the emergency's <i>alternative</i>, available only when a tanker
    /// is in range.
    /// </summary>
    [Fact]
    public void Fuel_Critical_Fighter_Without_A_Tanker_In_Range_Heads_Home()
    {
        // 190 km - beyond the 150 km diversion range, but still on the map.
        var (sim, jet, _, pilot) = BuildDiversionFixture(tankerDistance: 190_000, jetFuel: 400);

        for (var i = 0; i < 100; i++) sim.Tick(Tick);

        Assert.Equal(PilotState.Rtb, pilot.State);
        var calls = SimFixture.RadioCalls(sim);
        Assert.Contains(calls, c => c.Contains("Bingo fuel"));
        Assert.DoesNotContain(calls, c => c.Contains("Diverting to tanker"));
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Fuel && e.Message.Contains("returning to base"));
    }

    /// <summary>
    /// A support airframe below bingo keeps the plain RTB path even with a tanker right
    /// beside it: only fighters divert (<c>NearestFriendlyTanker</c>'s role gate). An AWACS
    /// or a tanker with a fuel emergency heads home like any pre-K1 airframe - the tanker
    /// offload is a fighter's lifeline, not a support airframe's.
    /// </summary>
    [Fact]
    public void Support_Airframe_Below_Bingo_Keeps_The_Plain_Rtb_Path()
    {
        var roster = Roster.Value;
        var sim = new Scenario
        {
            Name = "support-rtb",
            Era = Era.Modern,
            Area = BattleArea.ForEra(Era.Modern, 400_000),
            Seed = Seed,
            Squadrons =
            [
                new() { Name = "BlueAew", Faction = Faction.Blue, Model = roster["E-3 Sentry"],
                        Start = new Vec3(200_000, 200_000, 8_000), Count = 1 },
                new() { Name = "BlueTanker", Faction = Faction.Blue, Model = roster["KC-135R Stratotanker"],
                        Start = new Vec3(200_000, 206_000, 8_000), Count = 1 },
            ],
        }.WithMissileCatalog(TestData.MissileCatalog()).Build();

        var aew = sim.Aircraft.Single(x => x.Model.Name == "E-3 Sentry");
        aew.Fuel = 4_000; // below the E-3's distance-aware bingo (reserve alone is 5 000)
        var pilot = sim.GetPilot(aew.Id)!;

        for (var i = 0; i < 100; i++) sim.Tick(Tick);

        Assert.Equal(PilotState.Rtb, pilot.State);
    }

    // --------------------------------------------------------------------------------
    // The refueling step's guards (fast - pure state, no ticks).
    // --------------------------------------------------------------------------------

    /// <summary>
    /// One pump, shared: two receivers inside the envelope each take half the rate per
    /// tick (the rate is shared evenly, not doubled), a receiver outside the envelope and
    /// an enemy receiver take nothing, and the tanker's fuel falls by exactly what the two
    /// receivers gained. The transfer sequence is a pure function of the battle state (the
    /// aircraft list's stable order) - no RNG.
    /// </summary>
    [Fact]
    public void Refueling_Step_Shares_One_Pump_Between_Receivers_In_The_Envelope()
    {
        var (sim, tanker, near, nearCapped, far, enemy) = BuildStepFixture();

        Refueling.Step(sim, Tick); // 30 kg/s x 0.1 s = 3 kg, split 1.5 / 1.5 between two receivers

        Assert.Equal(1_001.5, near.Fuel);       // 1000 + half the tick's rate
        Assert.Equal(3_000.0, nearCapped.Fuel); // 2999 + its 1 kg of headroom (capped at capacity)
        Assert.Equal(1_000.0, far.Fuel);        // 500 m out - beyond the 150 m envelope
        Assert.Equal(1_000.0, enemy.Fuel);      // a different faction never receives
        Assert.Equal(19_997.5, tanker.Fuel);    // 20000 - 1.5 - 1.0
    }

    /// <summary>
    /// The tanker's own reserve stays: a tanker at its reserve has nothing offloadable, so
    /// it offloads nothing even with a receiver inside the envelope (it never offloads
    /// itself into bingo).
    /// </summary>
    [Fact]
    public void Refueling_Step_Never_Offloads_The_Tankers_Own_Reserve()
    {
        var (sim, tanker, near, _, _, _) = BuildStepFixture();
        tanker.Fuel = tanker.Model.FuelReserve; // exactly at the reserve - nothing offloadable
        var nearBefore = near.Fuel;
        var tankerBefore = tanker.Fuel;

        Refueling.Step(sim, Tick);

        Assert.Equal(nearBefore, near.Fuel);
        Assert.Equal(tankerBefore, tanker.Fuel);
    }

    /// <summary>
    /// The receiver's headroom caps the transfer exactly at capacity: a receiver one step
    /// from full takes only what it can hold (never over capacity), and once full it stops
    /// taking - the tanker's offloadable fuel is preserved for the next receiver.
    /// </summary>
    [Fact]
    public void Refueling_Step_Clamps_A_Receiver_Exactly_At_Capacity()
    {
        var sim = SimFixture.NewSim();
        var tankerModel = Roster.Value["KC-135R Stratotanker"];
        var f16 = Roster.Value["F-16 Fighting Falcon"];
        var tanker = SimFixture.NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            model: tankerModel, fuel: 20_000);
        var receiver = SimFixture.NewAircraft(sim, Faction.Blue, new Vec3(20_050, 20_000, 8_000),
            model: f16, fuel: f16.FuelCapacity - 0.1); // 0.1 kg of headroom
        sim.Aircraft.Add(tanker);
        sim.Aircraft.Add(receiver);

        for (var i = 0; i < 50; i++) Refueling.Step(sim, Tick);

        // Landed at capacity (to within floating-point noise) and never above it.
        Assert.InRange(receiver.Fuel, f16.FuelCapacity - 1e-6, f16.FuelCapacity + 1e-6);
        // The tanker gave up only the receiver's 0.1 kg of headroom - the rest stayed.
        Assert.InRange(tanker.Fuel, 20_000 - 0.1 - 1e-6, 20_000 + 1e-6);
    }

    /// <summary>
    /// The determinism twin: two independent builds of the refueling fixture (same seed)
    /// produce the same fuel, position, and state tick for tick - the refueling step and
    /// the diversion/approach machinery are a pure function of the battle state (no RNG),
    /// so a battle with tankers is exactly as deterministic as one without.
    /// </summary>
    [Fact]
    public void Refueling_Transfer_Is_Deterministic()
    {
        // The twin runs the dash-in fixture twice and compares the fuel/state/position
        // tracks tick for tick (1000 s - the diversion, the approach, the transfer, and
        // the resume: the whole refueling path, which must be a pure function of the
        // battle state with no RNG draw).
        static List<string> Run()
        {
            var (sim, jet, tanker, pilot) = BuildTopOffFixtureCore();
            var lines = new List<string>();
            for (var i = 0; i < 10_000; i++)
            {
                sim.Tick(Tick);
                lines.Add($"{jet.Fuel:0.000}|{tanker.Fuel:0.000}|{pilot.State}|" +
                    $"{jet.Pos.X:0.0},{jet.Pos.Y:0.0},{jet.Pos.Z:0.0}");
            }
            return lines;
        }

        Assert.Equal(Run(), Run());
    }

    // --------------------------------------------------------------------------------
    // The long-horizon behaviours (Slow - the racetrack and the full top-off sequence).
    // --------------------------------------------------------------------------------

    /// <summary>
    /// The tanker flies a racetrack, not a loiter circle, and holds its cruise speed
    /// through it: straight legs at the computed level-flight floor joined by 180° turns
    /// at the computed turn floor. The measured contract (seed 1003, KC-135R at 200 m/s):
    /// the speed holds 200 +/- 2 m/s across <i>both</i> the legs and the turns (the flat
    /// cruise figure bled the tanker to a stall; the computed floor holds whatever speed
    /// the track flies), the altitude holds level, and the heading completes 180° turns
    /// (a continuous circle would turn far more; a straight leg would turn none).
    /// </summary>
    [Fact]
    [Trait("Category", "Slow")]
    public void Tanker_Holds_Speed_And_Flies_A_Racetrack()
    {
        var roster = Roster.Value;
        var sim = new Scenario
        {
            Name = "racetrack",
            Era = Era.Modern,
            Area = BattleArea.ForEra(Era.Modern, 400_000),
            Seed = Seed,
            Squadrons =
            [
                new() { Name = "BlueTanker", Faction = Faction.Blue, Model = roster["KC-135R Stratotanker"],
                        Start = new Vec3(200_000, 206_000, 8_000), Count = 1 },
            ],
        }.WithMissileCatalog(TestData.MissileCatalog()).Build();

        var tanker = sim.Aircraft.Single(x => x.Model.Name == "KC-135R Stratotanker");
        tanker.Speed = 200.0; // the tanker's on-track cruise (Build's 300 is above its maxSpeed)

        var minSpeed = double.MaxValue;
        var maxSpeed = double.MinValue;
        var minAlt = double.MaxValue;
        var maxAlt = double.MinValue;
        var headingTravel = 0.0;
        var prevHeading = double.NaN;
        for (var i = 0; i < 6_000 && !sim.BattleOver; i++) // 600 s - two full 180° turns
        {
            sim.Tick(Tick);
            minSpeed = Math.Min(minSpeed, tanker.Airspeed);
            maxSpeed = Math.Max(maxSpeed, tanker.Airspeed);
            minAlt = Math.Min(minAlt, tanker.Altitude);
            maxAlt = Math.Max(maxAlt, tanker.Altitude);
            if (!double.IsNaN(prevHeading))
                headingTravel += Math.Abs(MathUtil.WrapAngle(tanker.Heading - prevHeading));
            prevHeading = tanker.Heading;
        }

        // The speed holds through legs and turns alike (measured: 200.0 min/mean/max).
        Assert.InRange(minSpeed, 198.0, 202.0);
        Assert.InRange(maxSpeed, 198.0, 202.0);
        // Level track (the computed floor flies ClimbCommand = 0).
        Assert.InRange(minAlt, 7_800.0, 8_200.0);
        Assert.InRange(maxAlt, 7_800.0, 8_200.0);
        // At least one full 180° turn (π of heading travel) and not a continuous circle
        // (which would accumulate far more): a racetrack shuttles, a circle orbits.
        Assert.InRange(headingTravel, Math.PI - 0.1, 3.0 * Math.PI);
    }

    /// <summary>
    /// The full acceptance sequence, end to end on the measured dash-in fixture: a
    /// fuel-critical F-16 twelve kilometres astern of a cruising KC-135R diverts on the
    /// first ticks, closes the braking-curve dash, arrives matched at the hold point,
    /// holds station on the tanker's legs, tops the tank off to capacity, and resumes its
    /// Engage mission - conserving fuel throughout.
    /// <para>The milestone <i>times</i> are banded, not pinned exact: a leg-end turn can
    /// throw the receiver out of the envelope (the approach law re-intercepts and the
    /// top-off completes a turn later), so the absolute full-tank/resume times are a
    /// turn-phase artifact. The mechanism is what is pinned - prompt diversion, envelope
    /// arrival, full tank, prompt resume, the straight-leg hold geometry, and
    /// conservation - each a measured figure from the K1 bring-up trace (seed 1003),
    /// never a stochastic outcome.</para>
    /// </summary>
    [Fact]
    [Trait("Category", "Slow")]
    public void Fuel_Critical_Jet_Tops_Off_And_Resumes_Its_Mission()
    {
        // 1200 s - the measured sequence resumes at ~910 s; the window carries margin for
        // a turn-phase shift (an interrupted top-off completes a turn later).
        var (sim, jet, tanker, pilot) = BuildTopOffFixture(runTicks: 12_000, out var m);

        // --- The diversion fires on the first ticks (fuel 500 is far below bingo): the
        //     reaction gate delays it a couple of seconds (measured 2.2 s) ---
        Assert.NotNull(m.FirstDivert);
        Assert.InRange(m.FirstDivert!.Value, 1.0, 6.0);

        // --- The approach closes the 12 km dash (measured ~690 s on this fixture's
        //     re-intercept geometry) and the tank tops off to capacity. The full-tank
        //     time is turn-phase sensitive (an interrupted top-off lands a turn later),
        //     so it is banded against the entry, not pinned ---
        Assert.NotNull(m.FirstEnvelopeEntry);
        var entry = m.FirstEnvelopeEntry!.Value;
        Assert.InRange(entry, 400.0, 1000.0);
        Assert.NotNull(m.FirstFullTank);
        var full = m.FirstFullTank!.Value;
        Assert.InRange(full, entry, entry + 600.0);

        // --- The jet resumes its mission a couple of seconds after the tank is full (the
        //     exit logic is deterministic; measured 1.9 s) and never re-diverts: the tank
        //     is full and bingo is no longer a threat ---
        Assert.NotNull(m.ResumeTime);
        var resume = m.ResumeTime!.Value;
        Assert.InRange(resume, full, full + 30.0);
        Assert.Equal(PilotState.Engage, m.ResumeState);
        Assert.False(m.ReDiverted);
        Assert.Equal(PilotState.Engage, pilot.State);

        // --- Station-keeping on the legs: the jet holds the boom position inside the
        //     envelope, safe from the tanker, at a matched speed (measured hold geometry).
        //     A leg-end turn can throw it out - the hold samples are the straight-leg
        //     geometry, which is what the transfer runs on ---
        Assert.True(m.HoldCount > 0);
        Assert.InRange(m.HoldMinDist, 25.0, 60.0);
        Assert.InRange(m.HoldMeanDist, 60.0, 130.0);
        Assert.InRange(m.HoldMaxDist, 0.0, Tuning.Refueling.Envelope);
        Assert.InRange(m.HoldMinSpeedErr, 0.0, 6.0);
        Assert.InRange(m.HoldMaxSpeedErr, 0.0, 6.0);

        // --- Conservation: the transfer conserves fuel - the tanker's loss exceeds the
        //     jet's gain by exactly the combined burn over the transfer window (the
        //     pure-unit Refueling.Step tests pin the per-tick conservation exactly; this
        //     end-to-end check confirms the transfer dominates the burn, not the reverse) ---
        Assert.True(m.JetGain >= 2_000);
        Assert.True(m.ConservationGap > 0);
        Assert.True(m.ConservationGap < 0.5 * m.JetGain);

        // --- The jet topped off to capacity and the tanker is measurably offloaded ---
        Assert.True(jet.Alive);
        Assert.True(m.TankerFuelAtFull < tanker.Model.FuelCapacity - 2_000);
    }

    /// <summary>The measured milestones of the top-off sequence (all sim seconds).</summary>
    private sealed record TopOffMetrics(
        double? FirstDivert, double? FirstEnvelopeEntry, double? FirstFullTank,
        double? ResumeTime, PilotState? ResumeState, bool ReDiverted,
        int HoldCount, double HoldMinDist, double HoldMeanDist, double HoldMaxDist,
        double HoldMinSpeedErr, double HoldMaxSpeedErr,
        double JetGain, double ConservationGap, double TankerFuelAtFull);

    // --------------------------------------------------------------------------------
    // Fixtures.
    // --------------------------------------------------------------------------------

    /// <summary>
    /// Builds the diversion fixture: a fuel-critical F-16 under an Engage order with a
    /// tanker at <paramref name="tankerDistance"/> north of it. The jet starts at the map
    /// centre; the tanker sits on the same heading axis so the diversion geometry is clean.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Jet, Aircraft Tanker, Pilot Pilot)
        BuildDiversionFixture(double tankerDistance, double jetFuel)
    {
        var roster = Roster.Value;
        var sim = new Scenario
        {
            Name = "diversion",
            Era = Era.Modern,
            Area = BattleArea.ForEra(Era.Modern, 400_000),
            Seed = Seed,
            Squadrons =
            [
                new() { Name = "BlueTanker", Faction = Faction.Blue, Model = roster["KC-135R Stratotanker"],
                        Start = new Vec3(200_000, 206_000, 8_000), Count = 1 },
                new() { Name = "BlueCap", Faction = Faction.Blue, Model = roster["F-16 Fighting Falcon"],
                        Start = new Vec3(200_000, 200_000, 8_000),
                        Order = new SquadronOrder { Kind = OrderKind.Engage, Point = new Vec3(200_000, 300_000, 8_000) },
                        Count = 1 },
            ],
        }.WithMissileCatalog(TestData.MissileCatalog()).Build();

        var tanker = sim.Aircraft.Single(x => x.Model.Name == "KC-135R Stratotanker");
        var jet = sim.Aircraft.Single(x => x.Model.Name == "F-16 Fighting Falcon");
        // Place the tanker at the requested distance north of the jet (the fixture's
        // default 6 km is inside the diversion range; 190 km is outside it).
        tanker.Pos = new Vec3(200_000, 200_000 + tankerDistance, 8_000);
        tanker.PrevPos = tanker.Pos;
        jet.Fuel = jetFuel;
        return (sim, jet, tanker, sim.GetPilot(jet.Id)!);
    }

    /// <summary>
    /// Builds the <see cref="Refueling.Step"/> guard fixture on a bare sim: a tanker with
    /// 12 t of offloadable fuel, two friendly receivers inside the envelope (one with
    /// plenty of headroom, one one kilogram from full), one friendly receiver outside it,
    /// and one enemy receiver inside it.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Tanker, Aircraft Near, Aircraft NearCapped,
        Aircraft Far, Aircraft Enemy) BuildStepFixture()
    {
        var sim = SimFixture.NewSim();
        var tankerModel = Roster.Value["KC-135R Stratotanker"];
        var f16 = Roster.Value["F-16 Fighting Falcon"];
        var centre = new Vec3(20_000, 20_000, 8_000);
        var tanker = SimFixture.NewAircraft(sim, Faction.Blue, centre, model: tankerModel, fuel: 20_000);
        var near = SimFixture.NewAircraft(sim, Faction.Blue, centre + new Vec3(50, 0, 0),
            model: f16, fuel: 1_000);
        var nearCapped = SimFixture.NewAircraft(sim, Faction.Blue, centre + new Vec3(60, 0, 0),
            model: f16, fuel: f16.FuelCapacity - 1);
        var far = SimFixture.NewAircraft(sim, Faction.Blue, centre + new Vec3(500, 0, 0),
            model: f16, fuel: 1_000);
        var enemy = SimFixture.NewAircraft(sim, Faction.Red, centre + new Vec3(55, 0, 0),
            model: f16, fuel: 1_000);
        sim.Aircraft.Add(tanker);
        sim.Aircraft.Add(near);
        sim.Aircraft.Add(nearCapped);
        sim.Aircraft.Add(far);
        sim.Aircraft.Add(enemy);
        return (sim, tanker, near, nearCapped, far, enemy);
    }

    /// <summary>
    /// Builds the measured dash-in top-off fixture (the K1 bring-up trace) without running
    /// it: a KC-135R cruising its 200 m/s track and an F-16 twelve kilometres astern on the
    /// same heading, fuel 500 (far below bingo), under an Engage order. The caller runs the
    /// ticks - <see cref="BuildTopOffFixture"/> runs the measured loop, the determinism
    /// twin runs its own.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Jet, Aircraft Tanker, Pilot Pilot)
        BuildTopOffFixtureCore()
    {
        var roster = Roster.Value;
        var sim = new Scenario
        {
            Name = "top-off",
            Era = Era.Modern,
            Area = BattleArea.ForEra(Era.Modern, 400_000),
            Seed = Seed,
            Squadrons =
            [
                new() { Name = "BlueTanker", Faction = Faction.Blue, Model = roster["KC-135R Stratotanker"],
                        Start = new Vec3(200_000, 206_000, 8_000), Count = 1 },
                new() { Name = "BlueCap", Faction = Faction.Blue, Model = roster["F-16 Fighting Falcon"],
                        Start = new Vec3(200_000, 200_000, 8_000),
                        Order = new SquadronOrder { Kind = OrderKind.Engage, Point = new Vec3(200_000, 300_000, 8_000) },
                        Count = 1 },
            ],
        }.WithMissileCatalog(TestData.MissileCatalog()).Build();

        var tanker = sim.Aircraft.Single(x => x.Model.Name == "KC-135R Stratotanker");
        var jet = sim.Aircraft.Single(x => x.Model.Name == "F-16 Fighting Falcon");
        var pilot = sim.GetPilot(jet.Id)!;

        // The dash-in geometry: the jet twelve kilometres astern on the tanker's heading,
        // aligned, fuel-critical; the tanker at its on-track cruise (Build's 300 m/s is
        // above the KC-135's own maxSpeed - an artifact, not a tanker on track).
        var fwdAtBuild = Vec3.FromHeading(tanker.Heading);
        jet.Pos = tanker.Pos - fwdAtBuild * 12_000;
        jet.PrevPos = jet.Pos;
        jet.Heading = tanker.Heading;
        jet.Fuel = 500;
        tanker.Speed = 200.0;

        return (sim, jet, tanker, pilot);
    }

    /// <summary>
    /// Runs the dash-in fixture for <paramref name="runTicks"/> and gathers the milestone
    /// times, the hold geometry, and the conservation window into <paramref name="metrics"/>.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Jet, Aircraft Tanker, Pilot Pilot)
        BuildTopOffFixture(int runTicks, out TopOffMetrics metrics)
    {
        var (sim, jet, tanker, pilot) = BuildTopOffFixtureCore();

        var jetFuelAtEntry = double.NaN;
        var tankerFuelAtEntry = double.NaN;
        var jetFuelAtFull = double.NaN;
        var tankerFuelAtFull = double.NaN;
        double? firstDivert = null, firstEnvelope = null, firstFull = null, resumeTime = null;
        PilotState? resumeState = null;
        var reDiverted = false;
        var holdDists = new List<double>();
        var holdSpdErr = new List<double>();
        var prevHdg = double.NaN;

        for (var i = 0; i < runTicks && !sim.BattleOver; i++)
        {
            sim.Tick(Tick);
            var dist = jet.DistanceTo(tanker.Pos);
            if (firstDivert is null && pilot.State == PilotState.Refuel) firstDivert = sim.Time;
            if (firstEnvelope is null && pilot.State == PilotState.Refuel && dist <= Tuning.Refueling.Envelope)
            {
                firstEnvelope = sim.Time;
                jetFuelAtEntry = jet.Fuel;
                tankerFuelAtEntry = tanker.Fuel;
            }
            if (firstFull is null && jet.Fuel >= jet.Model.FuelCapacity - 1)
            {
                firstFull = sim.Time;
                jetFuelAtFull = jet.Fuel;
                tankerFuelAtFull = tanker.Fuel;
            }
            if (firstFull is not null && pilot.State != PilotState.Refuel && resumeTime is null)
            {
                resumeTime = sim.Time;
                resumeState = pilot.State;
            }
            if (resumeTime is not null && pilot.State == PilotState.Refuel) reDiverted = true;

            var hdgDelta = double.IsNaN(prevHdg) ? 0.0 : Math.Abs(MathUtil.WrapAngle(tanker.Heading - prevHdg));
            var straightLeg = hdgDelta < 1e-4;
            prevHdg = tanker.Heading;
            if (pilot.State == PilotState.Refuel && dist <= Tuning.Refueling.Envelope && straightLeg)
            {
                holdDists.Add(dist);
                holdSpdErr.Add(jet.Airspeed - tanker.Airspeed);
            }
        }

        var jetGain = double.IsNaN(jetFuelAtFull) ? 0 : jetFuelAtFull - jetFuelAtEntry;
        var tankerLoss = double.IsNaN(tankerFuelAtFull) ? 0 : tankerFuelAtEntry - tankerFuelAtFull;
        metrics = new TopOffMetrics(
            firstDivert, firstEnvelope, firstFull, resumeTime, resumeState, reDiverted,
            holdDists.Count,
            holdDists.Count > 0 ? holdDists.Min() : double.NaN,
            holdDists.Count > 0 ? holdDists.Average() : double.NaN,
            holdDists.Count > 0 ? holdDists.Max() : double.NaN,
            holdSpdErr.Count > 0 ? holdSpdErr.Min() : double.NaN,
            holdSpdErr.Count > 0 ? holdSpdErr.Max() : double.NaN,
            jetGain, tankerLoss - jetGain,
            double.IsNaN(tankerFuelAtFull) ? 0 : tankerFuelAtFull);

        return (sim, jet, tanker, pilot);
    }
}