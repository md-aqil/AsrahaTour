Shader "AsrahaTour/GlassPanelVR"
{
    Properties
    {
        _TintColor ("Glass Tint", Color) = (0.05, 0.09, 0.17, 0.55)
        _RimColor ("Rim Color", Color) = (0.55, 0.90, 1.0, 1.0)
        _IridA ("Iridescence A", Color) = (0.35, 0.85, 1.0, 1.0)
        _IridB ("Iridescence B", Color) = (1.0, 0.80, 0.35, 1.0)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.6
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.95
        _Opacity ("Opacity", Range(0, 1)) = 0.55
        _FlowSpeed ("Flow Speed", Float) = 0.8
        _FlowScale ("Flow Scale", Float) = 2.2
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"

            fixed4 _TintColor;
            fixed4 _RimColor;
            fixed4 _IridA;
            fixed4 _IridB;
            half _RimPower;
            half _RimStrength;
            half _Opacity;
            half _FlowSpeed;
            half _FlowScale;

            struct appdata_t
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                // Cull Off renders both faces; abs() keeps the fresnel rim symmetric.
                float ndv = saturate(abs(dot(normalize(i.normal), viewDir)));
                float fresnel = pow(1.0 - ndv, _RimPower);

                // Two out-of-phase bands flowing along the curve give the fluid look.
                float band1 = 0.5 + 0.5 * sin(i.uv.x * _FlowScale * 6.2831 + _Time.y * _FlowSpeed);
                float band2 = 0.5 + 0.5 * sin(i.uv.x * _FlowScale * 3.7 * 6.2831 - _Time.y * _FlowSpeed * 0.63 + 1.7);
                float hue = 0.5 + 0.5 * sin(i.uv.x * 4.0 + _Time.y * 0.5);
                fixed3 irid = lerp(_IridA.rgb, _IridB.rgb, hue);

                float verticalGrad = lerp(0.72, 1.18, i.uv.y);
                fixed3 col = _TintColor.rgb * verticalGrad
                           + irid * (band1 * 0.22 + band2 * 0.10)
                           + _RimColor.rgb * fresnel * _RimStrength;

                // Soft fade at the panel edges so the glass has no hard border.
                float edge = smoothstep(0.0, 0.06, i.uv.x) * smoothstep(1.0, 0.94, i.uv.x)
                           * smoothstep(0.0, 0.10, i.uv.y) * smoothstep(1.0, 0.90, i.uv.y);
                float alpha = _Opacity * edge;
                // Bright top edge line, like light catching the glass rim.
                alpha += smoothstep(0.965, 0.995, i.uv.y) * edge * 0.5 * _RimStrength;

                return fixed4(col, saturate(alpha));
            }
            ENDCG
        }
    }

    Fallback "Unlit/Transparent"
}
