Shader "Hovl/Particles/Blend_CenterGlow001"
{
    Properties
    {
        _MainTex("MainTex", 2D) = "white" {}
        _Noise("Noise", 2D) = "white" {}
        _Flow("Flow", 2D) = "white" {}
        _Mask("Mask", 2D) = "white" {}

        _SpeedMainTexUVNoiseZW("Speed MainTex U/V", Vector) = (0,0,0,0)
        _NoiseSpeedUV("Noise UV Speed", Vector) = (0,0,0,0)

        _DistortionSpeedXYPowerZ("Distortion Speed XY Power Z", Vector) = (0,0,0,0)
        _Emission("Emission", Float) = 2
        _Color("Color", Color) = (0.5,0.5,0.5,1)
        _Opacity("Opacity", Float) = 1
        [Toggle]_Usecenterglow("Use center glow?", Float) = 0
        [Toggle]_Usealphacenterglow("Use alpha center glow?", Float) = 0
        [MaterialToggle] _Usedepth ("Use depth?", Float ) = 0
        _Depthpower ("Depth power", Float ) = 1
        [Enum(Both,0,Back,1,Front,2)]_Cull("Render Face", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull [_Cull]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex,_Noise,_Flow,_Mask;
            float4 _MainTex_ST,_Noise_ST,_Flow_ST,_Mask_ST;
            float4 _SpeedMainTexUVNoiseZW;
            float4 _NoiseSpeedUV;
            float4 _DistortionSpeedXYPowerZ;
            float4 _Color;
            float _Emission,_Opacity,_Usecenterglow,_Usealphacenterglow;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uvMain = i.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                uvMain += _Time.y * _SpeedMainTexUVNoiseZW.xy;

                float2 uvNoise = i.uv * _Noise_ST.xy + _Noise_ST.zw;
                uvNoise += _Time.y * _NoiseSpeedUV.xy;

                fixed4 mainTex = tex2D(_MainTex, uvMain);
                fixed4 noiseTex = tex2D(_Noise, uvNoise);

                // 颜色受粒子系统颜色控制 (i.color.rgb)
                float3 col = mainTex.rgb * noiseTex.rgb * _Color.rgb * i.color.rgb;
                
                // 透明度受粒子系统透明度渐变控制 (i.color.a)
                float alpha = mainTex.a * noiseTex.a * _Opacity * i.color.a;

                col *= _Emission;

                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
}