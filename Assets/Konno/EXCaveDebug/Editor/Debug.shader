Shader "Konno/DebugOnly/Cave"
{
 Properties { _Tint ("Tint", Vector) = (1,1,1,1)
 _Mode ("Surface", Float) = 0
 _Level ("Stage", Float) = 1 }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
 Pass {
 Tags { "LightMode"="SRPDefaultUnlit" }
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float4 _Tint; float _Mode, _Level;
 CBUFFER_END
 struct Input { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
 struct Output { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
 Output vert(Input i){
    Output o;
    i.vertex.y+=i.color.a*.046*sin(_Time.y*10+i.vertex.x);
    o.pos=TransformObjectToHClip(i.vertex.xyz);
    o.uv=i.uv; o.color=i.color; return o;
 }
 float hashC(float2 p){
    float3 s=frac(p.xyx*.1031);s+=dot(s,s.yzx+33.33);return frac((s.x+s.y)*s.z);
 }
 float n(float2 p){
    float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
    return lerp(lerp(hashC(i),hashC(i+float2(1,0)),f.x),lerp(hashC(i+float2(0,1)),hashC(i+1),f.x),f.y);
 }
 half4 frag(Output i):SV_Target{
    float t=_Time.y;
    float3 c=i.color.rgb;
    if(_Mode>4.5)c=_Tint.rgb; else if(_Mode>3.5){
        c=float3(1,.38+.39*i.uv.x,.06);
    }else if(_Mode>.5){
        float2 q=i.uv,p=q*float2(19,29)+float2(t*.11,t*.06);
        if(_Mode==2)p=q*float2(3,4)+float2(0,t*1.45);
        if(_Mode==3)p=q*float2(2.2,1.7)+float2(.1,t*.17);
        p+=float2(n(p*1.5+t*.09),n(p*1.3-t*.12))*.85;
        float f=n(p)*.56+n(p*2.5)*.26+n(p*6)*.13+.05*n(p*15);
        float r=1-smoothstep(0,.105,abs(f-.48));
        c=lerp(float3(.15,.015,.025),float3(1,.22,.005),smoothstep(.29,.8,f));
        c+=float3(.89,.32,.014)*r+float3(.35,.32,.07)*pow(r,5);
        if(_Mode==2)c+=float3(.55,.22,.025)*sin(q.x*3.14159);
        else c*=(_Level==3?float3(.78,.45,.68):float3(.95,.89,.83));
        if(_Mode==3)c=lerp(c,float3(1,.55,.06),.78*(1-smoothstep(.12,.5,length(q-.5))));
    }
    #ifndef UNITY_COLORSPACE_GAMMA
    c=SRGBToLinear(max(c,0));
    #endif
    return half4(c,1);
 }
 ENDHLSL
 }
 }
}
