Shader "DungeonsNShops/Embers"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, float4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.color = color;
                o.uv = uv*2-1;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half2 p = i.uv;
                half smoke = 1-step(.52h,i.color.r);
                p.x += (1-smoke)*.18h*sin(4*p.y + 7*_Time.y);
                half r = dot(p,p);
                half tongue = abs(p.x)*(1.55h+.62h*p.y) + abs(p.y)*.87h;
                half shape = lerp(1-smoothstep(.22h,1,tongue),pow(saturate(1-r),2),smoke);
                half3 color = i.color.rgb * lerp(1.7h,1,smoke);
                return half4(color,i.color.a*shape);
            }
            ENDHLSL
        }
    }
}
