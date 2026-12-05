#version 330 core

in vec3 vColor;
in vec2 vUV;
in vec3 vLocalPos;

uniform bool uShowUV;
uniform float uTime;
uniform float uShield;       // factorul de activare al scutului [0..1]
uniform float uFlash;        // impuls luminos cand scutul absoarbe o lovitura [0..1]
uniform float uBandFreq;     // frecventa benzilor de energie
uniform float uBandSpeed;    // viteza de deplasare a benzilor
uniform vec3 uColor;         // culoarea de baza a scutului
uniform vec3 uFlashColor;    // culoarea la impact

out vec4 FragColor;

void main()
{
    if (uShowUV)
    {
        FragColor = vec4(vUV, 0.0, 0.85);
        return;
    }

    // Benzi energetice animate pe suprafata sferei (folosind vLocalPos.y si uTime)
    float wavePhase = vLocalPos.y * uBandFreq - uTime * uBandSpeed;
    float s = 0.5 + 0.5 * sin(wavePhase);
    float bands = smoothstep(0.55, 0.92, s);

    // O a doua unda fina diagonala pentru efect energetic
    float wave2 = 0.5 + 0.5 * sin((vLocalPos.x + vLocalPos.y) * (uBandFreq * 0.6) + uTime * (uBandSpeed * 0.7));
    float shimmer = smoothstep(0.65, 0.98, wave2) * 0.4;

    float energy = clamp(bands + shimmer, 0.0, 1.0);

    // Culoarea si transparenta scutului (include impulsul la lovitura)
    vec3 baseCol = mix(uColor * 0.65, uColor * 1.35, energy);
    vec3 finalCol = mix(baseCol, uFlashColor, clamp(uFlash, 0.0, 1.0) * 0.8);

    float alpha = (0.14 + 0.34 * energy + 0.35 * clamp(uFlash, 0.0, 1.0)) * clamp(uShield, 0.0, 1.0);

    FragColor = vec4(finalCol * vColor, alpha);
}