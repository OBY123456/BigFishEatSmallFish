Shader "XT-zong001"
{
    Properties
    {
        // --- 混合与实体开关 ---
        [Header(Blend and Solid Settings)]
        [Enum(Original_Solid, 1, Alpha_Blend, 5, Additive, 1, Multiply, 2, Screen, 1)] _SrcBlend("Blend Mode (Source)", Float) = 5
        [Enum(Original_Solid, 0, OneMinusSrcAlpha, 10, One, 1, Zero, 0, OneMinusSrcColor, 6)] _DstBlend("Blend Mode (Dest)", Float) = 10
        
        [Enum(Off, 0, On, 1)] _ZWriteMode("ZWrite (Turn ON for Solid Model)", Float) = 0
        
        [Toggle(_USE_ALPHACLIP)] _UseAlphaClip("Enable Alpha Cutoff (For Solid Edge)", Float) = 0
        _Cutoff("Alpha Cutoff Limit", Range(0, 1)) = 0.5
        
        [Header(Textures)]
        _MainTex("Main Texture (Alpha for Mask)", 2D) = "white" {}
        [Toggle(_USE_MAINTEX_MASK)] _UseMainTexMask("Enable MainTex Mask", Float) = 0
        _MainTexMask("MainTex Mask (R)", 2D) = "white" {}
        _Noise("Noise Texture", 2D) = "white" {}
        _NoiseMask("Noise Mask (Static)", 2D) = "white" {}

        [Header(Movement)]
        _SpeedMainTexUVNoiseZW("Main Speed (XY)", Vector) = (0,0,0,0)
        _NoiseSpeedUV("Noise Speed (XY)", Vector) = (0,0,0,0)

        // ================= 故障效果功能 =================
        [Header(Cyberpunk Glitch)]
        [Toggle(_USE_GLITCH)] _UseGlitch("Enable Glitch Effect", Float) = 0
        [Toggle(_USE_GLITCH_MASK)] _UseGlitchMask("Use Glitch Mask?", Float) = 0
        _GlitchMask("Glitch Mask (R)", 2D) = "white" {}
        _GlitchIntensity("Jitter Intensity", Range(0, 0.5)) = 0.1
        _GlitchFrequency("Active Ratio (0=Never, 1=Always)", Range(0, 1)) = 0.2
        _GlitchInterval("Cycle Speed", Float) = 1.0
        _GlitchBlockSize("Mosaic Block Size", Float) = 20.0
        _GlitchRGBSplit("RGB Split Width", Range(0, 0.1)) = 0.05
        // ==================================================

        [Header(Distortion)]
        [Toggle(_USE_DISTORTION)] _UseDistortion("Enable Distortion", Float) = 0
        _DistortionTex("Distortion (RG)", 2D) = "bump" {}
        _DistortionStrength("Strength", Range(0, 0.2)) = 0.05
        _DistortionSpeed("Speed (XY)", Vector) = (0.1, 0.1, 0, 0)
        [Toggle(_USE_DISTORTION_MASK)] _UseDistortionMask("Use Mask Texture?", Float) = 0
        _DistortionMask("Distortion Mask (R)", 2D) = "white" {}

        [Header(Color and Glow)]
        _Color("Main Color", Color) = (0.5,0.5,0.5,1)
        _Emission("Brightness", Float) = 2
        _EmissionMap("Emission Map", 2D) = "black" {} 
        [HDR]_EmissionColor("Emission Color", Color) = (1,1,1,1)

        [Header(Pure Outline)]
        [Toggle(_USE_OUTLINE)] _UseOutline("Enable Outline", Float) = 0
        [HDR]_OutlineColor("Outline Color (Pure)", Color) = (1, 1, 1, 1)
        _OutlineWidth("Line Width", Range(0.0, 0.5)) = 0.05 
        _OutlineBrightness("Brightness", Float) = 3.0
        _OutlineFalloff("Softness / Falloff", Range(0.0, 1.0)) = 0.05
        _OutlinePulseSpeed("Breathing Speed", Float) = 3.0
        _OutlinePulseMin("Breathing Min Intensity", Range(0.0, 1.0)) = 0.1 

        // ================= 扫光功能 =================
        [Header(Scan Light)]
        [Toggle(_USE_SCANLIGHT)] _UseScanLight("Enable Scan Light", Float) = 0
        [HDR]_ScanColor("Scan Color", Color) = (1, 1, 1, 1)
        _ScanSpeed("Scan Speed", Float) = 1.0
        _ScanAngle("Scan Angle", Range(0, 360)) = 45.0
        _ScanWidth("Scan Total Width", Range(0.0, 1.0)) = 0.1
        _ScanFalloff("Scan Falloff (Inward)", Range(0.0, 1.0)) = 0.05 
        _ScanIntensity("Scan Brightness", Float) = 2.0
        [Toggle(_USE_SCANMASK)] _UseScanMask("Use Scan Mask?", Float) = 0
        _ScanMask("Scan Mask (R)", 2D) = "white" {}
        // ==================================================

        [Header(System)]
        _Opacity("Global Opacity", Float) = 1
        [Enum(Both,0,Back,1,Front,2)]_Cull("Culling", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWriteMode]
        Cull [_Cull]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature _USE_OUTLINE
            #pragma shader_feature _USE_DISTORTION
            #pragma shader_feature _USE_DISTORTION_MASK
            #pragma shader_feature _USE_GLITCH
            #pragma shader_feature _USE_GLITCH_MASK
            #pragma shader_feature _USE_MAINTEX_MASK
            #pragma shader_feature _USE_ALPHACLIP
            #pragma shader_feature _USE_SCANLIGHT 
            #pragma shader_feature _USE_SCANMASK 
            
            #include "UnityCG.cginc"

            sampler2D _MainTex, _Noise, _NoiseMask, _EmissionMap;
            float4 _MainTex_ST, _Noise_ST, _NoiseMask_ST, _EmissionMap_ST;
            
            // 重要修改：增加 _SrcBlend 的读取，以避免混合模式导致的衰减变黑
            float _SrcBlend, _DstBlend; 
            half _Cutoff;

            #ifdef _USE_MAINTEX_MASK
                sampler2D _MainTexMask;
                float4 _MainTexMask_ST;
            #endif

            half4 _SpeedMainTexUVNoiseZW, _NoiseSpeedUV, _Color, _EmissionColor;
            half _Emission, _Opacity;

            #ifdef _USE_DISTORTION
                sampler2D _DistortionTex;
                float4 _DistortionTex_ST;
                half2 _DistortionSpeed;
                half _DistortionStrength;
                #ifdef _USE_DISTORTION_MASK
                    sampler2D _DistortionMask;
                    float4 _DistortionMask_ST;
                #endif
            #endif

            #ifdef _USE_OUTLINE
                half4 _OutlineColor;
                half _OutlineWidth, _OutlineBrightness, _OutlineFalloff, _OutlinePulseSpeed, _OutlinePulseMin;
            #endif

            #ifdef _USE_GLITCH
                half _GlitchIntensity, _GlitchFrequency, _GlitchInterval, _GlitchBlockSize, _GlitchRGBSplit;
                #ifdef _USE_GLITCH_MASK
                    sampler2D _GlitchMask;
                    float4 _GlitchMask_ST;
                #endif
            #endif

            #ifdef _USE_SCANLIGHT
                half4 _ScanColor;
                half _ScanSpeed, _ScanAngle, _ScanWidth, _ScanFalloff, _ScanIntensity;
                #ifdef _USE_SCANMASK
                    sampler2D _ScanMask;
                    float4 _ScanMask_ST;
                #endif
            #endif

            struct appdata {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                float time : TEXCOORD1; 
            };

            v2f vert(appdata v) {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.time = _Time.y; 
                return o;
            }

            fixed4 frag(v2f i) : SV_Target {
                float2 baseUV = i.uv;
                half time = i.time;

                #ifdef _USE_DISTORTION
                    float2 uvDist = baseUV * _DistortionTex_ST.xy + _DistortionTex_ST.zw + time * _DistortionSpeed;
                    half2 dist = (tex2D(_DistortionTex, uvDist).rg * 2 - 1) * _DistortionStrength;
                    
                    #ifdef _USE_DISTORTION_MASK
                        half dMask = tex2D(_DistortionMask, baseUV * _DistortionMask_ST.xy + _DistortionMask_ST.zw).r;
                        dist *= dMask;
                    #endif
                    baseUV += dist;
                #endif

                float2 uvMain, uvNoise;
                fixed4 mainTex;

                #ifdef _USE_GLITCH
                    half timePhase = frac(time * _GlitchInterval);
                    half glitchState = step(1.0 - _GlitchFrequency, timePhase);
                    
                    half gMask = 1.0;
                    #ifdef _USE_GLITCH_MASK
                        gMask = tex2D(_GlitchMask, baseUV * _GlitchMask_ST.xy + _GlitchMask_ST.zw).r;
                    #endif
                    
                    if (glitchState > 0.5 && gMask > 0.0) 
                    {
                        float2 blockUV = floor(baseUV * _GlitchBlockSize) / _GlitchBlockSize;
                        half randomHash = frac(sin(dot(blockUV + floor(time * 20.0), float2(12.9898, 78.233))) * 43758.5453); 
                        
                        half jitter = (randomHash * 2.0 - 1.0) * _GlitchIntensity * gMask;
                        baseUV.x += jitter;
                        
                        uvMain = baseUV * _MainTex_ST.xy + _MainTex_ST.zw + time * _SpeedMainTexUVNoiseZW.xy;
                        uvNoise = baseUV * _Noise_ST.xy + _Noise_ST.zw + time * _NoiseSpeedUV.xy;
                        
                        half splitDist = _GlitchRGBSplit * randomHash * gMask;
                        mainTex.r = tex2D(_MainTex, uvMain + float2(splitDist, randomHash * splitDist * 0.5)).r;
                        mainTex.g = tex2D(_MainTex, uvMain).g;
                        mainTex.b = tex2D(_MainTex, uvMain - float2(splitDist, randomHash * splitDist * 0.5)).b;
                        mainTex.a = tex2D(_MainTex, uvMain).a;
                    } 
                    else 
                    {
                        uvMain = baseUV * _MainTex_ST.xy + _MainTex_ST.zw + time * _SpeedMainTexUVNoiseZW.xy;
                        uvNoise = baseUV * _Noise_ST.xy + _Noise_ST.zw + time * _NoiseSpeedUV.xy;
                        mainTex = tex2D(_MainTex, uvMain);
                    }
                #else
                    uvMain = baseUV * _MainTex_ST.xy + _MainTex_ST.zw + time * _SpeedMainTexUVNoiseZW.xy;
                    uvNoise = baseUV * _Noise_ST.xy + _Noise_ST.zw + time * _NoiseSpeedUV.xy;
                    mainTex = tex2D(_MainTex, uvMain);
                #endif

                half3 noise = tex2D(_Noise, uvNoise).rgb * tex2D(_NoiseMask, baseUV * _NoiseMask_ST.xy + _NoiseMask_ST.zw).rgb;
                half3 finalRGB = mainTex.rgb * _Color.rgb * i.color.rgb * _Emission;

                half3 emi = tex2D(_EmissionMap, baseUV * _EmissionMap_ST.xy + _EmissionMap_ST.zw).rgb;
                finalRGB += emi * noise * _EmissionColor.rgb * _Emission;

                half finalAlpha = mainTex.a * _Opacity * i.color.a;

                // ================= 绝对纯净的实心描边逻辑 =================
                #ifdef _USE_OUTLINE
                    half breathPhase = sin(time * _OutlinePulseSpeed) * 0.5 + 0.5;
                    half breath = lerp(_OutlinePulseMin, 1.0, breathPhase);
                    half width = _OutlineWidth * breath;
                    
                    half aC = mainTex.a;

                    // 8方向采样
                    half aR  = tex2D(_MainTex, uvMain + float2(width, 0)).a;
                    half aL  = tex2D(_MainTex, uvMain + float2(-width, 0)).a;
                    half aU  = tex2D(_MainTex, uvMain + float2(0, width)).a;
                    half aD  = tex2D(_MainTex, uvMain + float2(0, -width)).a;
                    half aRU = tex2D(_MainTex, uvMain + float2(width, width)).a;
                    half aLU = tex2D(_MainTex, uvMain + float2(-width, width)).a;
                    half aRD = tex2D(_MainTex, uvMain + float2(width, -width)).a;
                    half aLD = tex2D(_MainTex, uvMain + float2(-width, -width)).a;
                    
                    // 确保边缘最远端也是饱满的
                    half maxA = max(max(max(aR, aL), max(aU, aD)), max(max(aRU, aLU), max(aRD, aLD)));
                    
                    // 倍乘提取边缘，并应用平滑衰减 (Falloff)
                    half outlineAlpha = smoothstep(0.0, _OutlineFalloff + 0.001, maxA * 2.0);
                    
                    // 用平滑过渡保护图像本体的边缘不产生硬锯齿
                    half innerImage = smoothstep(0.0, 0.1, aC);
                    
                    // 彻底扣除中心，留下向外扩散的纯正遮罩
                    half outlineMask = saturate(outlineAlpha - innerImage);
                    
                    // 计算绝对纯色的描边
                    half3 pureOutline = _OutlineColor.rgb * _OutlineBrightness * breath * i.color.a;
                    
                    // 核心修复1：双重衰减规避。
                    // 若 SrcBlend 是 SrcAlpha(5)，GPU会自动处理 Alpha乘算，若在这里乘，则边缘衰减会平方发黑。
                    half rgbMask = (_SrcBlend > 4.0) ? 1.0 : outlineMask;
                    
                    // 核心修复2：透明区域脏色清除。
                    // 找到彻底脱离原图像的外部区域 (isOutside = 1)
                    half isOutside = 1.0 - innerImage;
                    
                    // 用绝对纯正的发光色，100% 覆盖掉贴图自带的透明区域脏色
                    // replaceFactor 确保它仅在描边存在的范围内覆盖，保护屏幕外其他透明区域
                    half replaceFactor = isOutside * step(0.001, outlineMask);
                    finalRGB = lerp(finalRGB, pureOutline * rgbMask, replaceFactor);
                    
                    // 单独合并透明度
                    finalAlpha = saturate(finalAlpha + outlineMask * _Opacity * i.color.a);
                #endif
                // ==========================================================

                #ifdef _USE_SCANLIGHT
                    half rad = _ScanAngle * 0.0174532925;
                    half2 scanDir = half2(cos(rad), sin(rad));
                    half scanProj = dot(baseUV - 0.5, scanDir);
                    
                    half scanPos = (frac(time * _ScanSpeed) * 3.0) - 1.5;
                    half scanDist = abs(scanProj - scanPos);
                    
                    half innerEdge = max(0.0, _ScanWidth - _ScanFalloff);
                    half scanGlow = 1.0 - smoothstep(innerEdge, _ScanWidth + 0.0001, scanDist);
                    scanGlow *= saturate(_ScanWidth * 10000.0);
                    
                    #ifdef _USE_SCANMASK
                        half sMask = tex2D(_ScanMask, baseUV * _ScanMask_ST.xy + _ScanMask_ST.zw).r;
                        scanGlow *= sMask;
                    #endif
                    
                    finalRGB += _ScanColor.rgb * scanGlow * _ScanIntensity * mainTex.a;
                #endif

                #ifdef _USE_MAINTEX_MASK
                    half mainMask = tex2D(_MainTexMask, baseUV * _MainTexMask_ST.xy + _MainTexMask_ST.zw).r;
                    finalAlpha *= mainMask;
                    if (_DstBlend < 9.0) finalRGB *= mainMask; 
                #endif

                if (_DstBlend < 9.0) finalRGB *= (_Opacity * i.color.a);

                #ifdef _USE_ALPHACLIP
                    clip(finalAlpha - _Cutoff);
                #endif

                return fixed4(finalRGB, finalAlpha);
            }
            ENDCG
        }
    }
}