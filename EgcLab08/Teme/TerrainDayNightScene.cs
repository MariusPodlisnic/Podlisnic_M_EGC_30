using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Varianta B: teren 100x100 generat cu fBm (normale calculate cu ComputeNormals) si ciclu zi-noapte.
/// - Doua tipuri de lumina: directionala (soarele) + punctiforma (felinarul controlat si de tasta K).
/// - Obiecte scalate neuniform (turnul/obelisc si stanca) pentru verificarea uNormalMatrix.
/// - Tasta T: tranzitie lina (Tween) la urmatoarea ora cheie (rasarit / amiaza / apus / miezul noptii).
/// - Tasta Space: genereaza un teren nou cu seed aleator.
/// </summary>
public sealed class TerrainDayNightScene : Scene
{
    private const string NextTimePreset = "trecere lină la altă oră (Tween)";
    private const string NewTerrain = "generează teren nou";

    private const float TerrainSize = 16.0f;
    private const int TerrainCells = 100;
    private const float DayDurationSeconds = 40.0f; // o zi completa = 40 s de joc

    private static readonly (string Label, float Phase)[] Presets =
    {
        ("răsărit", 0.27f),
        ("amiază", 0.50f),
        ("apus", 0.73f),
        ("noapte", 0.00f),
    };

    private Material _terrainMat = null!;
    private Material _propMat = null!;
    private Mesh _terrainMesh = null!;
    private SceneObject _tower = null!;
    private SceneObject _boulder = null!;
    private SceneObject _sunObj = null!;
    private SceneObject _lampObj = null!;

    private float _timeOfDay = 0.34f; // pornim dimineata
    private Tween _hourTween = Tween.Float(0.34f, 0.34f, 0.001f, SmoothStep);
    private bool _tweeningHour;
    private int _presetIndex = 1;

    private readonly Random _rng = new();
    private int _seed = 42;
    private Vector2 _noiseOffset;

    public override string Name => "teren zi-noapte";

    public override IEnumerable<string> ActionNames => new[] { NextTimePreset, NewTerrain };

