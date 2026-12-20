Shader "DungeonsNShops/Hazard"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            struct Varying { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varying Vert(float3 pos : POSITION, float2 uv : TEXCOORD0)
            {
                Varying o;
                o.pos = TransformObjectToHClip(pos);
                o.uv = uv * 2 - 1;
                return o;
            }
            half4 Frag(Varying i) : SV_Target
            {
                float2 p = i.uv;
                float r = length(p);
                clip(1 - r);
                float frost = step(.9, _Tint.b);
                float t = _Time.y * (1 - frost);
                float waves = sin(p.x * 13 + sin(p.y * 10 + t) + t) * sin(14 * p.y + 2 * t + cos(7 * p.x));
                float cracks = pow(saturate(1 - abs(waves)), 16) * frost;
                float edge = smoothstep(.955,.979,r);
                float a = (.39 + .18 * waves + .3 * cracks + .45 * edge) * _Tint.a;
                return half4(_Tint.rgb * (1 + cracks + edge), a);
            }
            ENDHLSL
        }
    }
}
