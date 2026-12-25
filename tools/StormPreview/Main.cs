using System.Numerics; using ExpandedMenus.Storm; using System.Diagnostics;
int W=960,H=540; float asp=args.Length>1?float.Parse(args[1]):16f/9; W=(int)(H*asp);
var p=new Picture(); var cloud=Noise.Cloud(); var glow=Noise.Glow(64);
var sw=Stopwatch.StartNew(); for(int i=0;i<60;i++)p.Draw(i*.016,asp,true); sw.Restart(); for(int i=0;i<100;i++)p.Draw(5+i*.016,asp,true); Console.WriteLine($"{sw.Elapsed.TotalMilliseconds/100:0.00} ms");
foreach(var ts in args[0].Split(',')){ var t=double.Parse(ts); p.Draw(t,asp,true);
 var img=new float[W*H*3];
 foreach(var l in p.Layers) for(int n=0;n<l.Corners.Length;n+=3){int a=l.Corners[n],b=l.Corners[n+1],c=l.Corners[n+2]; if(a==b&&b==c)continue; Tri(l,a,b,c);}
 float Tex(byte[] m,int s,float u,float v,bool wrap){ u=u*s-.5f; v=v*s-.5f; int x=(int)MathF.Floor(u),y=(int)MathF.Floor(v); float fx=u-x,fy=v-y; int I(int q)=>wrap?((q%s)+s)%s:Math.Clamp(q,0,s-1); float G(int i,int j)=>m[I(j)*s+I(i)]/255f; return (G(x,y)*(1-fx)+G(x+1,y)*fx)*(1-fy)+(G(x,y+1)*(1-fx)+G(x+1,y+1)*fx)*fy;}
 float Lin(float s)=>s<=.04045f?s/12.92f:MathF.Pow((s+.055f)/1.055f,2.4f);
 void Tri(Layer l,int ia,int ib,int ic){ Vector2 P(int i)=>new((l.At[i].X/asp+.5f)*W,(.5f-l.At[i].Y)*H); Vector2 a=P(ia),b=P(ib),c=P(ic); float ar=(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X); if(MathF.Abs(ar)<1e-9)return;
  int x0=Math.Max(0,(int)MathF.Floor(MathF.Min(a.X,MathF.Min(b.X,c.X)))),x1=Math.Min(W-1,(int)MathF.Ceiling(MathF.Max(a.X,MathF.Max(b.X,c.X)))),y0=Math.Max(0,(int)MathF.Floor(MathF.Min(a.Y,MathF.Min(b.Y,c.Y)))),y1=Math.Min(H-1,(int)MathF.Ceiling(MathF.Max(a.Y,MathF.Max(b.Y,c.Y))));
  Vector4 C(int i){uint k=l.Tint[i];return new(Lin((k&255)/255f),Lin((k>>8&255)/255f),Lin((k>>16&255)/255f),(k>>24)/255f);} Vector4 ca=C(ia),cb=C(ib),cc=C(ic);
  for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){ float px=x+.5f,py=y+.5f; float w0=((b.X-px)*(c.Y-py)-(b.Y-py)*(c.X-px))/ar,w1=((c.X-px)*(a.Y-py)-(c.Y-py)*(a.X-px))/ar,w2=1-w0-w1; if(w0<0||w1<0||w2<0)continue; if((w0==0||w1==0||w2==0)&&ar<0)continue;
   var k=ca*w0+cb*w1+cc*w2; float al=k.W; if(l.Paint!=Paint.Plain){var uv=l.Uv[ia]*w0+l.Uv[ib]*w1+l.Uv[ic]*w2; al*=l.Paint==Paint.Cloud?Tex(cloud,256,uv.X,uv.Y,true):Tex(glow,64,uv.X,uv.Y,false);} int o=(y*W+x)*3; img[o]+=(k.X-img[o])*al; img[o+1]+=(k.Y-img[o+1])*al; img[o+2]+=(k.Z-img[o+2])*al; } }
 using var f=File.Create(Path.Combine(args.Length > 2 ? args[2] : ".", $"s{ts}.ppm")); f.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {W} {H} 255\n")); var o2=new byte[W*H*3]; for(int i=0;i<o2.Length;i++){float v=img[i]; v=v<=.0031308f?v*12.92f:1.055f*MathF.Pow(v,1/2.4f)-.055f; o2[i]=(byte)Math.Clamp(v*255+.5f,0,255);} f.Write(o2);
 int used=0,pts=0; foreach(var l in p.Layers){Console.Write($"{l.Name} {l.Points}/{l.At.Length} {l.Used}/{l.Corners.Length}; ");} Console.WriteLine(p.Craft);
}
