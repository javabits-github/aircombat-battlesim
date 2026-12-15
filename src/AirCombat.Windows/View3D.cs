using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AirCombat.Windows;

/// <summary>
/// The W4 3D chase view (phase 1 of the shared 3D-view concept, <c>frontend-shared-core.md</c>
/// section 3D view): an external chase camera on the player's jet over a procedural terrain
/// patch, with procedural jet models for the honest contact picture and tracer / missile
/// streaks. Everything it draws comes from the <see cref="ViewFrame"/> the shared library
/// assembled - the renderer is pure pixels (the no-asset-pipeline convention: procedural
/// geometry, <c>BasicEffect</c> vertex colors, no content builds, no textures).
///
/// <para><b>Honest sensing holds at the pixel level:</b> the camera rides the player's own
/// jet, the contact darts are the jet's own picture (<see cref="Aircraft.Contacts"/> via the
/// frame - never a god-view track), and the labels the frame carries are the HUD's. The one
/// convention beyond the tactical picture is physical: gun tracers and missile plumes within
/// <see cref="VisualRadius"/> of the player draw as streaks - what the eye (or a smoke trail)
/// would physically show, not a track feed; the tactical picture stays strictly the sensor's.</para>
///
/// <para><b>Coordinates:</b> the sim is right-handed (X = east, Y = north, Z = up, heading 0 =
/// north clockwise); MonoGame is left-handed with +Y up and +Z forward. The mapping is
/// <c>(simX, simY, simZ) -> (mgX = east, mgY = up, mgZ = north)</c>, so north is "into the
/// screen" and east is "right" - the chase camera looks where the jet flies. Roll sign: the
/// sim's + roll is right-wing-down; the basis below swings the right wing toward -up with +
/// roll (verified against the level-flight case: a 90° roll points the right wing straight
/// down and the canopy to the right - this host cannot render, so the sign is pinned by the
/// derivation in <see cref="JetBasis"/>).</para>
/// </summary>
internal sealed class View3D : IDisposable
{
    // --- The picture's constants ---------------------------------------------------------------

    /// <summary>The sky the view clears to (also the haze the terrain patch fades into).</summary>
    public static readonly Color SkyColor = new(126, 168, 210);

    private const int PatchCells = 48;          // terrain patch: 48 x 48 cells ...
    private const double CellSize = 1_000.0;    // ... 1 km per cell -> a 48 km patch around the camera
    private const double VisualRadius = 10_000.0; // tracers / missiles within this range draw (physical visibility)
    private const double DartRadius = 18.0;     // the contact dart's half-size (m) - a readable dot at a few km
    private const float FieldOfView = 1.05f;    // ~60 degrees
    private const float NearPlane = 2.0f;
    private const float FarPlane = 40_000.0f;   // covers the patch (24 km out) with margin

    private static readonly Color JetBlue = new(120, 150, 200);
    private static readonly Color JetRed = new(200, 120, 110);
    private static readonly Color Canopy = new(170, 200, 235);
    private static readonly Color TracerBlue = new(170, 210, 255);
    private static readonly Color TracerRed = new(255, 180, 130);
    private static readonly Color MissileStreak = new(255, 235, 200);
    private static readonly Color HostileMark = new(255, 90, 90);
    private static readonly Color FriendlyMark = new(110, 200, 255);
    private static readonly Color UnknownMark = new(255, 200, 90);
    private static readonly Color NeutralMark = new(235, 235, 235);

    // --- The device state -----------------------------------------------------------------------

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;

    private readonly VertexBuffer _terrainBuffer;   // rebuilt when the patch origin moves (world-anchored)
    private readonly IndexBuffer _terrainIndices;   // static: the patch's triangle topology never changes
    private readonly VertexPositionColor[] _terrainVerts;

    private readonly VertexBuffer _modelBuffer;     // rebuilt every frame: the jet + the contact darts
    private readonly VertexPositionColor[] _modelVerts;
    private readonly List<(Vector3 Local, float Shade, bool Canopy)> _jetModel = new(); // the procedural airframe (local space)

    private readonly VertexBuffer _streakBuffer;    // rebuilt every frame: tracers / missiles in view
    private readonly VertexPositionColor[] _streakVerts;

