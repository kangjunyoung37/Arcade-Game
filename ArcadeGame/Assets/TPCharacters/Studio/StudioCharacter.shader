Shader "TPCharacters/Studio Fabric and Skin"
{
 Properties
 {
  [MainTexture] _MainTex("Base Color",2D)="white"{}
  [MainColor] _Color("Tint",Color)=(1,1,1,1)
  [NoScaleOffset] _StudioLight("Studio Light (RGB diffuse, A reflection)",2D)="white"{}
  _ClothSmoothness("Fabric Smoothness",Range(0,0.5))=0.15
  _SkinSmoothness("Skin Smoothness",Range(0,0.5))=0.24
  _Exposure("Exposure",Range(0.5,1.5))=1
  _Environment("Scene Ambient Influence",Range(0,1))=0.08
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" "Queue"="Geometry" }
  CGINCLUDE
  #include "UnityCG.cginc"
  struct InputData {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
  struct Varying {float4 pos:SV_POSITION;float3 normalWS:TEXCOORD0;float2 uv:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO};
  sampler2D _MainTex, _StudioLight;
  CBUFFER_START(UnityPerMaterial)
  float4 _Color, _MainTex_ST;
  float _ClothSmoothness, _SkinSmoothness, _Exposure, _Environment;
  CBUFFER_END
  Varying vert(InputData input){
    Varying o;UNITY_SETUP_INSTANCE_ID(input);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(input.vertex);
    o.normalWS=UnityObjectToWorldNormal(input.normal);
    o.uv=TRANSFORM_TEX(input.uv,_MainTex);
    return o;
  }
  float3 displayCurve(float3 x){
    // Fit to the viewport response under the sampled studio lighting.
    x=max(x,0.0);
    float3 t=x*x;
    float3 y=(t*1.015+x*0.025)/(t+0.82*x+0.024);
    float3 high = smoothstep(0.065,0.24,y);
    float3 lift = y * (1.0 + 0.235 * high);
    lift -= min(y*0.36,0.0038+0.055*y)*(1.0-high);
    return saturate(lerp(lift,dot(lift,float3(0.2126,0.7152,0.0722)).xxx,0.085*high));
  }
  half4 frag(Varying i):SV_Target {
    float3 albedo=tex2D(_MainTex,i.uv).rgb*_Color.rgb;
    #ifdef UNITY_COLORSPACE_GAMMA
      albedo=GammaToLinearSpace(albedo);
    #endif
    float3 N=normalize(i.normalWS);
    float3 v=mul((float3x3)UNITY_MATRIX_V,N);
    float4 studio=tex2D(_StudioLight,v.xy*0.499+0.5);
    float skin=smoothstep(0.025,0.11,albedo.r-albedo.b)*smoothstep(0.006,0.045,albedo.r-albedo.g);
    float gloss=lerp(_ClothSmoothness,_SkinSmoothness,skin);
    float3 ambient=clamp(ShadeSH9(half4(N,1))*2.0,0.45,1.5);
    float3 lit=albedo*studio.rgb+studio.a*0.032*min(gloss/0.18,2.4);
    float3 result=displayCurve(lit*_Exposure*lerp(float3(1,1,1),ambient,_Environment));
    result*=lerp(float3(1,1,1),float3(1.005,1.03,1.075),skin);
    #ifdef UNITY_COLORSPACE_GAMMA
      result=LinearToGammaSpace(result);
    #endif
    return half4(result,1);
  }
  half4 depth(Varying i):SV_Target{return 0;}
  ENDCG
  Pass {
   Name "Studio"
   // Forward color pass shared by URP and the built-in renderer.
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   ENDCG
  }
  Pass {
   Name "DepthOnly"
   Tags {"LightMode"="DepthOnly"}
   ZWrite On ColorMask 0
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment depth
   ENDCG
  }
  Pass {
   Name "ShadowCaster"
   Tags {"LightMode"="ShadowCaster"}
   ZWrite On ZTest LEqual ColorMask 0
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment depth
   ENDCG
  }
 }
 FallBack "Diffuse"
}
