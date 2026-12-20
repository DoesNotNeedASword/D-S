Shader "DungeonsNShops/Placement"
{
    Properties { _Tint ("Tint", Color) = (0,1,0,0.6) }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; half shade : TEXCOORD0; };
            Varyings vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Varyings output;
                output.position = TransformObjectToHClip(p);
                output.shade = .64h + .36h * dot(TransformObjectToWorldNormal(n), normalize(float3(.25, .85, -.46)));
                return output;
            }
            half4 frag(Varyings input) : SV_Target { return half4(_Tint.rgb * input.shade, _Tint.a); }
            ENDHLSL
        }
    }
}