    private double _patchOriginX = double.NaN;      // the snapped patch origin (NaN = never built)
    private double _patchOriginY;
    private bool _terrainBuilt;

    public View3D(GraphicsDevice device)
    {
        _device = device;
        _effect = new BasicEffect(device)
        {
            VertexColorEnabled = true, // the picture is vertex colors only (no textures, no lights)
            LightingEnabled = false,
            TextureEnabled = false,
        };

        var terrainCount = (PatchCells + 1) * (PatchCells + 1);
        _terrainVerts = new VertexPositionColor[terrainCount];
        _terrainBuffer = new VertexBuffer(device, typeof(VertexPositionColor), terrainCount, BufferUsage.WriteOnly);
        _terrainIndices = new IndexBuffer(device, IndexElementSize.SixteenBits, PatchCells * PatchCells * 6, BufferUsage.WriteOnly);
        _terrainIndices.SetData(BuildTerrainIndices());

        _modelVerts = new VertexPositionColor[4096]; // the jet (48 verts) + darts; plenty of headroom
        _modelBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _modelVerts.Length, BufferUsage.WriteOnly);
        BuildJetModel();

        _streakVerts = new VertexPositionColor[512];
        _streakBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _streakVerts.Length, BufferUsage.WriteOnly);
    }

    // --- The frame ------------------------------------------------------------------------------

    /// <summary>
    /// Draws one 3D frame: <paramref name="frame"/>'s honest picture from
    /// <paramref name="cameraPos"/> looking at <paramref name="cameraLookAt"/> (the shared
    /// chase camera's state, sim coordinates), over <paramref name="sim"/>'s terrain, with the
    /// player jet in <paramref name="playerFaction"/>'s colors.
    /// </summary>
    public void Draw(ViewFrame frame, Vec3 cameraPos, Vec3 cameraLookAt, BattleSimulation sim, Faction playerFaction, float aspectRatio)
    {
        var view = Matrix.CreateLookAt(ToMG(cameraPos), ToMG(cameraLookAt), new Vector3(0, 1, 0));
        var projection = Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, NearPlane, FarPlane);

        _effect.View = view;
        _effect.Projection = projection;
        _effect.World = Matrix.Identity; // every buffer carries world-space vertices

        EnsureTerrain(sim, cameraPos);

        var modelCount = BuildModels(frame, playerFaction);
        var streakCount = BuildStreaks(sim, frame.PlayerPos);

        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();

            // The terrain patch (the big one first).
            _device.SetVertexBuffer(_terrainBuffer);
            _device.Indices = _terrainIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, PatchCells * PatchCells * 2);

            // The jet + the contact darts.
            if (modelCount > 0)
            {
                _modelBuffer.SetData(_modelVerts, 0, modelCount);
                _device.SetVertexBuffer(_modelBuffer);
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, modelCount / 3);
            }

            // The tracer / missile streaks.
            if (streakCount > 0)
            {
                _streakBuffer.SetData(_streakVerts, 0, streakCount);
                _device.SetVertexBuffer(_streakBuffer);
                _device.DrawPrimitives(PrimitiveType.LineList, 0, streakCount / 2);
            }
        }
    }

    // --- The terrain patch ----------------------------------------------------------------------

    /// <summary>
    /// (Re)builds the terrain patch when the camera's snapped origin moves a cell: the patch is
    /// world-anchored (vertices at absolute grid points, so it never jitters against the camera),
    /// centered on the camera's cell, sampled from the sim's own terrain model (the authoritative
    /// ground - <see cref="ITerrain.HeightAt"/>, the same bilinear math the physics rides), and
    /// colored with the shared elevation ramp. The patch edge fades into the sky color: at
    /// altitude the patch ends inside the view, and the fade reads as haze instead of a hard
    /// edge against the clear.
    /// </summary>
    private void EnsureTerrain(BattleSimulation sim, Vec3 cameraPos)
    {
        var ox = Math.Floor(cameraPos.X / CellSize) * CellSize;
        var oy = Math.Floor(cameraPos.Y / CellSize) * CellSize;
        if (_terrainBuilt && ox == _patchOriginX && oy == _patchOriginY)
        {
            return; // the patch already covers the camera's cell
        }

        _patchOriginX = ox;
        _patchOriginY = oy;
        _terrainBuilt = true;

        var terrain = sim.Area.Terrain;
        var half = PatchCells / 2;
        var sky = SkyColor.ToVector3();
        var i = 0;
        for (var j = 0; j <= PatchCells; j++)
        {
            var y = oy + j * CellSize;
            for (var c = 0; c <= PatchCells; c++)
            {
                var x = ox + c * CellSize;
                var h = terrain.HeightAt(x, y);
                var (r, g, b) = TerrainPalette.ColorAt(h);

                // The edge fade: Chebyshev distance from the patch center, squared for a soft knee.
                var d = Math.Max(Math.Abs(c - half), Math.Abs(j - half)) / (double)half;
                var f = (float)(d * d);
                var color = new Color(
                    (byte)(r + (sky.X - r) * f),
                    (byte)(g + (sky.Y - g) * f),
                    (byte)(b + (sky.Z - b) * f));

                // The sim's (east, north, up) -> MonoGame's (east, up, north).
                _terrainVerts[i++] = new VertexPositionColor(new Vector3((float)x, (float)h, (float)y), color);
            }
        }

        _terrainBuffer.SetData(_terrainVerts);
    }

    private static short[] BuildTerrainIndices()
    {
        var indices = new short[PatchCells * PatchCells * 6];
        var k = 0;
        for (var j = 0; j < PatchCells; j++)
        {
            for (var c = 0; c < PatchCells; c++)
            {
                var v0 = j * (PatchCells + 1) + c;
                var v1 = v0 + 1;
                var v2 = v0 + PatchCells + 1;
                var v3 = v2 + 1;
                indices[k++] = (short)v0;
                indices[k++] = (short)v2;
                indices[k++] = (short)v1;
                indices[k++] = (short)v1;
                indices[k++] = (short)v2;
                indices[k++] = (short)v3;
            }
        }

        return indices;
    }

    // --- The models (the jet + the contact darts) --------------------------------------------------

    /// <summary>Fills the model buffer with the player's jet and one dart per honest contact;
    /// returns the vertex count. The jet is the procedural airframe (built once, local space)
    /// placed by the frame's attitude; the darts are fixed-size octahedra colored by the
    /// identification the track carries - the picture's own labels ride the frame, phase 1
    /// draws no text in 3D.</summary>
    private int BuildModels(ViewFrame frame, Faction playerFaction)
    {
        var count = AppendJet(0, frame, playerFaction);

        foreach (var contact in frame.Contacts)
        {
            if (count + DartVertices > _modelVerts.Length)
            {
                break; // the buffer is full: the picture outranks the tail of the track list
            }

            count = AppendDart(count, contact);
        }

        return count;
    }

    private const int DartVertices = 24; // the octahedron: 8 triangles x 3 vertices

    private int AppendJet(int start, ViewFrame frame, Faction playerFaction)
    {
        var (right, up, forward) = JetBasis(frame.HeadingRad, frame.PitchRad, frame.RollRad);
        var origin = ToMG(frame.PlayerPos);
        var body = FactionColor(playerFaction);

        foreach (var (local, shade, canopy) in _jetModel)
        {
            var world = origin + right * local.X + up * local.Y + forward * local.Z;
            var color = canopy ? Canopy : Scale(body, shade);
            _modelVerts[start++] = new VertexPositionColor(world, color);
        }

        return start;
    }

    private int AppendDart(int start, ViewContactFrame contact)
    {
        var color = IdentificationColor(contact.Identification);
        var center = ToMG(contact.Pos);
        var s = (float)DartRadius;

        // The octahedron: 6 vertices (the axes), 8 triangles. Fixed size - a readable dot at a
        // few km; phase 1 keeps it distance-independent (W5+ can scale marks by range).
        var px = center + new Vector3(s, 0, 0);
        var nx = center + new Vector3(-s, 0, 0);
        var py = center + new Vector3(0, s, 0);
        var ny = center + new Vector3(0, -s, 0);
        var pz = center + new Vector3(0, 0, s);
        var nz = center + new Vector3(0, 0, -s);

        foreach (var tri in new[]
                 {
                     (px, py, pz), (pz, py, nx), (nx, ny, pz), (pz, nx, ny),
                     (px, pz, py), (pz, nx, py), (nx, pz, ny), (pz, px, ny),
                 })
        {
            _modelVerts[start++] = new VertexPositionColor(tri.Item1, color);
            _modelVerts[start++] = new VertexPositionColor(tri.Item2, color);
            _modelVerts[start++] = new VertexPositionColor(tri.Item3, color);
        }

        return start;
    }

    // --- The streaks (tracers + missiles, physical visibility) --------------------------------------

    /// <summary>Tracer and missile streaks within <see cref="VisualRadius"/> of the player: a
    /// short line from the round's position back along its velocity (the burn / the plume's
    /// length), colored by faction (tracers) or warm white (missile plumes). A rendering
    /// convention for what the eye would physically show - not a track feed.</summary>
    private int BuildStreaks(BattleSimulation sim, Vec3 playerPos)
    {
        var count = 0;

        foreach (var bullet in sim.Bullets)
        {
            if (!bullet.Alive || count + 2 > _streakVerts.Length)
            {
                continue;
            }

            if ((bullet.Pos - playerPos).Length > VisualRadius)
            {
                continue;
            }

            var tail = bullet.Pos - bullet.Vel * 0.05; // ~50 m of burn at gun speed
            var color = bullet.Faction == Faction.Blue ? TracerBlue : TracerRed;
            _streakVerts[count++] = new VertexPositionColor(ToMG(bullet.Pos), color);
            _streakVerts[count++] = new VertexPositionColor(ToMG(tail), color);
        }

        foreach (var missile in sim.Missiles)
        {
            if (!missile.Alive || count + 2 > _streakVerts.Length)
            {
                continue;
            }

            if ((missile.Pos - playerPos).Length > VisualRadius)
            {
                continue;
            }

            var tail = missile.Pos - missile.Vel * 0.08; // a longer plume than a tracer's burn
            _streakVerts[count++] = new VertexPositionColor(ToMG(missile.Pos), MissileStreak);
            _streakVerts[count++] = new VertexPositionColor(ToMG(tail), MissileStreak);
        }

        return count;
    }

    // --- The procedural airframe ------------------------------------------------------------------

    /// <summary>Builds the jet model once: a diamond fuselage, swept wings, tail surfaces and a
    /// canopy in local space (+Z = nose, +Y = canopy up, +X = right wing - MonoGame's forward /
    /// up / right), each triangle with a fake-light shade (top surfaces bright, undersides dark)
    /// so the shape reads without a light rig.</summary>
    private void BuildJetModel()
    {
        // The fuselage diamond: nose, tail, and the four mid-ring points.
        var nose = new Vector3(0, 0, 7.5f);
        var tail = new Vector3(0, 0, -6.5f);
        var right = new Vector3(1.1f, 0, 0.5f);
        var left = new Vector3(-1.1f, 0, 0.5f);
        var top = new Vector3(0, 0.95f, 0.5f);
        var bottom = new Vector3(0, -0.75f, 0.5f);

        Tri(nose, top, right, 0.95f); // front, upper right
        Tri(nose, right, bottom, 0.6f); // front, lower right
        Tri(nose, bottom, left, 0.6f); // front, lower left
        Tri(nose, left, top, 0.85f); // front, upper left
        Tri(tail, top, right, 0.9f); // rear, upper right
        Tri(tail, right, bottom, 0.55f); // rear, lower right
        Tri(tail, bottom, left, 0.55f); // rear, lower left
        Tri(tail, left, top, 0.8f); // rear, upper left

        // The wings (slightly below the centerline, swept back).
        var wingRootF = new Vector3(0.9f, -0.15f, 1.8f);
        var wingTip = new Vector3(6.8f, -0.15f, -2.6f);
        var wingRootR = new Vector3(0.9f, -0.15f, -3.4f);
        Tri(wingRootF, wingTip, wingRootR, 0.8f);
        Tri(wingRootF, new Vector3(-wingTip.X, wingTip.Y, wingTip.Z), new Vector3(-wingRootR.X, wingRootR.Y, wingRootR.Z), 0.8f);

        // The tailplanes.
        var stabRootF = new Vector3(0.5f, -0.15f, -4.8f);
        var stabTip = new Vector3(2.9f, -0.15f, -6.8f);
        var stabRootR = new Vector3(0.5f, -0.15f, -6.4f);
        Tri(stabRootF, stabTip, stabRootR, 0.75f);
        Tri(stabRootF, new Vector3(-stabTip.X, stabTip.Y, stabTip.Z), new Vector3(-stabRootR.X, stabRootR.Y, stabRootR.Z), 0.75f);

        // The fin (flat, in the Y-Z plane; no culling, so both sides read).
        Tri(new Vector3(0, 0.4f, -4.6f), new Vector3(0, 0.4f, -6.9f), new Vector3(0, 3.1f, -6.9f), 0.9f);

        // The canopy (a small diamond on the spine; the whole canopy carries the canopy color).
        var canopyApex = new Vector3(0, 1.3f, 3.4f);
        var canopyLeft = new Vector3(-0.5f, 0.92f, 2.3f);
        var canopyRight = new Vector3(0.5f, 0.92f, 2.3f);
        var canopyRear = new Vector3(0, 0.95f, 4.4f);
        Tri(canopyApex, canopyLeft, canopyRight, 1.0f, true);
        Tri(canopyApex, canopyRight, canopyRear, 1.0f, true);
        Tri(canopyApex, canopyRear, canopyLeft, 1.0f, true);

        void Tri(Vector3 a, Vector3 b, Vector3 c, float shade, bool canopy = false)
        {
            _jetModel.Add((a, shade, canopy));
            _jetModel.Add((b, shade, canopy));
            _jetModel.Add((c, shade, canopy));
        }
    }

    // --- The orientation + color math -----------------------------------------------------------

    /// <summary>
    /// The jet's attitude as an MG-space basis. Sim space is right-handed (X = east, Y = north,
    /// Z = up); the forward vector rides heading (0 = north, clockwise) + pitch (+ = nose up),
    /// the level right wing is (cos h, -sin h, 0), and up = right x forward. Roll (+ = right
    /// wing down, the sim's Bank + RollAttitude convention) rotates both about the flight axis
    /// by Rodrigues' formula: right' = right cos r + (f x right) sin r, and f x right = -up, so
    /// + roll swings the right wing toward -up - right wing down, as the sim means it. The
    /// result maps to MG space (east, up, north).
    /// </summary>
    private static (Vector3 Right, Vector3 Up, Vector3 Forward) JetBasis(double heading, double pitch, double roll)
    {
        var cosPitch = Math.Cos(pitch);
        var forward = new Vec3(Math.Sin(heading) * cosPitch, Math.Sin(pitch), Math.Cos(heading) * cosPitch);
        var right = new Vec3(Math.Cos(heading), -Math.Sin(heading), 0);
        var up = Cross(right, forward); // east x north = up at heading 0, level

        var cosRoll = Math.Cos(roll);
        var sinRoll = Math.Sin(roll);
        var rolledRight = right * cosRoll + Cross(forward, right) * sinRoll; // f x r = -up: the wing drops with + roll
        var rolledUp = up * cosRoll + Cross(forward, up) * sinRoll;

        return (ToMG(rolledRight), ToMG(rolledUp), ToMG(forward));
    }

    private static Vec3 Cross(Vec3 a, Vec3 b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>The sim's (east, north, up) -> MonoGame's (east, up, north).</summary>
    private static Vector3 ToMG(Vec3 v) => new((float)v.X, (float)v.Z, (float)v.Y);

    private static Color FactionColor(Faction faction) => faction == Faction.Blue ? JetBlue : JetRed;

    private static Color IdentificationColor(Identification identification) => identification switch
    {
        Identification.Hostile => HostileMark,
        Identification.Friendly => FriendlyMark,
        Identification.Unknown => UnknownMark,
        Identification.Neutral => NeutralMark,
        _ => UnknownMark,
    };

    private static Color Scale(Color c, float shade) =>
        new((byte)(c.R * shade), (byte)(c.G * shade), (byte)(c.B * shade));

    public void Dispose()
    {
        _effect.Dispose();
        _terrainBuffer.Dispose();
        _terrainIndices.Dispose();
        _modelBuffer.Dispose();
        _streakBuffer.Dispose();
        GC.SuppressFinalize(this);
    }
}