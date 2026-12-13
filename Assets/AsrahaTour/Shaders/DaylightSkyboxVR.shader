Shader "AsrahaTour/DaylightSkyboxVR"
{
    Properties
    {
        _SkyTopColor ("Sky Zenith Color", Color) = (0.44, 0.66, 0.88, 1)
        _SkyMidColor ("Sky Mid Color", Color) = (0.67, 0.81, 0.93, 1)
        _HorizonColor ("Horizon Haze Color", Color) = (0.87, 0.85, 0.79, 1)
        _GroundColor ("Ground Horizon Color", Color) = (0.56, 0.53, 0.46, 1)
        _SunDir ("Sun Direction", Vector) = (0.32, 0.58, 0.75, 0)
        _SunColor ("Sun Glow Color", Color) = (1.0, 0.96, 0.86, 1)
        _Exposure ("Exposure", Range(0.5, 2.0)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"

            fixed4 _SkyTopColor;
            fixed4 _SkyMidColor;
            fixed4 _HorizonColor;
            fixed4 _GroundColor;
            float4 _SunDir;
            fixed4 _SunColor;
            half _Exposure;

            struct appdata_t
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float y = d.y;

                fixed3 skyCol;
                if (y >= 0.0)
                {
                    float horizonMix = pow(saturate(1.0 - y), 3.4);
                    float zenithMix = smoothstep(0.08, 0.78, y);
                    fixed3 upper = lerp(_SkyMidColor.rgb, _SkyTopColor.rgb, zenithMix);
                    skyCol = lerp(upper, _HorizonColor.rgb, horizonMix);

                    // Soft overcast daytime sun halo
                    float3 sunD = normalize(_SunDir.xyz);
                    float sunDot = saturate(dot(d, sunD));
                    float halo = pow(sunDot, 12.0) * 0.22 + pow(sunDot, 180.0) * 0.35;
                    skyCol += _SunColor.rgb * halo;
                }
                else
                {
                    float groundMix = smoothstep(0.0, 0.24, -y);
                    skyCol = lerp(_HorizonColor.rgb, _GroundColor.rgb, groundMix);
                }

                return fixed4(skyCol * _Exposure, 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}
