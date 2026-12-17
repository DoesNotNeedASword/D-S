Shader "DungeonsNShops/Furnace"
{
    Properties
    {
        _BaseMap ("Basalt and lava", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission", Color) = (1.25, 1.15, 1, 1)
        _Heat ("Charge", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Furnace"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
                half _Heat;
            CBUFFER_END
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                half fog : TEXCOORD3;
            };
            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.uv = uv;
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half lava = smoothstep(.14h,.46h,paint.r - .48h*paint.b);
                half3 n = normalize(i.normal);
                half3 v = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                half rim = pow(1 - saturate(dot(n,v)), 3);
                half3 rock = paint * (.64h + .63h * saturate(dot(n,sun.direction)));
                rock += rim * half3(.15h,.045h,.035h);
                float t = _Time.y;
                float flow = 12*i.world.y - 5*t + sin(9*i.world.x + 2*t);
                half fire = 1.10h + .18h*sin(flow) + .11h*sin(7*t) + 1.3h*_Heat;
                half3 emission = _EmissionColor.rgb * paint * fire;
                emission.g += .085h * paint.r * (1+_Heat);
                half3 color = lerp(rock, emission, lava) + half3(.38h,.10h,.015h)*_Heat*rim;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
