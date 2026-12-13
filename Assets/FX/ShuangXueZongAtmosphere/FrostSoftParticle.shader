
Shader "ShuangXueZong/Soft Atmosphere Particle"
{
    Properties
    {
        _MainTex ("Soft Mask", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination Blend", Float) = 10
        _FogDensity ("Fog Density", Float) = 0.0045
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha [_DstBlend]
        Cull Off
        ZWrite Off
        ColorMask RGB

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _FogDensity;

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.world = mul(unity_ObjectToWorld, input.position).xyz;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float distanceInFog = distance(input.world, _WorldSpaceCameraPos) * _FogDensity;
                half transmission = exp(-distanceInFog * distanceInFog);
                half opacity = tex2D(_MainTex, input.uv).a * input.color.a * transmission;
                return half4(input.color.rgb, opacity);
            }
            ENDCG
        }
    }
    Fallback Off
}