Shader "FishNotice/EmberFlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _EmberTint ("Ember tint", Color) = (1,.55,.19,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Varying { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float2 data:TEXCOORD1; };
            half4 _EmberTint;
            Varying vert(Input v)
            {
                Varying o;
                o.vertex=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.data=v.color.ra;
                return o;
            }
            half4 frag(Varying i):SV_Target
            {
                float remaining = saturate(i.data.x);
                float tip = lerp(.035, .955, remaining);
                float x = i.uv.x - tip;
                float y = i.uv.y - .5;
                float fade = smoothstep(0, .04, remaining);
                float wick = (1-smoothstep(-.004,.002,x)) * smoothstep(.025,.045,i.uv.x);
                float core = wick * (1-smoothstep(.035,.105,abs(y)));
                float2 local = float2(x*22, y);
                float flicker = .78 + .16*sin(_Time.y*40) + .06*sin(_Time.y*73);
                float ember = (1-smoothstep(.035,.20,length(local))) * flicker;
                float glow = (1-smoothstep(.08,.42,length(local))) * .42;
                float sparks = 0;
                for (int n = 0; n < 4; n++)
                {
                    float age = frac(_Time.y*(3.2+n*.31)+n*.247);
                    float2 center = float2(age*(.3+n*.065), (n-1.5)*age*.24);
                    float dotShape = 1-smoothstep(.018,.065,length(local-center));
                    sparks += dotShape*(1-age)*.75;
                }
                float alpha = saturate(core*.7+ember+glow+sparks)*fade*i.data.y;
                half3 color = lerp(_EmberTint.rgb, half3(1,1,1), saturate(core*.42+ember*.72));
                return half4(color*alpha,alpha);
            }
            ENDCG
        }
    }
}
