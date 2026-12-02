Shader "Hovl/Particles/Blend_CenterGlow002"
{
    Properties
    {
        _MainTex("MainTex", 2D) = "white" {}
        _Noise("Noise", 2D) = "white" {}
        _NoiseMask("Noise Mask", 2D) = "white" {}
        _Flow("Flow", 2D) = "white" {}
        _Mask("Mask", 2D) = "white" {}

        _SpeedMainTexUVNoiseZW("Speed MainTex U/V", Vector) = (0,0,0,0)
        _NoiseSpeedUV("Noise UV Speed", Vector) = (0,0,0,0)

        _DistortionSpeedXYPowerZ("Distortion Speed XY Power Z", Vector) = (0,0,0,0)
        _Emission("Emission", Float) = 2
        _Color("Color", Color) = (0.5,0.5,0.5,1)
        _Opacity("Opacity", Float) = 1

        [Enum(Both,0,Back,1,Front,2)]_Cull("Render Face", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        
        // 修改点 1: 建议使用标准的透明度混合，或根据需求改为 Additive (One One)
        Blend SrcAlpha OneMinusSrcAlpha 
        
        ZWrite Off
        Cull [_Cull]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _Noise;
            sampler2D _NoiseMask;

            float4 _MainTex_ST;
            float4 _Noise_ST;
            float4 _NoiseMask_ST;

            float4 _SpeedMainTexUVNoiseZW;
            float4 _NoiseSpeedUV;

            float4 _Color;
            float _Emission;
            float _Opacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR; // 粒子系统的颜色数据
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
                // Main UV
                float2 uvMain = i.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                uvMain += _Time.y * _SpeedMainTexUVNoiseZW.xy;

                // Noise UV
                float2 uvNoise = i.uv * _Noise_ST.xy + _Noise_ST.zw;
                uvNoise += _Time.y * _NoiseSpeedUV.xy;

                // Noise Mask UV
                float2 uvNoiseMask = i.uv * _NoiseMask_ST.xy + _NoiseMask_ST.zw;

                fixed4 mainTex = tex2D(_MainTex, uvMain);
                fixed4 noiseTex = tex2D(_Noise, uvNoise);
                fixed4 noiseMask = tex2D(_NoiseMask, uvNoiseMask);

                // 控制 Noise 强度
                float3 noiseBlend = lerp(1.0, noiseTex.rgb, noiseMask.r);

                // 计算颜色
                float3 col = mainTex.rgb * noiseBlend * _Color.rgb * i.color.rgb;
                
                // 修改点 2: 将 i.color.a 乘进去，这样粒子系统的透明度动画才会生效
                float alpha = mainTex.a * _Opacity * i.color.a;

                col *= _Emission;

                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
}