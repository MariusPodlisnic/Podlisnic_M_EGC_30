#version 330 core

in vec3 vWorldPos;
in vec3 vNormal;
in vec3 vBase;

// Uniformele cadrului (trimise automat de Game si Scene)
uniform vec3 uViewPos;
uniform vec3 uLightPos;      // sursa 2: lumina punctiforma (felinarul)
uniform vec3 uLightColor;
uniform vec3 uAttenuation;   // (kc, kl, kq), controlata de tasta G
uniform bool uBlinn;         // Blinn-Phong vs Phong (tasta B)

// Uniformele scenei / materialului
uniform float uTimeOfDay;    // fractia zilei (0 = miezul noptii, 0.25 = rasarit, 0.5 = amiaza, 0.75 = apus)
uniform float uWaterLevel;   // Param: nivelul apei
uniform float uSnowLevel;    // Param: altitudinea zapezii
uniform float uRockSlope;    // Param: pragul de panta pentru stanca
uniform float uValleyAO;     // Param: intensitatea umbrelor in vai (bonus)
uniform float uIsTerrain;    // 1.0 pentru teren, 0.0 pentru obiectele de decor

out vec4 FragColor;

const float PI = 3.14159265;

float calcSpecular(vec3 N, vec3 L, vec3 V, float shininess)
{
    if (uBlinn)
    {
        vec3 H = normalize(L + V);
        return pow(max(dot(N, H), 0.0), 4.0 * shininess);
    }
    vec3 R = reflect(-L, N);
    return pow(max(dot(R, V), 0.0), shininess);
}

void main()
{
    vec3 N = normalize(vNormal);
    vec3 V = normalize(uViewPos - vWorldPos);

    // --- 1. Culoarea si proprietatile materialului (teren vs obiecte) ---
    vec3 baseColor = vBase;
    float kd = 0.85;
    float ks = 0.35;
    float shininess = 32.0;
    float valleyFactor = 1.0;

    if (uIsTerrain > 0.5)
    {
        float h = vWorldPos.y;
        float flatness = clamp(dot(N, vec3(0.0, 1.0, 0.0)), 0.0, 1.0); // N.y

        // Bonus: apa plata si lucioasa (speculara puternica)
        if (h <= uWaterLevel + 0.015)
        {
            N = vec3(0.0, 1.0, 0.0);
            float shallow = smoothstep(uWaterLevel - 0.12, uWaterLevel + 0.015, h);
            baseColor = mix(vec3(0.05, 0.22, 0.45), vec3(0.10, 0.40, 0.58), shallow);
            kd = 0.55;
            ks = 1.25;
            shininess = 128.0;
        }
        else
        {
            // Culori in functie de inaltime: nisip -> iarba -> zapada
            vec3 sand  = vec3(0.76, 0.70, 0.50);
            vec3 grass = vec3(0.20, 0.48, 0.18);
            vec3 rock  = vec3(0.42, 0.40, 0.38);
            vec3 snow  = vec3(0.92, 0.95, 0.98);

            float tGrass = smoothstep(uWaterLevel + 0.02, uWaterLevel + 0.24, h);
            vec3 col = mix(sand, grass, tGrass);

            // Panta abrupta (N.y mic) devine stanca
            float rockMask = 1.0 - smoothstep(uRockSlope - 0.12, uRockSlope + 0.08, flatness);
            col = mix(col, rock, rockMask);

            // Zapada la altitudine mare (mai putin pe peretii foarte abrupti)
            float snowMask = smoothstep(uSnowLevel - 0.22, uSnowLevel + 0.22, h) * smoothstep(0.45, 0.72, flatness);
            col = mix(col, snow, snowMask);

            baseColor = col;
            kd = 0.90;
            ks = mix(0.08, 0.35, snowMask);
            shininess = mix(12.0, 48.0, snowMask);

            // Bonus: umbrele dealurilor aproximate cu lumina ambientala mai slaba in vai
            float heightAO = smoothstep(uWaterLevel, uSnowLevel, h);
            valleyFactor = mix(1.0 - uValleyAO, 1.0, heightAO);
        }
    }

    // --- 2. Sursa 1: Soarele (lumina directionala, ciclu zi-noapte) ---
    float phase = fract(uTimeOfDay);
    float angle = (phase - 0.25) * 2.0 * PI;
    vec3 sunDir = normalize(vec3(cos(angle), sin(angle), -0.35));

    // Inaltimea soarelui pe cer: > 0 ziua, <= 0 noaptea
    float sunElevation = sunDir.y;
    float dayAmount = smoothstep(-0.10, 0.20, sunElevation);

    // Culoare calda spre orizont, alba-aurie la amiaza
    float warmth = 1.0 - smoothstep(0.0, 0.42, max(sunElevation, 0.0));
    vec3 sunColor = mix(vec3(1.0, 0.97, 0.90), vec3(1.0, 0.45, 0.16), warmth) * dayAmount;

    float sunDiff = max(dot(N, sunDir), 0.0);
    float sunSpec = sunDiff > 0.0 ? calcSpecular(N, sunDir, V, shininess) : 0.0;
    vec3 sunContrib = (kd * sunDiff * baseColor + ks * sunSpec) * sunColor;

    // Lumina ambientala: scade noaptea si capata o tenta albastra rece
    vec3 nightAmbient = vec3(0.04, 0.06, 0.12);
    vec3 dayAmbient   = mix(vec3(0.24, 0.26, 0.30), vec3(0.28, 0.20, 0.16), warmth * 0.5);
    vec3 ambient = mix(nightAmbient, dayAmbient, dayAmount) * baseColor * valleyFactor;

    // --- 3. Sursa 2: Felinarul / lumina punctiforma (cu atenuare) ---
    vec3 toLight = uLightPos - vWorldPos;
    float d = length(toLight);
    vec3 L = normalize(toLight);
    float attenuation = 1.0 / (uAttenuation.x + uAttenuation.y * d + uAttenuation.z * d * d);

    float pointDiff = max(dot(N, L), 0.0);
    float pointSpec = pointDiff > 0.0 ? calcSpecular(N, L, V, shininess) : 0.0;
    // Felinarul devine mai puternic pe timp de noapte
    float lampBoost = mix(1.25, 0.45, dayAmount);
    vec3 pointContrib = attenuation * lampBoost * (kd * pointDiff * baseColor + ks * pointSpec) * uLightColor;

    vec3 finalColor = ambient + sunContrib + pointContrib;
    FragColor = vec4(finalColor, 1.0);
}