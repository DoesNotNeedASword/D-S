Shader "DungeonsNShops/Distillate"
{
    Properties
    {
        _LiquidColor("Distillate",Color) = (.16,.66,.44,1)
        _Flow("Spoon and time",Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _LiquidColor;
                float4 _Flow;
            CBUFFER_END
            struct Varyings { float4 position: SV_POSITION; float2 plane: TEXCOORD0; };
            Varyings Vert(float3 p:POSITION)
            {
                Varyings o;
                o.position = TransformObjectToHClip(p);
                o.plane = p.xz;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 v=i.plane/float2(.346,.327);
                float t=_Time.y;
                float radius=length(v);
                float arc=atan2(v.y,v.x+.0001);
                half swirl=sin(19*radius+arc*3-t*1.8-_Flow.w*3);
                half wave=sin(70*length(i.plane-_Flow.xy)-t*6)*_Flow.z;
                half gloss=pow(saturate(.46+.42*swirl+.22*wave),6);
                half edge=smoothstep(.88,.96,radius);
                return half4(_LiquidColor.rgb*(.84+.14*swirl+.09*wave+.18*_Flow.z)+.54*gloss+edge*.12,1);
            }
            ENDHLSL
        }
    }
}
