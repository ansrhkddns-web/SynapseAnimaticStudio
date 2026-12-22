// The picture mathematics, the same as in plugin/studio/ui/engine.js. uv runs downwards here.
#pragma once
static const char* HEAD = R"(
Texture2D<float4> A:register(t0);Texture2D<float4> B:register(t1);Texture2D<float> Y:register(t0);Texture2D<float2> C:register(t1);SamplerState S:register(s0);
cbuffer K:register(b0){float4 k[16];};
struct V{float4 p:SV_Position;float2 uv:TEXCOORD;};
)";
static const char* BODY = R"(
// k0: visible part of the coded picture (offset, size)  k1: chroma shift, turn, stacked alpha  k2-4: matrix rows  k5: offsets
float4 yuv(V i):SV_Target{
 float2 q=i.uv;int turn=(int)k[1].z;if(turn==1)q=float2(q.y,1-q.x);else if(turn==2)q=1-q;else if(turn==3)q=float2(1-q.y,q.x);
 bool st=k[1].w>.5;float2 a=q;if(st)a.y*=.5;
 float2 lo=k[6].xy,hi=k[6].zw,h=lo-k[0].xy;float mid=k[0].y+k[0].w*.5;if(st)hi.y=mid-h.y;float2 u=clamp(k[0].xy+a*k[0].zw,lo,hi);
 float3 c=float3(Y.SampleLevel(S,u,0),C.SampleLevel(S,clamp(u+k[1].xy,lo+h,hi-h),0))+k[5].xyz;float3 r=saturate(float3(dot(k[2].xyz,c),dot(k[3].xyz,c),dot(k[4].xyz,c)));
 float al=1;if(st){float2 b=q;b.y=b.y*.5+.5;al=saturate((Y.SampleLevel(S,clamp(k[0].xy+b*k[0].zw,float2(lo.x,mid+h.y),k[6].zw),0)+k[5].x)*k[2].x);}
 return float4(r,al);}
// k0: res, src  k1: pos, scale, rot  k2: alpha, flat, exposure, contrast  k3: sat, temp, tint, shadows  k4: highlights  k5: crop
float4 layer(V i):SV_Target{
 float2 res=k[0].xy,src=k[0].zw;float2 p=(i.uv-.5-k[1].xy)*res;float c=cos(k[1].w),n=sin(k[1].w);p=float2(c*p.x+n*p.y,c*p.y-n*p.x);p/=src*k[1].z;float2 q=p+.5;
 float2 w=max(fwidth(q),1e-6);float2 lo=k[5].xz,up=1-k[5].yw;float2 e=saturate((q-lo)/w+.5)*saturate((up-q)/w+.5);
 float4 t=A.Sample(S,saturate(q));if(k[2].y>.5)t.rgb=t.a>0?t.rgb/t.a:t.rgb;float3 v=t.rgb;
 float ex=k[2].z,ct=k[2].w,sat=k[3].x,temp=k[3].y,tint=k[3].z,sh=k[3].w,hi=k[4].x;
 if(ex!=0||temp!=0||tint!=0){v=pow(max(v,0),2.2)*exp2(ex)*float3(1+temp*.35,1-tint*.2,1-temp*.35);v=lerp(v,1-exp(-(v-.8)*1.4)*.2,step(.8,v)*step(1e-4,abs(ex)));v=pow(max(v,0),1/2.2);}
 float y=dot(v,float3(.2126,.7152,.0722));v+=sh*.35*(1-smoothstep(0,.6,y))*(y+.12)+hi*.35*smoothstep(.4,1,y);
 v=(v-.45)*(ct>0?1+ct*1.2:1+ct*.8)+.45;y=dot(v,float3(.2126,.7152,.0722));v=lerp(y.xxx,v,sat);
 float a=t.a*k[2].x*e.x*e.y;return float4(saturate(v)*a,a);}
