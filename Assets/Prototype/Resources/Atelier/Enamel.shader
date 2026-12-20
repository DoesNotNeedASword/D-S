Shader "DungeonsNShops/Enamel"
{
    Properties
    {
        [MainTexture] _BaseMap ("Painted atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Accent",Color) = (1,1,1,1)
        _SurfaceKind ("Finish", Float) = 0
        _StringOffset ("Bowstring pull", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "PaintedProps"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _SurfaceKind;
                float4 _StringOffset;
            CBUFFER_END
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normal : TEXCOORD2;
                float3 local : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Varyings Vert(float3 p : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                // Only the central ring of the string follows the nock.
                if (_SurfaceKind < 0 && abs(p.x) > .25 && abs(p.y) < .001) p += _StringOffset.xyz;
                o.world = TransformObjectToWorld(p);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.local = p;
                o.uv = uv;
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half luma = dot(paint,half3(.24h,.66h,.10h));
                paint = max(0, lerp(luma.xxx,paint,1.10h));
                half sunlit = saturate(dot(n,sun.direction))*sun.shadowAttenuation;
                half3 base = paint * (.76h + .14h*n.y + .45h*sunlit*sun.color);
                half rim = pow(1-saturate(dot(n,view)),3);
                half spec = pow(saturate(dot(n,normalize(sun.direction+view))),32) * sun.shadowAttenuation;
                base += min(paint, .35h) * (.13h*rim+.13h*spec);
                if (_SurfaceKind > 2.5h)
                {
                    // Embossed coins share a single atlas for all denominations.
                    base = (1.52h*luma+.02h+spec*.25h) * _BaseColor.rgb;
                }
                else if (_SurfaceKind > 1.5h)
                {
                    half heat = smoothstep(.16h,.55h,paint.r-paint.b);
                    base += heat * paint * (1.0h+.28h*sin(_Time.y*4));
                }
                else if (_SurfaceKind > .5h)
                {
                    // Preserve the cork, leather sling and metal foot while tinting the glass contents.
                    float h = i.local.y;
                    half leather = smoothstep(.024h,.073h,paint.r-max(paint.g,paint.b));
                    half liquid = (1-smoothstep(-.074,-.033,h))*smoothstep(-.46,-.412,h)*(1-leather);
                    liquid *= 1-smoothstep(.05h,.13h,paint.b-paint.r)*smoothstep(.35h,.52h,luma);
                    half3 dye = _BaseColor.rgb * (.52h+1.75h*luma+rim*.40h+.055h*sin(27*h+_Time.y*2.2));
                    half meniscus = 1-smoothstep(.0h,.013h,abs(h+.079h));
                    base = lerp(base,dye+meniscus*_BaseColor.rgb*.62h,liquid);
                    base += (rim*.21h + spec*.52h) * (1-leather) * (1-smoothstep(.10,.23,h));
                }
                return half4(MixFog(base,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
