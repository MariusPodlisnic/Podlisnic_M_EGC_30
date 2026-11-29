using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema 7 - Varianta B: Bara de viață și scutul (cu bonusul de ierarhie).
/// Taste:
///   Z     - lovitură (scade viața; cu scutul activ daunele sunt reduse și scutul clipește)
///   X     - vindecare (crește viața)
///   Space - pornește / oprește scutul lin (Tween)
/// </summary>
public sealed class HealthShieldScene : Scene
{
    private const string ActionHit = "personaj: lovitură";
    private const string ActionHeal = "personaj: vindecare";
    private const string ActionToggleShield = "scut: pornire / oprire";

    private Material _barMat = null!;
    private Material _shieldMat = null!;

    private SceneObject _hero = null!;
    private SceneObject _shield = null!;

    // Starea vieții și animațiile (Tween)
    private float _healthTarget = 0.85f;
    private Tween _healthTween = null!;
    private Tween _trailTween = null!;
    private float _trailHoldTimer;
    private float _barFlash;

    // Starea scutului
    private bool _shieldActive = true;
    private Tween _shieldTween = null!;
    private float _shieldFlash;

    private float _animTime;

    public override string Name => "tema B: viață & scut";

    public override IEnumerable<string> ActionNames => new[]
    {
        ActionHit, ActionHeal, ActionToggleShield
    };

