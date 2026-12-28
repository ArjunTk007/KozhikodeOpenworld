Shader "Hidden/Kozhikode/CoastalHaze"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _Mist, _LightDir;
            float3 _Air, _Glow;
            struct Varyings { float4 pos : SV_POSITION; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.pos = GetFullScreenTriangleVertexPosition(id);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.pos);
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (depth <= 0) discard;
                #else
                    if (depth >= 1) discard;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 endPoint = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 ray = endPoint - _WorldSpaceCameraPos;
                float d = max(length(ray),0.001);
                float viewSun = saturate(dot(ray/d, _LightDir.xyz));
                // Integrate the exponential layer between camera and surface.
                float a = clamp((_WorldSpaceCameraPos.y - 10) * _Mist.y,-0.8,8);
                float b = clamp((endPoint.y - 10) * _Mist.y,-0.8,8);
                float air = abs(b-a)<0.001 ? exp(-a) : (exp(-a)-exp(-b))/(b-a);
                float path = max(0,d-7) * smoothstep(0,45,d);
                float tau = path * _Mist.x * (0.35 + 0.65*air);
                float3 tint = _Air + _Glow * (0.18*pow(viewSun,5) + 0.46*pow(viewSun,32));
                return half4(tint,1-exp(-tau));
            }
            ENDHLSL
        }
    }
}
