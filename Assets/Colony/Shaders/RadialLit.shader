Shader "Colony/RadialLit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Radius ("Habitat Radius", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull [_Cull]

        CGPROGRAM
        #pragma surface surf Radial fullforwardshadows addshadow exclude_path:deferred exclude_path:prepass
        #include "Lighting.cginc"

        fixed4 _Color;
        float _Radius;

        struct Input
        {
            float3 worldPos;
            fixed4 color : COLOR;
        };

        struct SurfaceOutputRadial
        {
            fixed3 Albedo;
            fixed3 Normal;
            fixed3 Emission;
            half Specular;
            fixed Gloss;
            fixed Alpha;
            half3 radialDir;
        };

        inline half4 LightingRadial(SurfaceOutputRadial s, half3 lightDir, half atten)
        {
            half diff = max(0, dot(s.Normal, s.radialDir));
            return half4(s.Albedo * _LightColor0.rgb * diff * atten, s.Alpha);
        }

        void surf(Input IN, inout SurfaceOutputRadial o)
        {
            o.Albedo = _Color.rgb * IN.color.rgb;
            o.Alpha = _Color.a;
            float3 axisPoint = float3(0, _Radius, IN.worldPos.z);
            o.radialDir = normalize(axisPoint - IN.worldPos);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