float4 blur(V i):SV_Target{float4 c=0;float w=0;for(int j=-12;j<=12;j++){float f=j/12.;float h=exp(-4.5*f*f);c+=A.SampleLevel(S,i.uv+k[0].xy*f,0)*h;w+=h;}return c/w;}
float hs(float2 p,float seed){p=frac(p*float2(443.897,441.423)+seed);p+=dot(p,p.yx+19.19);return frac((p.x+p.y)*p.x);}
// k0: mode, vignette, grain, seed  k1: aspect
float4 blend(V i):SV_Target{
 float4 a=A.SampleLevel(S,i.uv,0),d=B.SampleLevel(S,i.uv,0);float3 c=a.a>0?a.rgb/a.a:0,h=d.rgb;int m=(int)k[0].x;
 if(k[0].y>0){float2 p=(i.uv-.5)*float2(k[1].x,1);c*=1-k[0].y*smoothstep(.3,1.05,length(p)*1.15);}
 if(k[0].z>0)c+=(hs(floor(i.p.xy),k[0].w)-.5)*k[0].z*.35*(1-.5*dot(c,.333));
 c=saturate(c);float3 r=c;if(m==1)r=min(c+h,1);if(m==2)r=1-(1-c)*(1-h);if(m==3)r=c*h;if(m==4)r=lerp(2*c*h,1-2*(1-c)*(1-h),step(.5,h));
 return float4(lerp(h,r,a.a),1);}
float4 a_(float2 p){return all(p==saturate(p))?B.SampleLevel(S,p,0):0;}float4 b_(float2 p){return all(p==saturate(p))?A.SampleLevel(S,p,0):0;}
float4 ba(float2 p,float r){float4 c=0;for(int i=0;i<16;i++){float t=i*2.399,q=sqrt((i+.5)/16);c+=B.SampleLevel(S,saturate(p+float2(cos(t),sin(t))*q*r),0);}return c/16;}
float4 bb(float2 p,float r){float4 c=0;for(int i=0;i<16;i++){float t=i*2.399,q=sqrt((i+.5)/16);c+=A.SampleLevel(S,saturate(p+float2(cos(t),sin(t))*q*r),0);}return c/16;}
// k0: mode, u
float4 trans(V i):SV_Target{float2 uv=i.uv;int m=(int)k[0].x;float u=k[0].y,e=u*u*(3-2*u);
 if(m==0)return lerp(a_(uv),b_(uv),u);
 if(m==1)return u<.5?lerp(a_(uv),float4(0,0,0,1),u*2):lerp(float4(0,0,0,1),b_(uv),u*2-1);
 if(m==2)return min(lerp(a_(uv),b_(uv),step(.25,u))+float4((1-smoothstep(0,1,abs(u-.25)*(u<.25?4:1.34))).xxx,0),1);
 if(m==3)return lerp(a_(uv),b_(uv),smoothstep(uv.x-.02,uv.x+.02,e*1.04-.02));
 if(m==4)return uv.x<1-e?a_(uv+float2(e,0)):b_(uv-float2(1-e,0));
 if(m==5){float2 c=uv-.5;return lerp(a_(c/(1+e*1.5)+.5),b_(c/(1.6-.6*e)+.5),smoothstep(.3,.7,u));}
 return lerp(ba(uv,.06*sin(u*3.1416)),bb(uv,.06*sin(u*3.1416)),smoothstep(.25,.75,u));}
// k0: box
float4 place(V i):SV_Target{float2 p=(i.uv-k[0].xy)/k[0].zw;if(any(p!=saturate(p)))discard;return float4(A.SampleLevel(S,p,0).rgb,1);}
// 8-bit limited BT.709 for the encoder
float luma(V i):SV_Target{return dot(A.SampleLevel(S,i.uv,0).rgb,float3(.2126,.7152,.0722))*219/255.+16/255.;}
float2 chroma(V i):SV_Target{float2 px=k[0].xy;float3 c=(A.SampleLevel(S,i.uv-float2(px.x,0),0).rgb+A.SampleLevel(S,i.uv,0).rgb)*.5;float y=dot(c,float3(.2126,.7152,.0722));return float2((c.b-y)/1.8556,(c.r-y)/1.5748)*224/255.+128/255.;}
)";
