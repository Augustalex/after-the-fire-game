// The frozen sea under the snow: calm bands of blue, a few long cracks, drifts of snow, and a star of cracks wherever something
// heavy has landed. Everything is wider than a pixel of the low resolution picture, and fades out before it gets thinner.
Shader "After the Fire/Ice"
{
    Properties
    {
        _Deep ("Deep", Color) = (.1, .42, .62, 1)
        _Middle ("Middle", Color) = (.2, .6, .76, 1)
        _Pale ("Pale", Color) = (.42, .78, .88, 1)
        _Crack ("Cracks", Color) = (.86, .96, 1, 1)
        _Drift ("Drifting snow", Color) = (.72, .85, .92, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Deep, _Middle, _Pale, _Crack, _Drift;
        CBUFFER_END

        struct Input
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Spot
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half fog : TEXCOORD2;
        };

        Spot Place(Input input)
        {
            Spot spot;
            UNITY_SETUP_INSTANCE_ID(input);
            spot.world = TransformObjectToWorld(input.position.xyz);
            spot.clip = TransformWorldToHClip(spot.world);
            spot.normal = TransformObjectToWorldNormal(input.normal);
            spot.fog = ComputeFogFactor(spot.clip.z);
            return spot;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Place
            #pragma fragment Paint
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            // Where things have landed: x and z in the world, how far the cracks go, and which way they turn.
            #define MAX_STARS 24
            float4 _IceStars[MAX_STARS];
            int _IceStarCount;

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031, .1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float2 Hash2(float2 p) { return float2(Hash(p), Hash(p + 71.7)); }

            float Noise(float2 p)
            {
                const float2 i = floor(p);
                float2 f = p - i;
                f *= f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            // How far it is to the nearest border between two plates of ice, and a number for that border.
            float2 Border(float2 p)
            {
                const float2 cell = floor(p);
                const float2 inside = p - cell;
                float2 nearest = 0, toNearest = 0;
                float best = 9;
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    const float2 offset = float2(x, z);
                    const float2 to = offset + Hash2(cell + offset) * .8 + .1 - inside;
                    const float d = dot(to, to);
                    if (d < best) { best = d; nearest = offset; toNearest = to; }
                }

                float2 border = float2(9, 0);
                for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    const float2 offset = nearest + float2(x, z);
                    const float2 to = offset + Hash2(cell + offset) * .8 + .1 - inside;
                    if (all(offset == nearest)) continue;
                    const float d = dot((toNearest + to) * .5, normalize(to - toNearest));
                    if (d < border.x) border = float2(d, Hash(min(cell + offset, cell + nearest) * 3.1 + max(cell + offset, cell + nearest)));
                }
                return border;
            }

            // A line that is never thinner than a pixel. It gets fainter instead.
            float Line(float distance, float width, float pixel)
            {
                const float wide = max(width, pixel);
                return smoothstep(wide, wide * .35, distance) * saturate(width / pixel * 1.6);
            }

            float Star(float2 at, float pixel)
            {
                float lines = 0;
                for (int i = 0; i < _IceStarCount; i++)
                {
                    const float4 star = _IceStars[i];
                    const float2 to = at - star.xy;
                    const float far = length(to);
                    if (far > star.z * 1.15) continue;

                    // Seven rays that bend a little and are not equally long, and a ring that ties them together.
                    const float angle = (atan2(to.y, to.x) + star.w) / 6.2831853 * 7 + (Noise(at * 1.7 + star.w) - .5) * .55;
                    const float ray = round(angle);
                    const float length = star.z * (.55 + .6 * Hash(float2(ray - 7 * floor(ray / 7), star.w)));
                    const float away = abs(angle - ray) / 7 * 6.2831853 * far;
                    const float thin = saturate(1 - far / length);
                    lines = max(lines, Line(away, .03 + .07 * thin, pixel) * step(.001, thin));
                    const float ring = star.z * (.34 + .1 * (Hash(float2(floor(angle), star.w + 3)) - .5));
                    lines = max(lines, Line(abs(far - ring), .045, pixel) * step(.3, Hash(float2(floor(angle), star.w + 9))));
                    lines = max(lines, smoothstep(.34, .1, far) * .8);
                }
                return lines;
            }

            half4 Paint(Spot spot) : SV_Target
            {
                const float2 at = spot.world.xz;
                const float3 view = GetWorldSpaceViewDir(spot.world);
                const float distance = length(view);
                const float3 eye = view / distance;

                // As seen from the side a pixel covers more of the ice than from above.
                const float pixel = max(length(fwidth(at)) * .5, .001);
                const float close = saturate(1.6 - pixel * 1.4);

                // Three calm blues, like looking down through clear and cloudy ice.
                const float depth = Noise(at * .075) * .65 + Noise(at * .19 + 40) * .35;
                half3 colour = lerp(_Deep.rgb, _Middle.rgb, smoothstep(.36, .41, depth));
                colour = lerp(colour, _Pale.rgb, smoothstep(.62, .67, depth) * .75);

                // Old cracks run deep: a pale line, and the light that catches its wall below.
                const float2 bent = at + (float2(Noise(at * .6), Noise(at * .6 + 19)) - .5) * .9;
                const float2 crack = Border(bent * .085);
                const float2 below = Border((bent + eye.xz / max(eye.y, .35) * .32) * .085);
                const float open = step(.42, crack.y);
                colour = lerp(colour, _Pale.rgb, Line(below.x / .085, .2, pixel) * step(.42, below.y) * .45 * close);
                colour = lerp(colour, _Crack.rgb, Line(crack.x / .085, .055, pixel) * open * close);
                colour = lerp(colour, _Crack.rgb, Star(at, pixel) * close);

                // Bubbles that froze on their way up.
                const float2 cell = floor(at * .8);
                const float2 bubble = (at * .8 - cell - .2 - Hash2(cell) * .6) / .8;
                colour = lerp(colour, _Crack.rgb, smoothstep(.09, .05, length(bubble)) * step(.8, Hash(cell + 5)) * .55 * saturate(1.4 - pixel * 12));

                // The wind leaves thin drifts of snow.
                const float2 wind = float2(at.x * .8 + at.y * .6, at.y * .8 - at.x * .6) * float2(.05, .24);
                colour = lerp(colour, _Drift.rgb, smoothstep(.66, .74, Noise(wind) * .7 + Noise(wind * 3 + 7) * .3) * .85);

                const Light sun = GetMainLight(TransformWorldToShadowCoord(spot.world));
                const half lit = sun.shadowAttenuation;
                half3 light = sun.color * (.55 + .75 * lit) + SampleSH(half3(0, 1, 0)) * .55;

                // Two slanted streaks of sky, the way anything shiny is drawn. They slide over the ice with the eye.
                const float across = dot(at - _WorldSpaceCameraPos.xz * .55, float2(.83, .56)) * .07;
                const float slide = frac(across);
                const float streak = smoothstep(.02, .035, slide) * smoothstep(.1, .085, slide) + smoothstep(.13, .14, slide) * smoothstep(.17, .16, slide);
                half3 painted = colour * light;
                painted += half3(.16, .18, .18) * streak * lit * close * step(.45, depth);

                // Flat towards the horizon the ice mirrors the haze. Its own blue stays, also below a pink sky.
                const half mirror = pow(1 - saturate(eye.y), 4) * .4;
                painted = lerp(painted, unity_FogColor.rgb, mirror);
                return half4(MixFog(painted, spot.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Place
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            half Depth(Spot spot) : SV_Target { return spot.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma vertex Place
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            half4 Normals(Spot spot) : SV_Target { return half4(normalize(spot.normal), 0); }
            ENDHLSL
        }
    }
}
