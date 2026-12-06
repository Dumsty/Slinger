// Raymarched volumetric clouds for URP.
//
// Put this material on a big box (a scaled cube) high above the arena.
// Every pixel that looks through the box marches a ray through a cloud
// layer built from a 3D noise texture, lit by the scene's sun
// (main directional light). Clouds drift with the wind over time.
//
// Set up automatically by Tools > Slingers > Add Clouds Over Arena.
Shader "Slingers/VolumetricClouds"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("3D Noise (made by the setup tool)", 3D) = "white" {}

        [Header(Shape)]
        _Coverage   ("Coverage (how much sky is cloudy)", Range(0, 1)) = 0.5
        _Softness   ("Edge Softness", Range(0.02, 1)) = 0.25
        _NoiseScale ("Cloud Size (smaller = bigger clouds)", Float) = 0.004
        _DetailScale("Detail Size", Float) = 4
        _DetailStrength("Detail Strength", Range(0, 1)) = 0.35
        _EdgeFade   ("Fade Near Box Edges", Range(0.01, 0.5)) = 0.25

        [Header(Look)]
        _Density    ("Thickness", Range(0, 0.2)) = 0.05
        _CloudColor ("Lit Colour", Color) = (1, 1, 1, 1)
        _ShadowColor("Shadow Colour", Color) = (0.55, 0.62, 0.75, 1)
        _SunStrength("Sun Strength", Range(0, 3)) = 1.2
        _SilverLining("Silver Lining (glow towards sun)", Range(0, 3)) = 1

        [Header(Motion)]
        _Wind       ("Wind (x, z in m/s)", Vector) = (6, 0, 2, 0)

        [Header(Quality)]
        [IntRange] _Steps     ("Steps (more = nicer, slower)", Range(8, 64)) = 28
        [IntRange] _LightSteps("Light Steps", Range(1, 8)) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Clouds"
            Tags { "LightMode" = "UniversalForward" }

            // Draw the far side of the box so it still works when the camera
            // is close to (or inside) it. Premultiplied alpha.
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE3D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float  _Coverage;
                float  _Softness;
                float  _NoiseScale;
                float  _DetailScale;
                float  _DetailStrength;
                float  _EdgeFade;
                float  _Density;
                float4 _CloudColor;
                float4 _ShadowColor;
                float  _SunStrength;
                float  _SilverLining;
                float4 _Wind;
                float  _Steps;
                float  _LightSteps;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            // World-space box from the object's transform (unit cube, no rotation).
            void GetBox(out float3 bmin, out float3 bmax)
            {
                float3 c = TransformObjectToWorld(float3(0, 0, 0));
                float3 h = float3(length(UNITY_MATRIX_M._m00_m10_m20),
                                  length(UNITY_MATRIX_M._m01_m11_m21),
                                  length(UNITY_MATRIX_M._m02_m12_m22)) * 0.5;
                bmin = c - h;
                bmax = c + h;
            }

            // Where a ray enters and leaves the box (t values along the ray).
            float2 RayBox(float3 ro, float3 rd, float3 bmin, float3 bmax)
            {
                float3 inv = 1.0 / rd;
                float3 t0 = (bmin - ro) * inv;
                float3 t1 = (bmax - ro) * inv;
                float3 tmin = min(t0, t1);
                float3 tmax = max(t0, t1);
                float tNear = max(max(tmin.x, tmin.y), tmin.z);
                float tFar  = min(min(tmax.x, tmax.y), tmax.z);
                return float2(max(tNear, 0), tFar);
            }

            float Density(float3 p, float3 bmin, float3 bmax, bool cheap)
            {
                float3 size = bmax - bmin;
                float h = saturate((p.y - bmin.y) / size.y);

                // Rounded bottoms, softer tops.
                float heightShape = saturate(h * 5.0) * saturate((1.0 - h) * 2.5);

                // Fade out towards the box sides so there's no hard edge.
                float2 e = min(p.xz - bmin.xz, bmax.xz - p.xz) / (size.xz * 0.5);
                float edge = saturate(min(e.x, e.y) / _EdgeFade);

                float3 wind = float3(_Wind.x, 0, _Wind.z) * _Time.y;
                float3 q = (p + wind) * _NoiseScale;
                float4 n = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, q, 0);
                float shape = n.r;

                if (!cheap)
                {
                    float detail = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                                                        q * _DetailScale + 0.37, 0).g;
                    shape -= (1.0 - detail) * _DetailStrength * 0.5;
                }

                float d = saturate((shape - (1.0 - _Coverage)) / _Softness);
                return d * heightShape * edge;
            }

            // How much sunlight reaches point p through the clouds above it.
            float SunTransmittance(float3 p, float3 L, float3 bmin, float3 bmax)
            {
                float stepLen = (bmax.y - bmin.y) / max(_LightSteps, 1) * 0.6;
                float sum = 0;
                [loop] for (int i = 1; i <= (int)_LightSteps; i++)
                    sum += Density(p + L * (stepLen * i), bmin, bmax, true);
                return exp(-sum * stepLen * _Density);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 bmin, bmax;
                GetBox(bmin, bmax);

                float3 ro = GetCameraPositionWS();
                float3 rd = normalize(i.positionWS - ro);
                float2 t = RayBox(ro, rd, bmin, bmax);
                if (t.y <= t.x) return 0;

                // Very long grazing rays near the horizon get capped.
                float len = min(t.y - t.x, (bmax.y - bmin.y) * 8.0);
                int steps = (int)_Steps;
                float stepLen = len / steps;

                // Jitter the start a little per pixel to hide banding.
                float2 px = i.positionCS.xy;
                float jitter = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));

                Light sun = GetMainLight();
                float3 L = sun.direction;
                float3 sunCol = sun.color * _SunStrength;
                float towardSun = saturate(dot(rd, L));
                float phase = 0.75 + _SilverLining * pow(towardSun, 8.0);

                float T = 1.0;      // how much of what's behind still shows through
                float3 col = 0;

                [loop] for (int s = 0; s < steps; s++)
                {
                    float3 p = ro + rd * (t.x + (s + jitter) * stepLen);
                    float d = Density(p, bmin, bmax, false);
                    if (d > 0.001)
                    {
                        float h = saturate((p.y - bmin.y) / (bmax.y - bmin.y));
                        float sunT = SunTransmittance(p, L, bmin, bmax);
                        float3 ambient = lerp(_ShadowColor.rgb, _CloudColor.rgb, h * 0.7 + 0.3);
                        float3 lit = ambient * 0.6 + _CloudColor.rgb * sunCol * sunT * phase;

                        float sampleT = exp(-d * stepLen * _Density);
                        col += T * (1.0 - sampleT) * lit;
                        T *= sampleT;
                        if (T < 0.02) break;
                    }
                }

                return half4(col, 1.0 - T);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
