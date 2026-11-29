#version 330 core

in vec3 vColor;
in vec2 vUV;

uniform bool uShowUV;
uniform float uTime;
uniform float uHealth;         // nivelul curent al vietii [0..1]
uniform float uTrail;          // nivelul urmei pierdute [0..1]
uniform float uFlash;          // impuls la lovitura [0..1]
uniform int uSegments;         // numarul de segmente ale barei
uniform float uCornerRadius;   // raza colturilor rotunjite
uniform float uPulseSpeed;     // viteza pulsatiei sub 25% viata
uniform vec3 uColorBg;         // culoarea fundalului barei
uniform vec3 uColorTrail;      // culoarea urmei pierdute

out vec4 FragColor;

// Distanta cu semn (SDF) catre un dreptunghi cu colturi rotunjite centrat in origine
float sdRoundedBox(vec2 p, vec2 b, float r)
{
    vec2 q = abs(p) - b + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void main()
{
    if (uShowUV)
    {
        FragColor = vec4(vUV, 0.0, 1.0);
        return;
    }

    // Coordonate centrate in [-0.5, 0.5], corectate dupa raportul de aspect al Quad-ului (1.9 x 0.34)
    vec2 aspect = vec2(1.9 / 0.34, 1.0);
    vec2 p = (vUV - 0.5) * aspect;
    vec2 halfSize = vec2(0.49, 0.44) * aspect;
    float radius = clamp(uCornerRadius, 0.0, halfSize.y * 0.95);

    // 1. Conturul exterior (dreptunghi rotunjit) cu margine neteda
    float dOuter = sdRoundedBox(p, halfSize, radius);
    float aa = max(fwidth(dOuter), 0.002);
    float outerAlpha = 1.0 - smoothstep(-aa, aa, dOuter);
    if (outerAlpha <= 0.001)
        discard;

    // 2. Interiorul barei (cu o rama subtire)
    float border = 0.055;
    float dInner = sdRoundedBox(p, halfSize - border, max(radius - border, 0.0));
    float innerMask = 1.0 - smoothstep(-aa, aa, dInner);

    // 3. Impartirea in uSegments segmente cu spatiu neted intre ele
    float segMask = 1.0;
    if (uSegments > 1)
    {
        float xNorm = clamp((vUV.x - 0.02) / 0.96, 0.0, 1.0);
        float segPos = fract(xNorm * float(uSegments));
        // Distantele fata de marginile celulei: 0 la margine, 0.5 la mijloc
        float distToGap = min(segPos, 1.0 - segPos);
        float gapWidth = 0.045;
        float gapAA = max(fwidth(segPos), 0.01);
        segMask = smoothstep(gapWidth - gapAA, gapWidth + gapAA, distToGap);
    }

    // 4. Culoarea in functie de viata: rosu (<25%) -> galben (~50%) -> verde (>75%)
    vec3 colRed    = vec3(0.95, 0.20, 0.18);
    vec3 colYellow = vec3(0.98, 0.80, 0.15);
    vec3 colGreen  = vec3(0.18, 0.88, 0.38);

    vec3 healthColor = mix(colRed, colYellow, smoothstep(0.20, 0.50, uHealth));
    healthColor = mix(healthColor, colGreen, smoothstep(0.50, 0.80, uHealth));

    // Pulsatie sub 25% viata (folosind uTime)
    if (uHealth < 0.25 && uHealth > 0.001)
    {
        float lowFactor = 1.0 - smoothstep(0.18, 0.25, uHealth);
        float pulse = 0.5 + 0.5 * sin(uTime * uPulseSpeed);
        healthColor = mix(healthColor, vec3(1.0, 0.95, 0.95), lowFactor * pulse * 0.55);
    }

    // 5. Masca pentru portiunea plina si urma pierduta (cu margini netede)
    float uAA = max(fwidth(vUV.x), 0.002);
    float healthFill = 1.0 - smoothstep(uHealth - uAA, uHealth + uAA, vUV.x);
    float trailFill  = 1.0 - smoothstep(uTrail - uAA, uTrail + uAA, vUV.x);

    // Urma este vizibila doar intre uHealth si uTrail
    float trailOnly = max(0.0, trailFill - healthFill);

    vec3 innerColor = uColorBg;
    innerColor = mix(innerColor, uColorTrail, trailOnly * segMask);
    innerColor = mix(innerColor, healthColor, healthFill * segMask);

    // Flash alb la lovitura (uFlash scade exponential din C#)
    innerColor = mix(innerColor, vec3(1.0), clamp(uFlash, 0.0, 1.0) * 0.75);

    // Rama exterioara deschisa la culoare
    vec3 borderColor = mix(vec3(0.65, 0.70, 0.78), vec3(1.0), clamp(uFlash, 0.0, 1.0));
    vec3 finalColor = mix(borderColor, innerColor, innerMask);

    FragColor = vec4(finalColor * vColor, outerAlpha);
}