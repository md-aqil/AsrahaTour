Shader "AsrahaTour/VertexColorNeRF"
{
    Properties
    {
        _Brightness ("Brightness", Range(0.5, 2.0)) = 1.06
        _LightWrap ("Subtle Relief", Range(0.0, 0.35)) = 0.16
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100
        Cull Off

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half4 color : COLOR;
                UNITY_FOG_COORDS(0)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float _Brightness;
            float _LightWrap;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);

                float3 col = v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif

                float3 rawNormal = UnityObjectToWorldNormal(v.normal);
                float nLenSq = dot(rawNormal, rawNormal);
                float3 worldNormal = nLenSq > 1e-5 ? rawNormal * rsqrt(nLenSq) : float3(0.0, 1.0, 0.0);
                float3 sunDir = normalize(_WorldSpaceLightPos0.xyz + float3(0.25, 0.85, 0.2));
                float ndl = abs(dot(worldNormal, sunDir));
                float relief = lerp(1.0, 0.84 + 0.24 * ndl, _LightWrap);

                o.color = half4(col * (_Brightness * relief), 1.0h);

                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                fixed4 col = fixed4(i.color.rgb, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
