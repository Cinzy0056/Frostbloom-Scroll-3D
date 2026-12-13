
Shader "ShuangXueZong/Overcast Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.58, 0.68, 0.79, 1)
        _Horizon ("Horizon", Color) = (0.87, 0.92, 0.96, 1)
        _Below ("Below Horizon", Color) = (0.76, 0.85, 0.93, 1)
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            half4 _Zenith, _Horizon, _Below;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float4 vertex : POSITION)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(vertex);
                output.direction = vertex.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half y = normalize(input.direction).y;
                half4 sky = lerp(_Horizon, _Zenith, smoothstep(0.0, 0.92, y));
                return lerp(sky, _Below, smoothstep(0.0, 0.72, -y));
            }
            ENDCG
        }
    }
    Fallback Off
}