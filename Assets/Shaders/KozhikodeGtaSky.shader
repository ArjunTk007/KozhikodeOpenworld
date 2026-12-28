Shader "Kozhikode/GTA Skybox Clouds"
{
    Properties
    {
        _Density ("Cloud field", 3D) = "" {}
        _SkyTopColor ("Sky Top Color", Color) = (0.14, 0.42, 0.78, 1)
        _SkyHorizonColor ("Sky Horizon Color", Color) = (0.68, 0.83, 0.94, 1)
        _GroundColor ("Ground Color", Color) = (0.22, 0.24, 0.26, 1)
        _SunDir ("Sun Direction", Vector) = (0.4, 0.6, 0.3, 0)
        _SunColor ("Sun Color", Color) = (1.0, 0.94, 0.82, 1)
        _SunIntensity ("Sun Intensity", Float) = 1.2
        _CloudLitColor ("Cloud Lit Color", Color) = (1.0, 0.98, 0.95, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.48, 0.56, 0.66, 1)
        _Cloudiness ("Cloudiness", Range(0, 1)) = 0.35
        _CloudTime ("Cloud Time", Float) = 0
        _NightAmount ("Night Amount", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half4 _SkyTopColor;
            half4 _SkyHorizonColor;
            half4 _GroundColor;
            float3 _SunDir;
            half4 _SunColor;
            float _SunIntensity;
            half4 _CloudLitColor;
            half4 _CloudShadowColor;
            float _Cloudiness;
            float _CloudTime;
            float _NightAmount;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewDir : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewDir = v.vertex.xyz;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbmClouds(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                float2 shift = float2(17.1, 31.7);
                for (int i = 0; i < 4; i++)
                {
                    v += amp * noise2D(p);
                    p = p * 2.06 + shift;
                    amp *= 0.5;
                }
                return v;
            }

            sampler3D _Density;
            float _UseVolume;

            float layer(float3 p, bool detail)
            {
                float h = (p.y - 950.0) / 540.0;
                float envelope = smoothstep(0.0,0.13,h) * (1.0-smoothstep(0.45,1.0,h));
                float3 uv = p / 3600.0;
                float body = tex3Dlod(_Density,float4(uv,0)).r;
                float erosion = detail ? tex3Dlod(_Density,float4(uv.zxy * 4.27 + float3(0,_CloudTime*.0007,0),0)).r : .5;
                float field = body + (erosion - 0.5)*0.42;
                return saturate((field - lerp(.61,.205,_Cloudiness) - .21*(1-envelope))*5) * envelope;
            }

            float3 cumulus(float3 sky, float3 dir, float3 sun, float alignment, float2 pixel)
            {
                float3 origin = _WorldSpaceCameraPos + float3(_CloudTime*6,0,_CloudTime*2);
                float inv = 1/max(.07,dir.y);
                float start = max(0,(950-origin.y)*inv);
                int steps = dir.y < .27 ? 32 : 22;
                float stepSize = max(0,(1490-origin.y)*inv-start)/steps;
                float jitter = frac(52.982 * frac(dot(pixel,float2(.06711056,.00583715))));
                float3 pos = origin + dir*(start + (.38+.24*jitter)*stepSize);
                float3 advance = dir * stepSize;
                float3 nearSun = sun * 85;
                float3 farSun = sun * 235;
                float transmission = 1;
                float3 sum = 0;
                float rim = pow(alignment,12)*_SunIntensity;
                [loop] for(int j=0;j<steps;j++)
                {
                    float density = layer(pos,true);
                    [branch] if(density>.003)
                    {
                        // The light ray contributes no density beyond the cloud ceiling.
                        float shade = layer(pos+nearSun,false);
                        [branch] if (pos.y + farSun.y < 1490)
                            shade += 1.45*layer(pos+farSun,false);
                        float sunlight = exp(-1.65*shade);
                        float height = saturate((pos.y-950)/540);
                        float3 light = lerp(_CloudShadowColor.rgb * (.65+.50*height),
                            _CloudLitColor.rgb, sunlight*(.63+.34*height));
                        light += _SunColor.rgb * sunlight*(rim*.75 + _SunIntensity*.09);
                        float opacity = 1-exp(-density*stepSize*.014);
                        sum += transmission * opacity * light;
                        transmission *= 1-opacity;
                        if(transmission<.015) break;
                    }
                    pos += advance;
                }
                return lerp(sky, sum+transmission*sky, .97*smoothstep(.07,.21,dir.y));
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.viewDir);
                float3 sunDir = normalize(_SunDir);

                // Base sky / ground gradient
                float up = dir.y;
                float skyT = pow(saturate(up), 0.45);
                half3 sky = lerp(_SkyHorizonColor.rgb, _SkyTopColor.rgb, skyT);
                if (up < 0.0)
                {
                    sky = lerp(_SkyHorizonColor.rgb, _GroundColor.rgb, saturate(-up * 4.5));
                }

                // Sun halo + disc
                float sunDot = saturate(dot(dir, sunDir));
                float sunHalo = pow(sunDot, 9.0) * 0.16 + pow(sunDot, 180.0) * 0.64;
                float sunDisc = smoothstep(0.99986, 0.99996, sunDot) * 4.5;
                float aboveHorizon = smoothstep(-0.08, 0.08, up);
                sky += _SunColor.rgb * (sunHalo + sunDisc) * _SunIntensity * aboveHorizon;

                // Night stars & subtle moon
                if (_NightAmount > 0.01 && up > 0.02)
                {
                    float2 starUv = dir.xz / (up + 0.35) * 140.0;
                    float starNoise = hash21(floor(starUv));
                    float star = smoothstep(0.9955, 0.9998, starNoise) * _NightAmount * smoothstep(0.02, 0.28, up);
                    sky += half3(0.85, 0.90, 1.0) * star * 0.36;

                    float moonDot = max(0.0, dot(dir, -sunDir));
                    float moonDisc = smoothstep(0.99984, 0.99995, moonDot) * _NightAmount;
                    sky += half3(0.85, 0.90, 1.0) * moonDisc * 1.6;
                }

                if (_UseVolume > .5)
                {
                    [branch] if (up > .07) sky = cumulus(sky,dir,sunDir,sunDot,i.pos.xy);
                }
                else if (up > 0.01)
                {
                    float2 cloudUv = dir.xz / (up + 0.16) * 1.35 + float2(_CloudTime * 0.0035, _CloudTime * 0.0014);
                    float n = fbmClouds(cloudUv);
                    float detail = noise2D(cloudUv * 3.4 - float2(_CloudTime * 0.002, 0.0));
                    float density = n * 0.78 + detail * 0.22;

                    float coverage = lerp(0.57, 0.185, _Cloudiness);
                    float cloudMask = smoothstep(coverage, coverage + 0.18, density);
                    float horizonFade = smoothstep(0.01, 0.18, up);
                    cloudMask *= horizonFade * lerp(0.91, 1.0, _Cloudiness);

                    // Sunlit edges around denser, cooler cloud cores.
                    float sunWrap = 0.83 - 0.62 * smoothstep(coverage, coverage + 0.32, density)
                        + 0.23 * detail + 0.22 * pow(sunDot, 6.0) * (1.0 - _Cloudiness);
                    half3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudLitColor.rgb, saturate(sunWrap));
                    sky = lerp(sky, cloudCol, cloudMask);
                }

                return half4(sky, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