    public override string Status =>
        $"viață: {_healthTarget * 100f:0}% | scut: {(_shieldActive ? "ON" : "OFF")}";

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 2.4f, 6.2f);
        CameraTarget = new Vector3(0.0f, 1.55f, 0.0f);

        input.Bind(ActionHit, Keys.Z);
        input.Bind(ActionHeal, Keys.X);
        input.Bind(ActionToggleShield, Keys.Space);

        // Forme simple
        Mesh floorMesh = AddMesh(Shapes.Grid(10, 1.0f, new Color4(0.28f, 0.31f, 0.36f, 1.0f)));
        Mesh cubeMesh = AddMesh(Shapes.ShadedCube());
        Mesh quadMesh = AddMesh(Shapes.Quad(1.9f, 0.34f));
        Mesh sphereMesh = AddMesh(Shapes.ShadedSphere(1.15f, 48, 24));

        AddObject("podea", floorMesh);

        // --- 1. Materialul barei de viață (healthbar.frag) ---
        _barMat = AddMaterial("baraVieții", "procedural.vert", "healthbar.frag")
            .Param("uSegments", 1, 20, 10)
            .Param("uCornerRadius", 0.02f, 0.48f, 0.28f)
            .Param("uPulseSpeed", 1.0f, 12.0f, 5.0f);

        _barMat.Transparent = true;
        _barMat.Uniforms.Set("uHealth", _healthTarget);
        _barMat.Uniforms.Set("uTrail", _healthTarget);
        _barMat.Uniforms.Set("uFlash", 0.0f);
        _barMat.Uniforms.Set("uColorBg", new Vector3(0.10f, 0.12f, 0.16f));
        _barMat.Uniforms.Set("uColorTrail", new Vector3(1.00f, 0.92f, 0.70f));

        // --- 2. Materialul scutului transparent (shield.frag) ---
        _shieldMat = AddMaterial("scut", "procedural.vert", "shield.frag")
            .Param("uBandFreq", 2.0f, 20.0f, 8.0f)
            .Param("uBandSpeed", 0.0f, 8.0f, 2.2f);

        _shieldMat.Transparent = true;
        _shieldMat.Uniforms.Set("uShield", 1.0f);
        _shieldMat.Uniforms.Set("uFlash", 0.0f);
        _shieldMat.Uniforms.Set("uColor", new Vector3(0.20f, 0.78f, 1.00f));
        _shieldMat.Uniforms.Set("uFlashColor", new Vector3(1.00f, 0.95f, 0.80f));

        // --- 3. Obiectele și ierarhia (Bonus: bara și scutul urmăresc personajul) ---
        _hero = AddObject("personaj", cubeMesh);
        _hero.Transform.Position = new Vector3(0.0f, 1.15f, 0.0f);
        _hero.Tint = new Color4(0.82f, 0.85f, 0.92f, 1.0f);

        // Bara de viață este copilul personajului -> îl urmărește automat (WorldMatrix)
        SceneObject healthBar = AddObject("baraVieții", quadMesh, _barMat);
        healthBar.Parent = _hero;
        healthBar.Transform.Position = new Vector3(0.0f, 1.55f, 0.0f);

        // Scutul sferic transparent este tot copilul personajului
        _shield = AddObject("scut", sphereMesh, _shieldMat);
        _shield.Parent = _hero;
        _shield.Spin = new Vector3(0.0f, 25.0f, 0.0f);

        // Inițializare Tween-uri
        _healthTween = Tween.Float(_healthTarget, _healthTarget, 0.25f, Easing.EaseOut);
        _trailTween = Tween.Float(_healthTarget, _healthTarget, 0.45f, Easing.EaseInOut);
        _shieldTween = Tween.Float(1.0f, 1.0f, 0.35f, Easing.EaseInOut);
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);

        // Mișcare ușoară a personajului (cu dt, deci se oprește în pauză) pentru a demonstra ierarhia
        _animTime += dt;
        _hero.Transform.Position = new Vector3(
            MathF.Sin(_animTime * 1.1f) * 1.35f,
            1.15f + MathF.Sin(_animTime * 2.2f) * 0.12f,
            0.0f
        );

        // 1. Pornire / oprire scut cu Space (tranziție lină)
        if (input.WasPressed(ActionToggleShield))
        {
            _shieldActive = !_shieldActive;
            _shieldTween.GoTo(_shieldActive ? 1.0f : 0.0f, 0.35f);
            ConsolePanel.PrintMessage($"scut: {(_shieldActive ? "pornit" : "oprit")}");
        }

        // 2. Lovitură (Z): scutul reduce daunele și clipește; bara pierde viață și lasă o urmă
        if (input.WasPressed(ActionHit))
        {
            float damage = _shieldActive ? 0.08f : 0.22f;
            float previous = _healthTarget;
            _healthTarget = MathF.Max(0.0f, _healthTarget - damage);

            _healthTween.GoTo(_healthTarget, 0.22f);
            _barFlash = 1.0f;

            // Dacă urma era deja ajunsă la nivelul curent, o fixăm la valoarea veche și o reținem 0.35s
            if (_trailTween.Scalar <= previous + 0.005f)
            {
                _trailTween = Tween.Float(previous, previous, 0.4f, Easing.EaseInOut);
            }
            _trailHoldTimer = 0.35f;

            if (_shieldActive)
            {
                _shieldFlash = 1.0f;
            }
        }

        // 3. Vindecare (X)
        if (input.WasPressed(ActionHeal))
        {
            _healthTarget = MathF.Min(1.0f, _healthTarget + 0.20f);
            _healthTween.GoTo(_healthTarget, 0.30f);
            _trailTween.GoTo(_healthTarget, 0.30f);
            _trailHoldTimer = 0.0f;
        }

        // Actualizare Tween-uri și scădere exponențială independentă de FPS: flash *= exp(-k * dt)
        _healthTween.Update(dt);
        _shieldTween.Update(dt);

        if (_trailHoldTimer > 0.0f)
        {
            _trailHoldTimer -= dt;
            if (_trailHoldTimer <= 0.0f)
            {
                _trailTween.GoTo(_healthTarget, 0.45f);
            }
        }
        _trailTween.Update(dt);

        _barFlash *= MathF.Exp(-7.5f * dt);
        _shieldFlash *= MathF.Exp(-6.0f * dt);

        // Actualizare scalare scut în funcție de Tween (dispare complet când e oprit)
        float s = _shieldTween.Scalar;
        _shield.Visible = s > 0.005f;
        _shield.Transform.Scale = new Vector3(0.85f + 0.15f * s);

        // Trimitere valori actualizate către uniforme
        _barMat.Uniforms.Set("uHealth", _healthTween.Scalar);
        _barMat.Uniforms.Set("uTrail", _trailTween.Scalar);
        _barMat.Uniforms.Set("uFlash", _barFlash);

        _shieldMat.Uniforms.Set("uShield", s);
        _shieldMat.Uniforms.Set("uFlash", _shieldFlash);
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Viață țintă    : {_healthTarget * 100f:0}% (curent: {_healthTween.Scalar * 100f:0}%)";
        yield return $"Scut energetic : {(_shieldActive ? "pornit" : "oprit")} ({_shieldTween.Scalar * 100f:0}%)";
    }
}