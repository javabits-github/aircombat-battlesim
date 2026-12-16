using System.Text;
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
/// geometry, <c>BasicEffect</c> lighting over vertex-color albedo (B1) + camera-anchored
/// vertex-color fog (B3) under a gradient sky dome + sun disk (B4), no content builds, no
/// textures).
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

    /// <summary>The sky the view clears to (the guard under the dome), the dome's horizon color
    /// (B4's gradient deepens from it to the zenith), and the fog's horizon target - distant
    /// geometry fades into the sky in its own direction (B4), so distance melts into the
    /// horizon.</summary>
    public static readonly Color SkyColor = new(126, 168, 210);

    private const int PatchCells = 48;          // terrain patch: 48 x 48 cells ...
    private const double CellSize = 1_000.0;    // ... 1 km per cell -> a 48 km patch around the camera
    private const double VisualRadius = 10_000.0; // tracers / missiles within this range draw (physical visibility)
    private const double DartRadius = 18.0;     // the contact dart's half-size (m) - a readable dot at a few km
    private const double FogFarM = PatchCells / 2 * CellSize; // B3: where the haze completes - the patch's half-extent (24 km)
    private const float FieldOfView = 1.05f;    // ~60 degrees
    private const float NearPlane = 2.0f;
    private const float CockpitNearPlane = 0.3f; // the cockpit geometry sits 0.5-1.6 m from the eye (W6)
    private const float FarPlane = 40_000.0f;   // covers the patch (24 km out) with margin
    private const int CockpitMaxVertices = 256; // the procedural interior (built once, local space)
    private const int CockpitGlowMaxVertices = 64; // the emissive screens + glass (built once, local space)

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

    // --- The light rig (B1): one fixed sun + a sky ambient ----------------------------------------
    //
    // BasicEffect carries only directional lights (no point/spot), so the rig is a single sun
    // (DirectionalLight0) + an ambient fill - the cockpit's "light at the eye" is the ambient,
    // there being no point light to hang at it. The sun direction and the colors are the named
    // tuning knobs; hand-verification judges them by eye (the plan's B6).

    /// <summary>The sun's direction <em>toward</em> the sun (unit vector): high, off the west-south.
    /// BasicEffect's <c>DirectionalLight.Direction</c> wants the opposite - the way the light
    /// travels, from the light toward the scene - so the rig feeds it <c>-SunDirection</c>.</summary>
    private static readonly Vector3 SunDirection = Vector3.Normalize(new Vector3(-0.45f, 0.77f, -0.45f));

    /// <summary>The sun's diffuse + specular color - warm daylight.</summary>
    private static readonly Vector3 SunColor = new(0.98f, 0.94f, 0.86f);

    /// <summary>The ambient sky fill - a cool blue that keeps shadowed faces (and the cockpit
    /// interior, which has no light of its own) readable instead of black.</summary>
    private static readonly Vector3 AmbientColor = new(0.28f, 0.31f, 0.40f);

    /// <summary>The material specular - a faint sheen so the jets read as solid without the
    /// terrain turning wet.</summary>
    private static readonly Vector3 Sheen = new(0.12f, 0.12f, 0.12f);

    // --- The sky (B4): the dome + the disk's named knobs (B6 grades them by eye) -------------------

    private const double SkyDomeRadius = 35_000.0; // ... inside the far plane (40 km) - never clipped
    private const int SkyDomeSegments = 32;        // around the horizon
    private const int SkyDomeRings = 16;           // zenith -> nadir
    private const int SunDiskSegments = 16;        // the disk's fan
    private const double SunDiskDistance = SkyDomeRadius * 0.9; // inside the dome shell, so the depth test keeps it in front
    private const float SunDiskAngularRadiusDeg = 1.5f;         // the disk's angular radius - a readable sun, not a pixel

    /// <summary>The zenith's deep blue - the gradient's top. The horizon stays
    /// <see cref="SkyColor"/> (the fog's horizon target), so the terrain/sky seam B3 hid stays
    /// hidden.</summary>
    private static readonly Color SkyZenith = new(62, 116, 190);

    /// <summary>The sun's core + glow - warm, against the cool sky.</summary>
    private static readonly Color SunCore = new(255, 250, 236);
    private static readonly Color SunGlow = new(255, 232, 186);

    // --- The device state -----------------------------------------------------------------------

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;        // B1's lit rig: one sun + sky ambient over the vertex-color albedo
    private readonly BasicEffect _unlitEffect;   // the emissive pass: streaks + the MFD screens / HUD glass draw at full color
    private readonly RasterizerState _cullNone;   // both sides read: the flat panels + the cockpit interior (W6)

    private readonly VertexBuffer _terrainBuffer;   // rebuilt when the patch origin moves (world-anchored)
    private readonly IndexBuffer _terrainIndices;   // static: the patch's triangle topology never changes
    private readonly VertexPositionColorNormal[] _terrainVerts;

    private readonly VertexBuffer _modelBuffer;     // rebuilt every frame: the jet + the contact darts
    private readonly VertexPositionColorNormal[] _modelVerts;
    private readonly List<(Vector3 Local, Vector3 Normal, bool Canopy)> _jetModel = new(); // the procedural airframe (local space + face normal)

    private readonly VertexBuffer _streakBuffer;    // rebuilt every frame: tracers / missiles in view
    private readonly VertexPositionColor[] _streakVerts;

    private readonly VertexBuffer _skyBuffer;       // built once (B4): the dome, camera-local space
    private readonly IndexBuffer _skyIndices;       // static: the dome's triangle topology never changes
    private readonly VertexPositionColor[] _skyVerts;

    private readonly VertexBuffer _sunBuffer;       // built once (B4): the sun disk fan, sun-plane-local space
    private readonly VertexPositionColor[] _sunVerts;

    private readonly VertexBuffer _cockpitBuffer;   // built once (W6): the cockpit interior, jet-local space
    private readonly VertexPositionColorNormal[] _cockpitVerts;
    private int _cockpitVertexCount;

    private readonly VertexBuffer _cockpitGlowBuffer; // built once (B1): the emissive screens + glass, jet-local space
    private readonly VertexPositionColor[] _cockpitGlowVerts;
    private int _cockpitGlowVertexCount;

    private double _patchOriginX = double.NaN;      // the snapped patch origin (NaN = never built)
    private double _patchOriginY;
    private bool _terrainBuilt;

    // --- Temporary diagnostics (2026-12-16): the "black terrain" flight report ----------------------
    //
    // The B6 hand-verification flight over venice-lagoon reported the terrain rendering black. The
    // CPU-side chain (palette -> character -> fog -> vertex colors; normals; the rig's constants;
    // the shader's light convention) verifies clean offline — every patch vertex computes sun-lit
    // — so the fault, if any, lives GPU-side. These flags write one diagnostics file per run
    // (view3d-diag.txt beside the exe) on the first frame of each view: which build the flight is
    // (the terrain type tells), the rig as configured, the exact vertex data the GPU receives, and
    // the device state. Removed once the fault is diagnosed.

    private bool _diagChaseWritten;
    private bool _diagCockpitWritten;
    private static bool _diagRunStarted;

    public View3D(GraphicsDevice device)
    {
        _device = device;
        // B1 lighting: one fixed sun (DirectionalLight0) + a sky ambient. BasicEffect carries only
        // directional lights (no point/spot), so the cockpit's "light at the eye" is the ambient
        // fill instead - the interior reads without the sun, and the sun still shapes the terrain
        // through the canopy. The properties are set directly (no EnableDefaultLighting - it would
        // install a three-light rig to narrow back down); lights 1/2 stay off, pinning the cheap
        // one-light shader path.
        _effect = new BasicEffect(device)
        {
            VertexColorEnabled = true, // the vertex color is the albedo; the sun + ambient light it
            LightingEnabled = true,
            TextureEnabled = false,
            DiffuseColor = Vector3.One, // the material albedo multiplier stays white (the color rides the vertices)
            SpecularColor = Sheen,
            SpecularPower = 24f,
            AmbientLightColor = AmbientColor,
        };
        _effect.DirectionalLight0.Enabled = true;
        _effect.DirectionalLight0.Direction = -SunDirection; // light travels from the sun toward the scene
        _effect.DirectionalLight0.DiffuseColor = SunColor;
        _effect.DirectionalLight0.SpecularColor = SunColor;
        _effect.DirectionalLight1.Enabled = false; // one sun, not the default three-light rig
        _effect.DirectionalLight2.Enabled = false;

        // The emissive pass: gun tracers / missile plumes / the MFD screens / the HUD combing
        // glass are self-lit - they draw at full vertex color, unlit (the lit rig's input layout
        // needs normals these line / screen buffers don't carry, and the screens would read as
        // muddy ambient-only albedo under the lights).
        _unlitEffect = new BasicEffect(device)
        {
            VertexColorEnabled = true,
            LightingEnabled = false,
            TextureEnabled = false,
        };

        // Both sides read: the interior is open quads (panel, shelf, rails, consoles) and the W4
        // airframe is flat panels - the device default (CullCounterClockwiseFace) would eat half
        // of them depending on winding. The scene is small; the extra fill is noise. Set per
        // frame (a redundant set is a no-op) so any device state reset cannot lose it.
        _cullNone = new RasterizerState { CullMode = CullMode.None, FillMode = FillMode.Solid };

        var terrainCount = (PatchCells + 1) * (PatchCells + 1);
        _terrainVerts = new VertexPositionColorNormal[terrainCount];
        _terrainBuffer = new VertexBuffer(device, typeof(VertexPositionColorNormal), terrainCount, BufferUsage.WriteOnly);
        _terrainIndices = new IndexBuffer(device, IndexElementSize.SixteenBits, PatchCells * PatchCells * 6, BufferUsage.WriteOnly);
        _terrainIndices.SetData(BuildTerrainIndices());

        _modelVerts = new VertexPositionColorNormal[4096]; // the jet (48 verts) + darts; plenty of headroom
        _modelBuffer = new VertexBuffer(device, typeof(VertexPositionColorNormal), _modelVerts.Length, BufferUsage.WriteOnly);
        BuildJetModel();

        _streakVerts = new VertexPositionColor[512];
        _streakBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _streakVerts.Length, BufferUsage.WriteOnly);

        var skyCount = (SkyDomeRings + 1) * (SkyDomeSegments + 1);
        _skyVerts = new VertexPositionColor[skyCount];
        _skyBuffer = new VertexBuffer(device, typeof(VertexPositionColor), skyCount, BufferUsage.WriteOnly);
        _skyIndices = new IndexBuffer(device, IndexElementSize.SixteenBits, SkyDomeRings * SkyDomeSegments * 6, BufferUsage.WriteOnly);
        _skyIndices.SetData(BuildSkyIndices());
        BuildSkyDome();

        _sunVerts = new VertexPositionColor[SunDiskSegments * 9]; // 3 verts x (core fan + 2 ring quads) per segment
        _sunBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _sunVerts.Length, BufferUsage.WriteOnly);
        BuildSunDisk();

        _cockpitVerts = new VertexPositionColorNormal[CockpitMaxVertices];
        _cockpitBuffer = new VertexBuffer(device, typeof(VertexPositionColorNormal), _cockpitVerts.Length, BufferUsage.WriteOnly);
        _cockpitGlowVerts = new VertexPositionColor[CockpitGlowMaxVertices];
        _cockpitGlowBuffer = new VertexBuffer(device, typeof(VertexPositionColor), _cockpitGlowVerts.Length, BufferUsage.WriteOnly);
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

        var modelCount = BuildModels(frame, playerFaction, cameraPos);
        var streakCount = BuildStreaks(sim, frame.PlayerPos, cameraPos);

        if (!_diagChaseWritten)
        {
            _diagChaseWritten = true;
            WriteDiagnostics("chase", sim, cameraPos, modelCount, streakCount, 0);
        }

        // The sky (B4) first: the dome + the sun disk are the background - unlit vertex colors
        // under everything; the depth buffer sorts the rest (the disk sits inside the dome
        // shell, so it stays in front of it). Each draw applies its pass: BasicEffect pushes
        // the matrices on Apply, and without it the device keeps the previous frame's shader -
        // the sky buffers carry no normals, so they cannot draw under the lit rig (or the HUD's
        // sprite shader) at all (the input layout would fail the shader's input signature).
        var cam = ToMG(cameraPos);
        _unlitEffect.View = view;
        _unlitEffect.Projection = projection;
        _unlitEffect.World = Matrix.CreateTranslation(cam);
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_skyBuffer);
            _device.Indices = _skyIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, SkyDomeRings * SkyDomeSegments * 2);
        }

        _unlitEffect.World = Matrix.CreateTranslation(cam + SunDirection * (float)SunDiskDistance);
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_sunBuffer);
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _sunVerts.Length / 3);
        }

        // The terrain patch first — on the unlit effect (B6 diagnostic build): the rig's sun +
        // ambient bake into its vertex colors (EnsureTerrain), so it draws at full color,
        // device-independent of the lighting permutation.
        _unlitEffect.View = view;
        _unlitEffect.Projection = projection;
        _unlitEffect.World = Matrix.Identity;
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_terrainBuffer);
            _device.Indices = _terrainIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, PatchCells * PatchCells * 2);
        }

        // The lit pass: the jet and the contact darts (the sun + ambient light the albedo).
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            if (modelCount > 0)
            {
                _modelBuffer.SetData(_modelVerts, 0, modelCount);
                _device.SetVertexBuffer(_modelBuffer);
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, modelCount / 3);
            }
        }

        // The unlit pass: the tracer / missile streaks are emissive - full vertex color, no lights.
        if (streakCount > 0)
        {
            _streakBuffer.SetData(_streakVerts, 0, streakCount);
            _unlitEffect.View = view;
            _unlitEffect.Projection = projection;
            _unlitEffect.World = Matrix.Identity;
            foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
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

        EnsureTerrain(sim, pose.Position); // the patch anchors on the jet (the camera rides it)

        var dartCount = BuildDarts(frame, pose.Position); // the eye is the fog's anchor in the cockpit view
        var streakCount = BuildStreaks(sim, frame.PlayerPos, pose.Position);

        // The sky (B4): the same dome + sun the chase view shows, now through the canopy - the
        // dome rides the eye, so the horizon rolls and pitches with the jet. Each draw applies
        // its pass (the chase view's reason above: the sky buffers carry no normals).
        _unlitEffect.View = view;
        _unlitEffect.Projection = projection;
        _unlitEffect.World = Matrix.CreateTranslation(eye);
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_skyBuffer);
            _device.Indices = _skyIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, SkyDomeRings * SkyDomeSegments * 2);
        }

        _unlitEffect.World = Matrix.CreateTranslation(eye + SunDirection * (float)SunDiskDistance);
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_sunBuffer);
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _sunVerts.Length / 3);
        }

        // The world-space geometry first, then the interior under the jet's world matrix - each
        // group re-applies the pass with its own matrix (BasicEffect pushes the matrices on Apply;
        // the depth buffer sorts the rest). The terrain draws baked-lit on the unlit effect; the
        // darts ride the lit rig; the emissive streaks the unlit effect.
        // The terrain patch on the unlit effect (the baked sun + ambient — see Draw's reason).
        _unlitEffect.View = view;
        _unlitEffect.Projection = projection;
        _unlitEffect.World = Matrix.Identity;
        foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.SetVertexBuffer(_terrainBuffer);
            _device.Indices = _terrainIndices;
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, PatchCells * PatchCells * 2);
        }

        // The lit pass: the contact darts.
        _effect.World = Matrix.Identity;
        if (!_diagCockpitWritten)
        {
            _diagCockpitWritten = true;
            WriteDiagnostics("cockpit", sim, pose.Position, dartCount, streakCount, _cockpitVertexCount);
        }
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            if (dartCount > 0)
            {
                _modelBuffer.SetData(_modelVerts, 0, dartCount);
                _device.SetVertexBuffer(_modelBuffer);
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, dartCount / 3);
            }
        }

        if (streakCount > 0)
        {
            _streakBuffer.SetData(_streakVerts, 0, streakCount);
            _unlitEffect.View = view;
            _unlitEffect.Projection = projection;
            _unlitEffect.World = Matrix.Identity;
            foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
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

        // The emissive screens + glass (B1): the unlit effect under the same world matrix - they
        // sit a few mm in front of the panel, so the depth buffer keeps W6's picture exactly.
        if (_cockpitGlowVertexCount > 0)
        {
            _unlitEffect.View = view;
            _unlitEffect.Projection = projection;
            _unlitEffect.World = jetWorld;
            foreach (var pass in _unlitEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.SetVertexBuffer(_cockpitGlowBuffer);
                _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _cockpitGlowVertexCount / 3);
            }
        }
    }

    // --- The fog (B3) ------------------------------------------------------------------------------
    //
    // BasicEffect has no fog stage, so the haze is baked into the vertex colors: every per-frame
    // builder lerps distant geometry's albedo toward the sky before the light rig shades it. The
    // knee is the one the W4 terrain edge fade rode (distance squared), but anchored on the
    // camera - fog is a viewer effect, and the patch origin snaps to the camera's cell, so the
    // camera rides the patch's corner, not its center. Anchored on the camera the haze completes
    // at the patch's half-extent, which is exactly where the rim must be fully sky for the hard
    // patch edge to stay hidden. The cockpit interior is exempt (it sits < 2 m from the eye).
    // B4: the fade's target is the sky dome's own color at the object's elevation (SkyAt), so a
    // fully hazed object matches the sky behind it exactly - at the horizon that color is
    // SkyColor, B3's picture unchanged.

    /// <summary>The fog factor (0 = clear, 1 = full haze) at a world-space offset from the
    /// camera: the squared knee of the offset's length over <see cref="FogFarM"/>, clamped.</summary>
    private static float FogFactor(Vector3 offsetFromCamera)
    {
        var d = offsetFromCamera.Length() / (float)FogFarM;
        return d >= 1.0f ? 1.0f : d * d;
    }

    /// <summary>The fog blend: the albedo lerped toward the sky in the object's direction
    /// (B4: the dome's own color at that elevation - <see cref="SkyAt"/> - so the haze fades
    /// into whatever sky is actually behind the object).</summary>
    private static Color Fogged(Color color, float fog, Vector3 directionFromCamera)
    {
        return fog <= 0.0f ? color : LerpColor(color, SkyAt(directionFromCamera), fog);
    }

    // --- The sky (B4): a gradient dome + the sun disk ------------------------------------------------
    //
    // The flat clear becomes a real sky: a UV sphere around the camera (vertex colors ride the
    // zenith->horizon gradient, unlit, drawn first) and a soft sun disk aligned with B1's fixed
    // sun. The dome's radius sits inside the far plane so it never clips; the disk sits inside
    // the dome shell, so the depth test keeps it in front without a blend state. Both are built
    // once in local space - the per-frame world matrix is a plain translation to the camera -
    // and both ride the unlit effect (the sky is not lit by the rig; it is the rig's source).

    /// <summary>The sky color at a direction from the camera - the dome's own gradient: the
    /// horizon color (<see cref="SkyColor"/>) at or below the horizon, deepening to the zenith
    /// overhead. The fog (B3) targets this, so a fully hazed object matches the sky behind it
    /// exactly.</summary>
    private static Color SkyAt(Vector3 direction)
    {
        var len = direction.Length();
        var t = len <= 0f ? 0f : Math.Clamp(direction.Y / len, 0f, 1f);
        return LerpColor(SkyColor, SkyZenith, t);
    }

    private static Color LerpColor(Color a, Color b, float t)
    {
        var av = a.ToVector3();
        var bv = b.ToVector3();
        return new Color(
            (byte)(av.X + (bv.X - av.X) * t),
            (byte)(av.Y + (bv.Y - av.Y) * t),
            (byte)(av.Z + (bv.Z - av.Z) * t));
    }

    /// <summary>Builds the dome once: a UV sphere around the camera, vertex colors the sky
    /// gradient (horizon color at/below the horizon - the terrain fog targets the same colors,
    /// so the seam stays hidden - deepening to the zenith overhead). Winding is arbitrary (the
    /// W4 convention: both sides read).</summary>
    private void BuildSkyDome()
    {
        var i = 0;
        for (var ring = 0; ring <= SkyDomeRings; ring++)
        {
            var phi = MathF.PI * ring / SkyDomeRings; // 0 = zenith, PI = nadir
            var y = MathF.Cos(phi) * (float)SkyDomeRadius;
            var ringRadius = MathF.Sin(phi) * (float)SkyDomeRadius;
            var color = LerpColor(SkyColor, SkyZenith, Math.Clamp(y / (float)SkyDomeRadius, 0f, 1f));
            for (var seg = 0; seg <= SkyDomeSegments; seg++)
            {
                var theta = 2f * MathF.PI * seg / SkyDomeSegments;
                _skyVerts[i++] = new VertexPositionColor(
                    new Vector3(MathF.Cos(theta) * ringRadius, y, MathF.Sin(theta) * ringRadius), color);
            }
        }
    }

    private static short[] BuildSkyIndices()
    {
        var indices = new short[SkyDomeRings * SkyDomeSegments * 6];
        var k = 0;
        for (var ring = 0; ring < SkyDomeRings; ring++)
        {
            for (var seg = 0; seg < SkyDomeSegments; seg++)
            {
                var v0 = ring * (SkyDomeSegments + 1) + seg;
                var v1 = v0 + 1;
                var v2 = v0 + SkyDomeSegments + 1;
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

    /// <summary>Builds the sun disk once: a two-ring fan (hot core, warm glow, then the dome's
    /// own color at the sun's elevation - a seamless rim) in the plane perpendicular to the sun
    /// direction. Local space is centered on the disk's middle; the per-frame world matrix
    /// translates it to camera + sun direction x <see cref="SunDiskDistance"/>.</summary>
    private void BuildSunDisk()
    {
        var right = Vector3.Normalize(Vector3.Cross(SunDirection, Vector3.UnitY));
        var up = Vector3.Cross(right, SunDirection);
        var ang = SunDiskAngularRadiusDeg * MathF.PI / 180f;
        var rMid = (float)(SunDiskDistance * Math.Tan(ang * 0.5));
        var rOuter = (float)(SunDiskDistance * Math.Tan(ang));
        var rim = SkyAt(SunDirection); // the dome's color at the sun's elevation

        Vector3 Ring(float radius, int s)
        {
            var theta = 2f * MathF.PI * s / SunDiskSegments;
            return right * (MathF.Cos(theta) * radius) + up * (MathF.Sin(theta) * radius);
        }

        var i = 0;
        for (var s = 0; s < SunDiskSegments; s++)
        {
            // The core fan: center -> mid ring.
            _sunVerts[i++] = new VertexPositionColor(Vector3.Zero, SunCore);
            _sunVerts[i++] = new VertexPositionColor(Ring(rMid, s), SunGlow);
            _sunVerts[i++] = new VertexPositionColor(Ring(rMid, s + 1), SunGlow);

            // The glow ring: mid -> outer (two triangles per segment).
            _sunVerts[i++] = new VertexPositionColor(Ring(rMid, s), SunGlow);
            _sunVerts[i++] = new VertexPositionColor(Ring(rOuter, s), rim);
            _sunVerts[i++] = new VertexPositionColor(Ring(rOuter, s + 1), rim);
            _sunVerts[i++] = new VertexPositionColor(Ring(rMid, s), SunGlow);
            _sunVerts[i++] = new VertexPositionColor(Ring(rOuter, s + 1), rim);
            _sunVerts[i++] = new VertexPositionColor(Ring(rMid, s + 1), SunGlow);
        }
    }

    // --- The terrain character (B5 / D5): water + snow, Windows-side, over the shared palette ------
    //
    // D5(a): the shared TerrainPalette is untouched - the web viewer rides it byte-identical, and
    // its stylized stops are a separate conversation. The 3D view modulates the sampled color:
    // water where the ramp says "sea" (its near-black navy stop reads as a void from the air -
    // water gets a real blue, shallow at the coast and deepening with depth), and snow where the
    // ramp's peak stop takes over (above the snow line the palette is flat; the knee extends it
    // into a cool snow white). The 0 < h < snow line band is the shared ramp, untouched - the
    // palette's own mountain transition stays. Islands read as islands, mountains read as
    // mountains.

    private const double SnowLineM = 1500.0;  // where the palette's peak stop takes over - snow extends from here
    private const double SnowFadeM = 800.0;   // the knee: full snow this far above the line (2300 m)
    private const double WaterFullDepthM = 100.0; // shallow -> deep water over this depth (the real maps' seas are 0-9 m deep - the ramp is for robustness)

    /// <summary>Shallow + deep water - the sea's own blue, against the sky's pale horizon.</summary>
    private static readonly Color WaterShallow = new(58, 116, 156);
    private static readonly Color WaterDeep = new(24, 68, 108);

    /// <summary>The snow cap - a cool white, brightening + desaturating the palette's peak gray.</summary>
    private static readonly Color SnowColor = new(236, 240, 246);

    /// <summary>The character modulation over a sampled palette color: water below sea level,
    /// snow above the line, the shared ramp's band between untouched.</summary>
    private static Color TerrainCharacter(Color ramp, double h)
    {
        if (h <= 0)
        {
            // Water: the ramp's sea stop is the web viewer's stylization; the 3D view paints
            // water its own way - shallow near the coast, deepening with depth.
            var depth = Math.Clamp(-h / WaterFullDepthM, 0.0, 1.0);
            return LerpColor(WaterShallow, WaterDeep, (float)depth);
        }

        if (h < SnowLineM)
        {
            return ramp; // the shared ramp, untouched
        }

        var snow = Math.Clamp((h - SnowLineM) / SnowFadeM, 0.0, 1.0);
        return LerpColor(ramp, SnowColor, (float)snow);
    }

    // --- The terrain patch ----------------------------------------------------------------------

    /// <summary>
    /// (Re)builds the terrain patch when the camera's snapped origin moves a cell: the patch is
    /// world-anchored (vertices at absolute grid points, so it never jitters against the camera),
    /// centered on the camera's cell, sampled from the sim's own terrain model (the authoritative
    /// ground - <see cref="ITerrain.HeightAt"/>, the same bilinear math the physics rides), and
    /// colored with the shared elevation ramp, modulated by B5's Windows-side water/snow
    /// character (D5(a) - the shared ramp + the web viewer untouched), then hazed by B3's
    /// camera-anchored fog: the rim always fades fully into the sky color, so the hard patch
    /// edge never shows against the clear at altitude.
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
        var cam = ToMG(cameraPos);
        var i = 0;
        for (var j = 0; j <= PatchCells; j++)
        {
            var y = oy + j * CellSize;
            for (var c = 0; c <= PatchCells; c++)
            {
                var x = ox + c * CellSize;
                var h = terrain.HeightAt(x, y);
                var (r, g, b) = TerrainPalette.ColorAt(h);

                // The fog (B3): the squared knee anchored on the camera - the haze completes at
                // the patch's half-extent, so the rim is always fully sky. B5's character
                // (water / snow, D5) modulates the sampled ramp first, then the fog rides it.
                var world = new Vector3((float)x, (float)h, (float)y);
                var delta = world - cam;
                var fogged = Fogged(TerrainCharacter(new Color(r, g, b), h), FogFactor(delta), delta);

                // The sim's (east, north, up) -> MonoGame's (east, up, north). The normal rides the
                // same HeightAt the physics does - central differences over one cell (B1).
                var normal = TerrainNormal(terrain, x, y);

                // B6 diagnostic build (2026-12-16): the rig's sun + ambient bake into the vertex
                // color - the terrain draws on the unlit effect at full color (the same math the
                // lit rig computes in the shader: albedo x (ambient + sun x max(0, N.sun)); the
                // faint sheen drops). The black-terrain flight report points GPU-side (the CPU
                // data verifies sun-lit offline - every patch vertex computes dotL ~ 0.77), and
                // the bake is device-independent; if the rig turns out healthy the baked picture
                // is visually identical (the same numbers), so it can only help.
                var dotL = Math.Max(0f, Vector3.Dot(SunDirection, normal));
                var color = new Color(
                    (byte)(fogged.R * Math.Clamp(AmbientColor.X + SunColor.X * dotL, 0f, 1f)),
                    (byte)(fogged.G * Math.Clamp(AmbientColor.Y + SunColor.Y * dotL, 0f, 1f)),
                    (byte)(fogged.B * Math.Clamp(AmbientColor.Z + SunColor.Z * dotL, 0f, 1f)));

                _terrainVerts[i++] = new VertexPositionColorNormal(world, color, normal);
            }
        }

        _terrainBuffer.SetData(_terrainVerts);
    }

    /// <summary>The terrain's surface normal at a grid point, from central finite differences of the
    /// sim's own <see cref="ITerrain.HeightAt"/> (the same bilinear ground the physics rides): the
    /// height gradient over one cell gives the slope. The heightfield is z = H(east, north), its sim
    /// normal (-dH/dx, -dH/dy, 1); <see cref="ToMG"/> maps (X, Y, Z) -> (X, Z, Y), so it lands in
    /// MonoGame's (east, up, north) as (-dx, 1, -dy).</summary>
    private static Vector3 TerrainNormal(ITerrain terrain, double x, double y)
    {
        var dx = (terrain.HeightAt(x + CellSize, y) - terrain.HeightAt(x - CellSize, y)) / (2.0 * CellSize);
        var dy = (terrain.HeightAt(x, y + CellSize) - terrain.HeightAt(x, y - CellSize)) / (2.0 * CellSize);
        return Vector3.Normalize(new Vector3((float)-dx, 1.0f, (float)-dy));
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
    /// draws no text in 3D. The fog (B3) anchors on <paramref name="cameraPos"/> - the viewer's
    /// eye - so both views haze the contacts consistently.</summary>
    private int BuildModels(ViewFrame frame, Faction playerFaction, Vec3 cameraPos)
    {
        var count = AppendJet(0, frame, playerFaction, cameraPos);
        return AppendDarts(count, frame, cameraPos);
    }

    /// <summary>The darts alone (W6's cockpit view: the player jet's exterior is not drawn - the
    /// camera is inside it - so the contact picture stands on its own).</summary>
    private int BuildDarts(ViewFrame frame, Vec3 cameraPos) => AppendDarts(0, frame, cameraPos);

    private int AppendDarts(int start, ViewFrame frame, Vec3 cameraPos)
    {
        var count = start;
        foreach (var contact in frame.Contacts)
        {
            if (count + DartVertices > _modelVerts.Length)
            {
                break; // the buffer is full: the picture outranks the tail of the track list
            }

            count = AppendDart(count, contact, cameraPos);
        }

        return count;
    }

    private const int DartVertices = 24; // the octahedron: 8 triangles x 3 vertices

    private int AppendJet(int start, ViewFrame frame, Faction playerFaction, Vec3 cameraPos)
    {
        var (right, up, forward) = JetBasis(frame.HeadingRad, frame.PitchRad, frame.RollRad);
        var origin = ToMG(frame.PlayerPos);

        // The fog (B3): the airframe is ~15 m across, so one factor covers the whole jet - and
        // the chase camera rides ~30 m behind it, so the player's own jet stays essentially
        // unfogged (the haze is for the distance, not the aircraft under the eye).
        var offset = origin - ToMG(cameraPos);
        var fog = FogFactor(offset);
        var body = Fogged(FactionColor(playerFaction), fog, offset);
        var canopyColor = Fogged(Canopy, fog, offset);

        foreach (var (local, normal, canopy) in _jetModel)
        {
            // The airframe rides the attitude basis: the local vertex and its local face normal both
            // rotate by (right, up, forward) - an orthonormal basis, so the normal stays unit. B1: the
            // real sun + ambient shade the faces now, in place of the old baked fake shade.
            var world = origin + right * local.X + up * local.Y + forward * local.Z;
            var worldNormal = right * normal.X + up * normal.Y + forward * normal.Z;
            var color = canopy ? canopyColor : body;
            _modelVerts[start++] = new VertexPositionColorNormal(world, color, worldNormal);
        }

        return start;
    }

    private int AppendDart(int start, ViewContactFrame contact, Vec3 cameraPos)
    {
        var center = ToMG(contact.Pos);

        // The fog (B3): one factor per dart (it is ~18 m across - the haze is uniform over it).
        // A contact past the haze's reach melts into the sky at its own elevation (B4); the HUD
        // keeps the tactical picture.
        var offset = center - ToMG(cameraPos);
        var color = Fogged(IdentificationColor(contact.Identification), FogFactor(offset), offset);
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
            // The flat-shaded octahedron: the face normal is shared by the triangle's three vertices
            // (B1). The winding is arbitrary (the W4 model was authored culling-off), so the normal
            // is flipped to face outward - away from the dart's center (a triangle's centroid is
            // the outward direction for a convex hull). The dart is axis-aligned in world space, so
            // the normal needs no rotation.
            var n = Vector3.Normalize(Vector3.Cross(tri.Item2 - tri.Item1, tri.Item3 - tri.Item1));
            if (Vector3.Dot(n, (tri.Item1 + tri.Item2 + tri.Item3) / 3f - center) < 0)
            {
                n = -n;
            }

            _modelVerts[start++] = new VertexPositionColorNormal(tri.Item1, color, n);
            _modelVerts[start++] = new VertexPositionColorNormal(tri.Item2, color, n);
            _modelVerts[start++] = new VertexPositionColorNormal(tri.Item3, color, n);
        }

        return start;
    }

    // --- The streaks (tracers + missiles, physical visibility) --------------------------------------

    /// <summary>Tracer and missile streaks within <see cref="VisualRadius"/> of the player: a
    /// short line from the round's position back along its velocity (the burn / the plume's
    /// length), colored by faction (tracers) or warm white (missile plumes). A rendering
    /// convention for what the eye would physically show - not a track feed. The draw gate stays
    /// player-anchored (physical visibility from the jet); the fog (B3) anchors on the camera
    /// and rides each streak's own vertices - the haze eats the burn's contrast with distance
    /// like everything else.</summary>
    private int BuildStreaks(BattleSimulation sim, Vec3 playerPos, Vec3 fogCameraPos)
    {
        var count = 0;
        var fogCam = ToMG(fogCameraPos);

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
            var head = ToMG(bullet.Pos);
            var tailMg = ToMG(tail);
            var headOff = head - fogCam;
            var tailOff = tailMg - fogCam;
            _streakVerts[count++] = new VertexPositionColor(head, Fogged(color, FogFactor(headOff), headOff));
            _streakVerts[count++] = new VertexPositionColor(tailMg, Fogged(color, FogFactor(tailOff), tailOff));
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
            var head = ToMG(missile.Pos);
            var tailMg = ToMG(tail);
            var headOff = head - fogCam;
            var tailOff = tailMg - fogCam;
            _streakVerts[count++] = new VertexPositionColor(head, Fogged(MissileStreak, FogFactor(headOff), headOff));
            _streakVerts[count++] = new VertexPositionColor(tailMg, Fogged(MissileStreak, FogFactor(tailOff), tailOff));
        }

        return count;
    }

    // --- The procedural airframe ------------------------------------------------------------------

    /// <summary>Builds the jet model once: a diamond fuselage, swept wings, tail surfaces and a
    /// canopy in local space (+Z = nose, +Y = canopy up, +X = right wing - MonoGame's forward /
    /// up / right). Each triangle carries a flat face normal (B1) for the sun + ambient to light;
    /// the model's winding is arbitrary (it was authored culling-off), so every normal is flipped to
    /// face outward - radially off the fuselage axis for the diamond surfaces, up for the flat
    /// panels (wings, tailplanes, canopy). The real light replaces the old fake-light shade.</summary>
    private void BuildJetModel()
    {
        // The fuselage diamond: nose, tail, and the four mid-ring points.
        var nose = new Vector3(0, 0, 7.5f);
        var tail = new Vector3(0, 0, -6.5f);
        var right = new Vector3(1.1f, 0, 0.5f);
        var left = new Vector3(-1.1f, 0, 0.5f);
        var top = new Vector3(0, 0.95f, 0.5f);
        var bottom = new Vector3(0, -0.75f, 0.5f);

        TriRadial(nose, top, right); // front, upper right
        TriRadial(nose, right, bottom); // front, lower right
        TriRadial(nose, bottom, left); // front, lower left
        TriRadial(nose, left, top); // front, upper left
        TriRadial(tail, top, right); // rear, upper right
        TriRadial(tail, right, bottom); // rear, lower right
        TriRadial(tail, bottom, left); // rear, lower left
        TriRadial(tail, left, top); // rear, upper left

        // The wings (slightly below the centerline, swept back).
        var wingRootF = new Vector3(0.9f, -0.15f, 1.8f);
        var wingTip = new Vector3(6.8f, -0.15f, -2.6f);
        var wingRootR = new Vector3(0.9f, -0.15f, -3.4f);
        TriUp(wingRootF, wingTip, wingRootR);
        TriUp(wingRootF, new Vector3(-wingTip.X, wingTip.Y, wingTip.Z), new Vector3(-wingRootR.X, wingRootR.Y, wingRootR.Z));

        // The tailplanes.
        var stabRootF = new Vector3(0.5f, -0.15f, -4.8f);
        var stabTip = new Vector3(2.9f, -0.15f, -6.8f);
        var stabRootR = new Vector3(0.5f, -0.15f, -6.4f);
        TriUp(stabRootF, stabTip, stabRootR);
        TriUp(stabRootF, new Vector3(-stabTip.X, stabTip.Y, stabTip.Z), new Vector3(-stabRootR.X, stabRootR.Y, stabRootR.Z));

        // The fin (flat, in the Y-Z plane; its two faces are the +/-x sides, no culling so both read).
        AddTri(new Vector3(0, 0.4f, -4.6f), new Vector3(0, 0.4f, -6.9f), new Vector3(0, 3.1f, -6.9f), new Vector3(1, 0, 0));

        // The canopy (a small diamond on the spine; the whole canopy carries the canopy color).
        var canopyApex = new Vector3(0, 1.3f, 3.4f);
        var canopyLeft = new Vector3(-0.5f, 0.92f, 2.3f);
        var canopyRight = new Vector3(0.5f, 0.92f, 2.3f);
        var canopyRear = new Vector3(0, 0.95f, 4.4f);
        TriUp(canopyApex, canopyLeft, canopyRight, true);
        TriUp(canopyApex, canopyRight, canopyRear, true);
        TriUp(canopyApex, canopyRear, canopyLeft, true);

        // The fuselage's diamond faces: the outward normal is radial off the fuselage axis (the
        // z-axis) - the triangle's centroid pushed off the axis.
        void TriRadial(Vector3 a, Vector3 b, Vector3 c)
        {
            var centroid = (a + b + c) / 3f;
            var outward = new Vector3(centroid.X, centroid.Y, 0);
            if (outward.LengthSquared() < 1e-6f)
            {
                outward = new Vector3(0, 1, 0); // degenerate: fall back to up
            }

            AddTri(a, b, c, outward);
        }

        // The flat panels (wings, tailplanes, canopy): the outward normal is up.
        void TriUp(Vector3 a, Vector3 b, Vector3 c, bool canopy = false) =>
            AddTri(a, b, c, new Vector3(0, 1, 0), canopy);

        void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, bool canopy = false)
        {
            // The face normal, flipped to face outward: the winding is arbitrary (authored with
            // culling off), so cross(b - a, c - a) can point either way.
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            if (Vector3.Dot(n, outward) < 0)
            {
                n = -n;
            }

            _jetModel.Add((a, n, canopy));
            _jetModel.Add((b, n, canopy));
            _jetModel.Add((c, n, canopy));
        }
    }

    // --- The cockpit interior (W6) -------------------------------------------------------------------------

    /// <summary>
    /// Builds the cockpit interior once, in jet-local space (+X = right, +Y = canopy up, +Z =
    /// nose - the same frame <see cref="JetBasis"/> maps): the instrument panel (tilted toward
    /// the pilot, the HUD combing glass on it), the glareshield, the canopy bow + side rails,
    /// the side consoles with the stick (right) + throttle (left), and the floor. All open quads
    /// in a fixed palette (the no-asset-pipeline convention: no textures, no 3D text - the MFDs
    /// are glow rectangles, not readouts), drawn under the jet's world matrix. The eye sits at
    /// <see cref="CockpitCamera.EyeOffsetLocal"/> (0, 0.8, 3.0) - the panel reads at the bottom
    /// of the frame, the canopy bow above the sight line, the rails at the frame's edges.
    ///
    /// <para>B1 splits the interior by emission: the structure (panel, shelf, bows, rails,
    /// consoles, stick, floor) carries face normals and rides the lit rig - each quad's normal is
    /// flipped toward the eye, so every surface the pilot sees faces the sun + ambient; the
    /// screens and the combing glass are self-lit and go to the unlit buffer (under lights they
    /// would read as muddy ambient-only albedo). W6's look is preserved exactly on the emissive
    /// parts; the structure gains the sun through the canopy.</para>
    /// </summary>
    private void BuildCockpitModel()
    {
        var count = 0;
        var glow = 0;
        var eye = new Vector3((float)CockpitCamera.EyeOffsetLocal.X, (float)CockpitCamera.EyeOffsetLocal.Y,
                              (float)CockpitCamera.EyeOffsetLocal.Z);

        // The instrument panel: tilted back toward the pilot (bottom edge farther forward).
        Quad(new Vector3(-0.55f, -0.30f, 4.60f), new Vector3(0.55f, -0.30f, 4.60f),
             new Vector3(0.55f, 0.35f, 4.30f), new Vector3(-0.55f, 0.35f, 4.30f), CockpitPanel);

        // The three MFD screens, sitting on the panel's tilt (emissive - the unlit buffer).
        GlowQuad(new Vector3(-0.48f, -0.22f, 4.56f), new Vector3(-0.16f, -0.22f, 4.56f),
                 new Vector3(-0.16f, 0.27f, 4.26f), new Vector3(-0.48f, 0.27f, 4.26f), MfdGlow);
        GlowQuad(new Vector3(-0.13f, -0.22f, 4.56f), new Vector3(0.13f, -0.22f, 4.56f),
                 new Vector3(0.13f, 0.27f, 4.26f), new Vector3(-0.13f, 0.27f, 4.26f), MfdGlow);
        GlowQuad(new Vector3(0.16f, -0.22f, 4.56f), new Vector3(0.48f, -0.22f, 4.56f),
                 new Vector3(0.48f, 0.27f, 4.26f), new Vector3(0.16f, 0.27f, 4.26f), MfdGlow);

        // The HUD combing glass: the pale strip above the panel's center (the real HUD picture
        // stays on the HUD view - this is the glass it would project onto). Emissive too.
        GlowQuad(new Vector3(-0.10f, 0.32f, 4.32f), new Vector3(0.10f, 0.32f, 4.32f),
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
        _cockpitGlowVertexCount = glow;
        _cockpitGlowBuffer.SetData(_cockpitGlowVerts, 0, glow);

        // The lit structure quad: the face normal is the triangle's cross product, flipped toward
        // the eye - the winding is arbitrary (culling is off), but the side the pilot sees must be
        // the side the sun + ambient light (B1).
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            if (Vector3.Dot(n, eye - a) < 0)
            {
                n = -n;
            }

            _cockpitVerts[count++] = new VertexPositionColorNormal(a, color, n);
            _cockpitVerts[count++] = new VertexPositionColorNormal(b, color, n);
            _cockpitVerts[count++] = new VertexPositionColorNormal(c, color, n);
            _cockpitVerts[count++] = new VertexPositionColorNormal(a, color, n);
            _cockpitVerts[count++] = new VertexPositionColorNormal(c, color, n);
            _cockpitVerts[count++] = new VertexPositionColorNormal(d, color, n);
        }

        // The emissive quad (the screens + the glass): no normal - it rides the unlit effect.
        void GlowQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            _cockpitGlowVerts[glow++] = new VertexPositionColor(a, color);
            _cockpitGlowVerts[glow++] = new VertexPositionColor(b, color);
            _cockpitGlowVerts[glow++] = new VertexPositionColor(c, color);
            _cockpitGlowVerts[glow++] = new VertexPositionColor(a, color);
            _cockpitGlowVerts[glow++] = new VertexPositionColor(c, color);
            _cockpitGlowVerts[glow++] = new VertexPositionColor(d, color);
        }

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

    // --- The diagnostics writer (temporary — see the flag block above) --------------------------------

    /// <summary>
    /// Writes one diagnostics block for <paramref name="view"/> to <c>view3d-diag.txt</c> beside
    /// the exe (the first call of the run truncates, so each flight starts a fresh file): the
    /// battle's terrain (which build the flight is — FlatTerrain = the pre-venice-lagoon build,
    /// HeightmapTerrain = the current one), the patch's height range, the device, both effects as
    /// configured (technique, flags, material, ambient, the lights, the matrices), and eight
    /// spread terrain vertices — the exact data the GPU receives — each with the sun term the
    /// shader computes for it (<c>dot(SunDirection, normal)</c>; positive = sun-lit). Diagnostics
    /// never crash the app: every failure is swallowed.
    /// </summary>
    private void WriteDiagnostics(string view, BattleSimulation sim, Vec3 camPos, int modelCount, int streakCount, int cockpitVerts)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "view3d-diag.txt");
            if (!_diagRunStarted)
            {
                _diagRunStarted = true;
                File.WriteAllText(path, $"View3D diagnostics — {DateTime.Now:O}{Environment.NewLine}exe: {AppContext.BaseDirectory}{Environment.NewLine}");
            }

            var sb = new StringBuilder();
            sb.Append($"{Environment.NewLine}=== {view} view ==={Environment.NewLine}");
            sb.Append($"area: {sim.Area.Name} {sim.Area.Width}x{sim.Area.Depth}  terrain: {sim.Area.Terrain.GetType().Name}{Environment.NewLine}");
            sb.Append($"patch: origin ({_patchOriginX:F0}, {_patchOriginY:F0})  built: {_terrainBuilt}{Environment.NewLine}");

            // The patch's height range (a coarse sweep — the fault report's first question: is
            // this the flat-terrain build or the heightmap one?).
            var hMin = double.MaxValue;
            var hMax = double.MinValue;
            for (var j = 0; j <= PatchCells; j += 4)
            {
                for (var c = 0; c <= PatchCells; c += 4)
                {
                    var h = sim.Area.Terrain.HeightAt(_patchOriginX + c * CellSize, _patchOriginY + j * CellSize);
                    hMin = Math.Min(hMin, h);
                    hMax = Math.Max(hMax, h);
                }
            }
            sb.Append($"patch heights: {hMin:F1} .. {hMax:F1} m{Environment.NewLine}");
            sb.Append($"device: {_device.Adapter.DeviceName}  MSAA: {_device.PresentationParameters.MultiSampleCount}{Environment.NewLine}");

            var tech = _effect.CurrentTechnique;
            sb.Append($"lit effect: technique \"{tech?.Name}\" of {_effect.Techniques.Count}  vertexColor: {_effect.VertexColorEnabled}  lighting: {_effect.LightingEnabled}  fog: {_effect.FogEnabled}{Environment.NewLine}");
            sb.Append($"  material diffuse: {_effect.DiffuseColor}  ambient: {_effect.AmbientLightColor}  specular: {_effect.SpecularColor} @ {_effect.SpecularPower}{Environment.NewLine}");
            var l0 = _effect.DirectionalLight0;
            sb.Append($"  light0: enabled {l0.Enabled}  dir {l0.Direction}  diffuse {l0.DiffuseColor}  specular {l0.SpecularColor}{Environment.NewLine}");
            sb.Append($"  light1 enabled: {_effect.DirectionalLight1.Enabled}  light2 enabled: {_effect.DirectionalLight2.Enabled}{Environment.NewLine}");
            sb.Append($"  view: {Fmt(_effect.View)}{Environment.NewLine}  projection: {Fmt(_effect.Projection)}{Environment.NewLine}  world: {Fmt(_effect.World)}{Environment.NewLine}");
            var uTech = _unlitEffect.CurrentTechnique;
            sb.Append($"unlit effect: technique \"{uTech?.Name}\"  vertexColor: {_unlitEffect.VertexColorEnabled}  lighting: {_unlitEffect.LightingEnabled}{Environment.NewLine}");

            sb.Append($"draw counts: models {modelCount}  streaks {streakCount}  cockpit {cockpitVerts}{Environment.NewLine}");
            sb.Append("sample terrain vertices (index | pos | color 0-255 | normal | dotL):" + Environment.NewLine);
            foreach (var idx in new[] { 0, 24, 1176, 1200, 1224, 2352, 2376, 2400 })
            {
                var v = _terrainVerts[idx];
                var col = v.Color;
                var dotL = Vector3.Dot(SunDirection, v.Normal);
                sb.Append($"  [{idx}] {v.Position} | ({col.R},{col.G},{col.B}) | {v.Normal} | {dotL:F3}{Environment.NewLine}");
            }

            File.AppendAllText(path, sb.ToString());
        }
        catch
        {
            // Diagnostics never crash the app.
        }
    }

    private static string Fmt(Matrix m) =>
        $"{m.M11:F3} {m.M12:F3} {m.M13:F3} {m.M14:F3} | {m.M21:F3} {m.M22:F3} {m.M23:F3} {m.M24:F3} | {m.M31:F3} {m.M32:F3} {m.M33:F3} {m.M34:F3} | {m.M41:F3} {m.M42:F3} {m.M43:F3} {m.M44:F3}";

    public void Dispose()
    {
        _effect.Dispose();
        _unlitEffect.Dispose();
        _cullNone.Dispose();
        _terrainBuffer.Dispose();
        _terrainIndices.Dispose();
        _modelBuffer.Dispose();
        _streakBuffer.Dispose();
        _skyBuffer.Dispose();
        _skyIndices.Dispose();
        _sunBuffer.Dispose();
        _cockpitBuffer.Dispose();
        _cockpitGlowBuffer.Dispose();
        GC.SuppressFinalize(this);
    }
}