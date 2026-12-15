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
/// screen" and east is "right" - the chase camera looks where the jet flies. The jet's attitude
/// basis (roll + = right-wing-down, canopy swings right; W6: the shared <see
/// cref="JetAttitude"/> owns the derivation, which corrected the W4 local copy's swapped Y/Z
/// forward) is mapped to MG space by <see cref="JetBasis"/>.</para>
///
/// <para><b>The two cameras (W6):</b> <see cref="Draw"/> is the external chase view (the world-up
/// camera, the W4 picture); <see cref="DrawCockpit"/> is the first-person view (the eye rides the
/// jet's attitude - the view rolls with the jet - over the procedural cockpit interior). Both
/// draw the same honest picture: the terrain patch, the contact darts, the streaks.</para>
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
    private const float CockpitNearPlane = 0.3f; // the cockpit geometry sits 0.5-1.6 m from the eye (W6)
    private const float FarPlane = 40_000.0f;   // covers the patch (24 km out) with margin
    private const int CockpitMaxVertices = 256; // the procedural interior (built once, local space)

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

    // The cockpit interior (W6): a fixed palette - the interior is the same airframe whichever
    // faction flies it (no per-faction tinting inside the cockpit).
    private static readonly Color CockpitPanel = new(40, 44, 52);
    private static readonly Color CockpitShell = new(52, 55, 64);
    private static readonly Color CockpitStrut = new(78, 82, 92);
    private static readonly Color CockpitStick = new(64, 66, 76);
    private static readonly Color MfdGlow = new(88, 155, 108);
    private static readonly Color HudGlass = new(128, 188, 198);

    // --- The device state -----------------------------------------------------------------------

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly RasterizerState _cullNone;   // both sides read: the flat panels + the cockpit interior (W6)

    private readonly VertexBuffer _terrainBuffer;   // rebuilt when the patch origin moves (world-anchored)
    private readonly IndexBuffer _terrainIndices;   // static: the patch's triangle topology never changes
    private readonly VertexPositionColor[] _terrainVerts;

    private readonly VertexBuffer _modelBuffer;     // rebuilt every frame: the jet + the contact darts
    private readonly VertexPositionColor[] _modelVerts;
    private readonly List<(Vector3 Local, float Shade, bool Canopy)> _jetModel = new(); // the procedural airframe (local space)

    private readonly VertexBuffer _streakBuffer;    // rebuilt every frame: tracers / missiles in view
    private readonly VertexPositionColor[] _streakVerts;

    private readonly VertexBuffer _cockpitBuffer;   // built once (W6): the cockpit interior, jet-local space
    private readonly VertexPositionColor[] _cockpitVerts;
    private int _cockpitVertexCount;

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

        // Both sides read: the interior is open quads (panel, shelf, rails, consoles) and the W4
        // airframe is flat panels - the device default (CullCounterClockwiseFace) would eat half
        // of them depending on winding. The scene is small; the extra fill is noise. Set per
        // frame (a redundant set is a no-op) so any device state reset cannot lose it.
        _cullNone = new RasterizerState { CullMode = CullMode.None, FillMode = FillMode.Solid };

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

        _cockpitVerts = new VertexPositionColor[CockpitMaxVertices];
        _cockpitBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _cockpitVerts.Length, BufferUsage.WriteOnly);
        BuildCockpitModel();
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

        _device.RasterizerState = _cullNone; // both sides read (the W4 convention, now real)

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

    /// <summary>
    /// Draws one cockpit frame (W6 - the first-person view): the camera rides the jet's attitude
    /// (the shared <see cref="CockpitCamera"/>: the eye sits at <see
    /// cref="CockpitCamera.EyeOffsetLocal"/>, the sight line is the nose, the up axis is the
    /// canopy - the view rolls with the jet, the chase camera's world-up design aside), over the
    /// same terrain patch + honest contact darts + streaks the chase view draws. The player jet's
    /// exterior model is not drawn (the camera is inside it): the procedural cockpit interior
    /// takes its place - instrument panel, canopy bow + rails, consoles, stick + throttle - all
    /// jet-local geometry placed by the jet's world matrix (the basis maps local -> world; the
    /// buffer is built once, no per-frame rebuild). The near plane drops to <see
    /// cref="CockpitNearPlane"/> (the chase view's 2 m would clip the interior).
    /// </summary>
    public void DrawCockpit(ViewFrame frame, BattleSimulation sim, float aspectRatio)
    {
        var basis = JetAttitude.FromAngles(frame.HeadingRad, frame.PitchRad, frame.RollRad);
        var pose = CockpitCamera.Pose(frame.PlayerPos, frame.HeadingRad, frame.PitchRad, frame.RollRad);

        var eye = ToMG(pose.Position);
        var view = Matrix.CreateLookAt(eye, eye + ToMG(pose.Forward), ToMG(pose.Up));
        var projection = Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, CockpitNearPlane, FarPlane);

        _effect.View = view;
        _effect.Projection = projection;

        // The jet's world matrix: the basis vectors are the matrix's rows (MonoGame's row-vector
        // convention - Vector3.Transform(v, world) maps jet-local -> world), the last row the
        // jet's position. The interior's vertices are local; the world matrix places them.
        var r = ToMG(basis.Right);
        var u = ToMG(basis.Up);
        var f = ToMG(basis.Forward);
        var p = ToMG(frame.PlayerPos);
        var jetWorld = new Matrix(
            r.X, r.Y, r.Z, 0.0f,
            u.X, u.Y, u.Z, 0.0f,
            f.X, f.Y, f.Z, 0.0f,
            p.X, p.Y, p.Z, 1.0f);

        _device.RasterizerState = _cullNone; // both sides read (the interior is open quads)

        EnsureTerrain(sim, frame.PlayerPos); // the patch anchors on the jet (the camera rides it)

        var dartCount = BuildDarts(frame);
        var streakCount = BuildStreaks(sim, frame.PlayerPos);

        // The world-space geometry first (terrain, darts, streaks), then the interior under the
        // jet's world matrix - each group re-applies the pass with its own matrix (BasicEffect
        // pushes the matrices on Apply; the depth buffer sorts the rest).
        _effect.World = Matrix.Identity;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();

            _device.SetVertexBuffer(_terrainBuffer);
            _device.Indices = _terrainIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, PatchCells * PatchCells * 2);

            if (dartCount > 0)
            {
                _modelBuffer.SetData(_modelVerts, 0, dartCount);
                _device.SetVertexBuffer(_modelBuffer);
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, dartCount / 3);
            }

            if (streakCount > 0)
            {
                _streakBuffer.SetData(_streakVerts, 0, streakCount);
                _device.SetVertexBuffer(_streakBuffer);
                _device.DrawPrimitives(PrimitiveType.LineList, 0, streakCount / 2);
            }
        }

        _effect.World = jetWorld;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();

            _device.SetVertexBuffer(_cockpitBuffer);
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _cockpitVertexCount / 3);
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
        return AppendDarts(count, frame);
    }

    /// <summary>The darts alone (W6's cockpit view: the player jet's exterior is not drawn - the
    /// camera is inside it - so the contact picture stands on its own).</summary>
    private int BuildDarts(ViewFrame frame) => AppendDarts(0, frame);

    private int AppendDarts(int start, ViewFrame frame)
    {
        var count = start;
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

    // --- The cockpit interior (W6) -------------------------------------------------------------------------

    /// <summary>
    /// Builds the cockpit interior once, in jet-local space (+X = right, +Y = canopy up, +Z =
    /// nose - the same frame <see cref="JetBasis"/> maps): the instrument panel (tilted toward
    /// the pilot, three MFD screens + the HUD combing glass on it), the glareshield, the canopy
    /// bow + side rails, the side consoles with the stick (right) + throttle (left), and the
    /// floor. All open quads in a fixed palette (the no-asset-pipeline convention: no textures,
    /// no 3D text - the MFDs are glow rectangles, not readouts), drawn under the jet's world
    /// matrix. The eye sits at <see cref="CockpitCamera.EyeOffsetLocal"/> (0, 0.8, 3.0) - the
    /// panel reads at the bottom of the frame, the canopy bow above the sight line, the rails at
    /// the frame's edges.
    /// </summary>
    private void BuildCockpitModel()
    {
        var count = 0;

        // The instrument panel: tilted back toward the pilot (bottom edge farther forward).
        Quad(new Vector3(-0.55f, -0.30f, 4.60f), new Vector3(0.55f, -0.30f, 4.60f),
             new Vector3(0.55f, 0.35f, 4.30f), new Vector3(-0.55f, 0.35f, 4.30f), CockpitPanel);

        // The three MFD screens, sitting on the panel's tilt.
        Mfd(-0.48f, -0.16f);
        Mfd(-0.13f, 0.13f);
        Mfd(0.16f, 0.48f);

        // The HUD combing glass: the pale strip above the panel's center (the real HUD picture
        // stays on the HUD view - this is the glass it would project onto).
        Quad(new Vector3(-0.10f, 0.32f, 4.32f), new Vector3(0.10f, 0.32f, 4.32f),
             new Vector3(0.10f, 0.55f, 4.18f), new Vector3(-0.10f, 0.55f, 4.18f), HudGlass);

        // The glareshield: the shelf over the panel (shades the screens, reads as a dark band).
        Quad(new Vector3(-0.55f, 0.42f, 4.28f), new Vector3(0.55f, 0.42f, 4.28f),
             new Vector3(0.55f, 0.42f, 4.62f), new Vector3(-0.55f, 0.42f, 4.62f), CockpitPanel);

        // The canopy bow: the center strut (shelf to crown) + the two side bows.
        Quad(new Vector3(-0.03f, 0.42f, 4.30f), new Vector3(0.03f, 0.42f, 4.30f),
             new Vector3(0.03f, 1.32f, 4.05f), new Vector3(-0.03f, 1.32f, 4.05f), CockpitStrut);
        SideBow(0.52f);
        SideBow(-0.52f);

        // The canopy side rails: the sills running aft from the bow (they pass the eye and frame
        // the picture at the edges).
        SideRail(0.55f);
        SideRail(-0.55f);

        // The side consoles (top faces) + the stick (right) + the throttle (left).
        Console(0.50f, 0.80f);
        Console(-0.80f, -0.50f);
        Quad(new Vector3(0.395f, -0.38f, 3.45f), new Vector3(0.445f, -0.38f, 3.45f),
             new Vector3(0.445f, -0.02f, 3.52f), new Vector3(0.395f, -0.02f, 3.52f), CockpitStick);
        Quad(new Vector3(0.375f, -0.02f, 3.50f), new Vector3(0.465f, -0.02f, 3.50f),
             new Vector3(0.465f, 0.18f, 3.58f), new Vector3(0.375f, 0.18f, 3.58f), CockpitStick);
        Quad(new Vector3(-0.445f, -0.38f, 3.35f), new Vector3(-0.395f, -0.38f, 3.35f),
             new Vector3(-0.395f, -0.05f, 3.42f), new Vector3(-0.445f, -0.05f, 3.42f), CockpitStick);
        Quad(new Vector3(-0.465f, -0.05f, 3.40f), new Vector3(-0.375f, -0.05f, 3.40f),
             new Vector3(-0.375f, 0.12f, 3.46f), new Vector3(-0.465f, 0.12f, 3.46f), CockpitStick);

        // The floor (1.55 m below the eye - reads at the bottom of the frame).
        Quad(new Vector3(-0.60f, -0.80f, 2.20f), new Vector3(0.60f, -0.80f, 2.20f),
             new Vector3(0.60f, -0.80f, 4.60f), new Vector3(-0.60f, -0.80f, 4.60f), CockpitShell);

        _cockpitVertexCount = count;
        _cockpitBuffer.SetData(_cockpitVerts, 0, count);

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            _cockpitVerts[count++] = new VertexPositionColor(a, color);
            _cockpitVerts[count++] = new VertexPositionColor(b, color);
            _cockpitVerts[count++] = new VertexPositionColor(c, color);
            _cockpitVerts[count++] = new VertexPositionColor(a, color);
            _cockpitVerts[count++] = new VertexPositionColor(c, color);
            _cockpitVerts[count++] = new VertexPositionColor(d, color);
        }

        void Mfd(float x0, float x1) =>
            Quad(new Vector3(x0, -0.22f, 4.56f), new Vector3(x1, -0.22f, 4.56f),
                 new Vector3(x1, 0.27f, 4.26f), new Vector3(x0, 0.27f, 4.26f), MfdGlow);

        void SideBow(float xb)
        {
            var xt = xb + Math.Sign(xb) * 0.20f;
            Quad(new Vector3(xb - 0.02f, 0.42f, 4.28f), new Vector3(xb + 0.02f, 0.42f, 4.28f),
                 new Vector3(xt + 0.02f, 1.08f, 4.00f), new Vector3(xt - 0.02f, 1.08f, 4.00f),
                 CockpitStrut);
        }

        void SideRail(float x)
        {
            var o = Math.Sign(x) * 0.05f;
            Quad(new Vector3(x, 0.30f, 4.30f), new Vector3(x + o, 0.30f, 4.30f),
                 new Vector3(x + o * 2.4f, 0.48f, 2.30f), new Vector3(x + o * 1.4f, 0.48f, 2.30f),
                 CockpitStrut);
        }

        void Console(float x0, float x1) =>
            Quad(new Vector3(x0, -0.38f, 2.30f), new Vector3(x1, -0.38f, 2.30f),
                 new Vector3(x1, -0.38f, 4.55f), new Vector3(x0, -0.38f, 4.55f),
                 CockpitShell);
    }

    // --- The orientation + color math -----------------------------------------------------------

    /// <summary>
    /// The jet's attitude as an MG-space basis: the shared <see cref="JetAttitude"/> owns the
    /// derivation (W6 - one source for both views; it carries the corrected forward formula, the
    /// W4 local copy having had its Y and Z components swapped), and the mapping to MG space
    /// (east, up, north) is the platform's.
    /// </summary>
    private static (Vector3 Right, Vector3 Up, Vector3 Forward) JetBasis(double heading, double pitch, double roll)
    {
        var basis = JetAttitude.FromAngles(heading, pitch, roll);
        return (ToMG(basis.Right), ToMG(basis.Up), ToMG(basis.Forward));
    }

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
        _cullNone.Dispose();
        _terrainBuffer.Dispose();
        _terrainIndices.Dispose();
        _modelBuffer.Dispose();
        _streakBuffer.Dispose();
        _cockpitBuffer.Dispose();
        GC.SuppressFinalize(this);
    }
}