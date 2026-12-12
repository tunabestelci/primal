import ctypes as C,re
d=C.WinDLL('D3DCompiler_47.dll')
class Blob:
    def __init__(s,p): s.p=p; s.v=C.cast(C.cast(p,C.POINTER(C.c_void_p))[0],C.POINTER(C.c_void_p))
    def data(s):
        gp=C.WINFUNCTYPE(C.c_void_p,C.c_void_p)(s.v[3]); gs=C.WINFUNCTYPE(C.c_size_t,C.c_void_p)(s.v[4]); return C.string_at(gp(s.p),gs(s.p))
def comp(name,src,entry,target):
    code=C.c_void_p(); err=C.c_void_p(); b=src.encode()
    hr=d.D3DCompile(b,C.c_size_t(len(b)),name.encode(),None,None,entry.encode(),target.encode(),1<<12,0,C.byref(code),C.byref(err))
    print(name,entry,'OK' if hr==0 else 'FAIL'); 
    if err.value: print(Blob(err.value).data().decode(errors='replace')[:1500])
s=open('Assets/_Game/Art/Shaders/PrimalBlood.shader',encoding='utf-8-sig').read()
h=s[s.index('HLSLPROGRAM')+11:s.index('ENDHLSL')]; h=re.sub(r'#(pragma|include).*','',h)
stub='''#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
float4x4 M; float4x4 UNITY_MATRIX_V; float3 cam;
float3 TransformObjectToWorld(float3 p){return mul(M,float4(p,1)).xyz;} float4 TransformWorldToHClip(float3 p){return mul(M,float4(p,1));}
float3 TransformObjectToWorldNormal(float3 n){return mul((float3x3)M,n);} half ComputeFogFactor(float z){return z;} half3 MixFog(half3 c,half f){return c*f;}
float3 GetWorldSpaceViewDir(float3 p){return cam-p;} float4 TransformWorldToShadowCoord(float3 p){return float4(p,1);}
struct Light{float3 direction; half3 color; half shadowAttenuation;}; Light GetMainLight(float4 c){Light l; l.direction=c.xyz; l.color=c.xyz; l.shadowAttenuation=c.w; return l;}
half3 SampleSH(float3 n){return n;}
'''
comp('Blood',stub+h,'frag','ps_5_0'); comp('Blood',stub+h,'vert','vs_5_0')
s=open('Assets/_Game/Art/Shaders/PrimalCreatureCommon.hlsl',encoding='utf-8-sig').read()
f=s[s.index('half PrimalStreak('):s.index('// Isirik krater uzakligi')]
comp('Streak','float4 _WoundDown,_WoundFwd; float4 w;\n'+f+'\nfloat4 m(float3 p:TEXCOORD0):SV_Target{return PrimalStreak(p,w.xyz,w.w,w.x,w.y);}','m','ps_5_0')