    public override string Status
    {
        get
        {
            string clock = FormatHour(_timeOfDay);
            string phase = PhaseName(_timeOfDay);
            string tweenInfo = _tweeningHour ? " (tranziție)" : "";
            return $"ora {clock} ({phase}{tweenInfo}) | seed {_seed}";
        }
    }

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 7.5f, 12.5f);
        CameraTarget = new Vector3(0.0f, 1.0f, 0.0f);

        input.Bind(NextTimePreset, Keys.T);
        input.Bind(NewTerrain, Keys.Space);

        // Materialul terenului: 4 parametri reglabili cu sagetile
        _terrainMat = AddMaterial("teren", "phong.vert", "terrain.frag")
            .Param("uWaterLevel", 0.0f, 1.2f, 0.02f)
            .Param("uSnowLevel", 1.0f, 3.0f, 1.85f)
            .Param("uRockSlope", 0.45f, 0.95f, 0.76f)
            .Param("uValleyAO", 0.0f, 0.85f, 0.55f);
        _terrainMat.Uniforms.Set("uIsTerrain", 1.0f);
        _terrainMat.Uniforms.Set("uTimeOfDay", _timeOfDay);

        // Materialul obiectelor de decor (foloseste acelasi shader cu uIsTerrain = 0)
        _propMat = AddMaterial("decor", "phong.vert", "terrain.frag");
        _propMat.Uniforms.Set("uIsTerrain", 0.0f);
        SyncMaterialUniforms();

        UpdateNoiseOffset();
        _terrainMesh = AddMesh(BuildTerrainMesh());
        AddObject("teren", _terrainMesh, _terrainMat);

        // Obiecte scalate neuniform (cerinta 1: verificare uNormalMatrix)
        Mesh cubeMesh = AddMesh(Shapes.Cube());
        _tower = AddObject("obelisc (scalat neuniform)", cubeMesh, _propMat);
        _tower.Transform.Scale = new Vector3(0.42f, 2.2f, 0.42f);
        _tower.Tint = new Color4(0.82f, 0.78f, 0.70f, 1.0f);

        Mesh sphereMesh = AddMesh(Shapes.Sphere(0.6f, 32, 16));
        _boulder = AddObject("stâncă (scalată neuniform)", sphereMesh, _propMat);
        _boulder.Transform.Scale = new Vector3(1.6f, 0.55f, 0.95f);
        _boulder.Transform.Rotation = new Vector3(0.0f, 28.0f, 0.0f);
        _boulder.Tint = new Color4(0.50f, 0.48f, 0.45f, 1.0f);

        PlacePropsOnTerrain();

        // Indicatori vizuali pentru cele 2 surse de lumina (fara iluminare)
        Mesh sunMesh = AddMesh(Shapes.Sphere(0.55f, 20, 12));
        _sunObj = AddObject("soare", sunMesh);
        _sunObj.ShowNormals = false;

        Mesh lampMesh = AddMesh(Shapes.Sphere(0.16f, 16, 8));
        _lampObj = AddObject("felinar", lampMesh);
        _lampObj.ShowNormals = false;

        UpdateSunVisual();
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);

        // Tasta T: tranzitie lina (Tween) catre urmatoarea ora cheie
        if (input.WasPressed(NextTimePreset))
        {
            var (label, targetPhase) = Presets[_presetIndex];
            _presetIndex = (_presetIndex + 1) % Presets.Length;

            float currentFrac = Frac(_timeOfDay);
            float delta = targetPhase - currentFrac;
            if (delta <= 0.02f) delta += 1.0f; // mergem mereu inainte pe bolta cereasca

            _hourTween = Tween.Float(_timeOfDay, _timeOfDay + delta, 1.8f, SmoothStep);
            _tweeningHour = true;
            ConsolePanel.PrintMessage($"tranziție spre {label} ({FormatHour(targetPhase)})");
        }

        // Tasta Space: genereaza un teren nou
        if (input.WasPressed(NewTerrain))
        {
            _seed = _rng.Next(1, 10000);
            UpdateNoiseOffset();
            _terrainMesh = ReplaceMesh(_terrainMesh, BuildTerrainMesh());
            PlacePropsOnTerrain();
            ConsolePanel.PrintMessage($"teren nou generat (seed = {_seed}, {_terrainMesh.TriangleCount} triunghiuri)");
        }

        // Avansul timpului de joc (respecta pauza si scara timpului)
        if (_tweeningHour)
        {
            _hourTween.Update(dt);
            _timeOfDay = _hourTween.Scalar;
            if (_hourTween.IsFinished)
            {
                _tweeningHour = false;
            }
        }
        else
        {
            _timeOfDay += dt / DayDurationSeconds;
        }

        SyncMaterialUniforms();
        UpdateSunVisual();

        _lampObj.Transform.Position = Light.Position;
        _lampObj.Tint = new Color4(Light.Color.X, Light.Color.Y, Light.Color.Z, 1.0f);
    }

    // --- Generarea terenului cu fBm (laboratorul 7) ----------------------------------------

    private Mesh BuildTerrainMesh()
    {
        Mesh mesh = Shapes.HeightField(TerrainSize, TerrainCells, HeightAt);
        mesh.ComputeNormals();
        return mesh;
    }

    private void UpdateNoiseOffset()
    {
        var r = new Random(_seed);
        _noiseOffset = new Vector2((float)(r.NextDouble() * 100.0), (float)(r.NextDouble() * 100.0));
    }

    private float HeightAt(float x, float z)
    {
        float nx = x * 0.24f + _noiseOffset.X;
        float nz = z * 0.24f + _noiseOffset.Y;

        float n = Fbm(nx, nz, octaves: 5);
        // Modelam relieful: vai sub 0 devin apa plata, varfurile urca pana la ~2.7
        float raw = (n - 0.36f) * 4.4f;
        if (raw <= 0.0f) return 0.0f;

        // Ridicam usor crestele muntilor
        return MathF.Pow(raw, 1.18f);
    }

    private static float Fbm(float x, float z, int octaves)
    {
        float sum = 0.0f;
        float amp = 0.5f;
        float freq = 1.0f;
        float norm = 0.0f;

        for (int i = 0; i < octaves; i++)
        {
            sum += amp * ValueNoise(x * freq, z * freq);
            norm += amp;
            freq *= 2.02f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    private static float ValueNoise(float x, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        float fx = x - ix;
        float fz = z - iz;

        float u = fx * fx * (3.0f - 2.0f * fx);
        float v = fz * fz * (3.0f - 2.0f * fz);

        float a = Hash(ix, iz);
        float b = Hash(ix + 1, iz);
        float c = Hash(ix, iz + 1);
        float d = Hash(ix + 1, iz + 1);

        return MathHelper.Lerp(MathHelper.Lerp(a, b, u), MathHelper.Lerp(c, d, u), v);
    }

    private static float Hash(int x, int z)
    {
        float h = MathF.Sin(x * 127.1f + z * 311.7f) * 43758.5453123f;
        return h - MathF.Floor(h);
    }

    // --- Pozitionare obiecte si sincronizare uniforme --------------------------------------

    private void PlacePropsOnTerrain()
    {
        // Cautam un punct inalt pe teren pentru obelisc
        float bestX = 0.0f, bestZ = 0.0f, bestY = -1.0f;
        for (float x = -4.5f; x <= 4.5f; x += 0.75f)
        {
            for (float z = -4.5f; z <= 4.5f; z += 0.75f)
            {
                float y = HeightAt(x, z);
                if (y > bestY)
                {
                    bestY = y;
                    bestX = x;
                    bestZ = z;
                }
            }
        }
        _tower.Transform.Position = new Vector3(bestX, bestY + 0.9f, bestZ);

        // Stanca scalata neuniform intr-o zona joasa, pe mal
        float bx = bestX > 0 ? bestX - 2.2f : bestX + 2.2f;
        float bz = bestZ > 0 ? bestZ - 1.6f : bestZ + 1.6f;
        float by = HeightAt(bx, bz);
        _boulder.Transform.Position = new Vector3(bx, by + 0.15f, bz);
    }

    private void SyncMaterialUniforms()
    {
        _terrainMat.Uniforms.Set("uTimeOfDay", _timeOfDay);
        _propMat.Uniforms.Set("uTimeOfDay", _timeOfDay);
        foreach (string name in new[] { "uWaterLevel", "uSnowLevel", "uRockSlope", "uValleyAO" })
        {
            _propMat.Uniforms.Set(name, _terrainMat.Uniforms.Get<float>(name));
        }
    }

    private void UpdateSunVisual()
    {
        float phase = Frac(_timeOfDay);
        float angle = (phase - 0.25f) * 2.0f * MathF.PI;
        Vector3 sunDir = Vector3.Normalize(new Vector3(MathF.Cos(angle), MathF.Sin(angle), -0.35f));

        _sunObj.Transform.Position = sunDir * 14.0f;

        float warmth = 1.0f - MathHelper.Clamp(MathF.Max(sunDir.Y, 0.0f) / 0.42f, 0.0f, 1.0f);
        Vector3 col = Vector3.Lerp(new Vector3(1.0f, 0.96f, 0.85f), new Vector3(1.0f, 0.42f, 0.14f), warmth);
        if (sunDir.Y < -0.05f) col = new Vector3(0.25f, 0.30f, 0.45f); // noaptea
        _sunObj.Tint = new Color4(col.X, col.Y, col.Z, 1.0f);
    }

    private static float SmoothStep(float t) => t * t * (3.0f - 2.0f * t);
    private static float Frac(float x) => x - MathF.Floor(x);

    private static string FormatHour(float t)
    {
        float totalMinutes = Frac(t) * 24.0f * 60.0f;
        int hh = (int)(totalMinutes / 60.0f) % 24;
        int mm = (int)(totalMinutes % 60.0f);
        return $"{hh:00}:{mm:00}";
    }

    private static string PhaseName(float t)
    {
        float p = Frac(t);
        if (p < 0.20f || p >= 0.80f) return "noapte";
        if (p < 0.35f) return "răsărit";
        if (p < 0.65f) return "zi";
        return "apus";
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Ora curentă    : {FormatHour(_timeOfDay)} ({PhaseName(_timeOfDay)}), ciclu = {DayDurationSeconds:0} s";
        yield return $"Teren          : {TerrainCells} × {TerrainCells} celule ({_terrainMesh.TriangleCount} triunghiuri), seed = {_seed}";
        yield return $"Surse lumină   : direcțională (soare) + punctiformă (felinar)";
    }
}