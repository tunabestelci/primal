import re,sys
src=open('Captures/agents/lead13/fxc.py').read().split("s=open('Assets")[0]
exec(src)
s=open('Assets/_Game/Art/Shaders/PrimalCreatureCommon.hlsl',encoding='utf-8-sig').read()
s=re.sub(r'#include.*','',s)
stub='''#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
#define TEXTURE2D(t) Texture2D t
#define TEXTURE2D_ARRAY(t) Texture2DArray t
#define SAMPLER(s) SamplerState s
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t,s,c,i,l) t.SampleLevel(s,float3(c,i),l)
float4x4 M; float4 _Time; float3 TransformObjectToWorld(float3 p){return mul(M,float4(p,1)).xyz;} float3 TransformObjectToWorldNormal(float3 n){return mul((float3x3)M,n);}
'''
t=stub+s+'''
float4 fr(float3 rp:TEXCOORD0,float3 a:TEXCOORD1):SV_Target{half3 al=a; half w=0,f,m,g=0; float h=0; PrimalWoundShadeG(rp,al,w,f,m,g,0,h); return float4(al*f+w+m+ddx(h),h);}
float4 ve(float3 p:POSITION,float3 n:NORMAL,float4 rp:TEXCOORD3):SV_Position{return float4(PrimalCreaturePosWS2(p,n,0,rp),1);}
'''
comp('Common',t,'fr','ps_5_0'); comp('Common',t,'ve','vs_5_0')
b=open('Assets/_Game/Art/Shaders/PrimalBlood.shader',encoding='utf-8-sig').read()
h=b[b.index('HLSLPROGRAM')+11:b.index('ENDHLSL')]; h=re.sub(r'#(pragma|include).*','',h)
st='''#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
float4x4 M; float4x4 UNITY_MATRIX_V; float3 cam;
float3 TransformObjectToWorld(float3 p){return mul(M,float4(p,1)).xyz;} float4 TransformWorldToHClip(float3 p){return mul(M,float4(p,1));}
float3 TransformObjectToWorldNormal(float3 n){return mul((float3x3)M,n);} half ComputeFogFactor(float z){return z;} half3 MixFog(half3 c,half f){return c*f;}
float3 GetWorldSpaceViewDir(float3 p){return cam-p;} float4 TransformWorldToShadowCoord(float3 p){return float4(p,1);}
struct Light{float3 direction; half3 color; half shadowAttenuation;}; Light GetMainLight(float4 c){Light l; l.direction=c.xyz; l.color=c.xyz; l.shadowAttenuation=c.w; return l;}
half3 SampleSH(float3 n){return n;}
'''
comp('Blood',st+h,'frag','ps_5_0'); comp('Blood',st+h,'vert','vs_5_0')
