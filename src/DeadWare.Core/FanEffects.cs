namespace DeadWare.Core;

// The eight front-fan effects (design 8.4), ported from the mockup's FX functions with every constant kept. Pure: no clock, no I/O, no state.
public static class FanEffects
{
    const double Tau=Math.PI*2;
    static readonly FanColor Black=new(0,0,0),White=new(1,1,1);
    static double Cl(double v)=>v<0?0:v>1?1:v;
    static double Sm(double a,double b,double x){x=Cl((x-a)/(b-a));return x*x*(3-2*x);}
    static double Fr(double x)=>x-Math.Floor(x);
    static double Hash(double n)=>Fr(Math.Sin(n*127.1+31.7)*43758.5453);
    static double Gauss(double d,double w)=>Math.Exp(-d*d/(w*w));
    static double Wrap(double a){a%=Tau;return a<0?a+Tau:a;}
    static FanColor Mix(FanColor a,FanColor b,double k)=>FanPalette.Mix(a,b,k);
    static FanColor Mul(FanColor a,double k)=>new(a.R*k,a.G*k,a.B*k);
    static FanColor Add(FanColor a,FanColor b)=>new(a.R+b.R,a.G+b.G,a.B+b.B);
    static double Lerp(double a,double b,double t)=>a+(b-a)*t;
    static double H3(double i,double j,double k)=>Fr(Math.Sin(i*127.1+j*311.7+k*74.7)*43758.5453);
    static double Noise(double x,double y,double z)
    {
        double i=Math.Floor(x),j=Math.Floor(y),k=Math.Floor(z),u=x-i,v=y-j,w=z-k;
        u=u*u*(3-2*u);v=v*v*(3-2*v);w=w*w*(3-2*w);
        return Lerp(Lerp(Lerp(H3(i,j,k),H3(i+1,j,k),u),Lerp(H3(i,j+1,k),H3(i+1,j+1,k),u),v),
                     Lerp(Lerp(H3(i,j,k+1),H3(i+1,j,k+1),u),Lerp(H3(i,j+1,k+1),H3(i+1,j+1,k+1),u),v),w);
    }
    static double Num(FanScene s,string key,int def)=>s.Settings is not null&&s.Settings.TryGetValue(key,out var v)&&int.TryParse(v,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out var n)?n:def;
    static string Str(FanScene s,string key,string def)=>s.Settings is not null&&s.Settings.TryGetValue(key,out var v)&&v is not null?v:def;
    static FanColor Of(Rgb c)=>new(c.R/255.0,c.G/255.0,c.B/255.0);
    // The fan's own colour where the effect shows it, else the shared one (design 8.3); Gears' fallback is c0 and is applied there.
    static Rgb? OwnRgb(FanScene s,FanLight l)
    {
        if(s.Own is null||l.Fan<0||l.Fan>=s.Own.Count||s.Own[l.Fan] is not{} o) return null;
        var allows=FanEffectCatalogue.Find(s.Effect)?.Own switch
        {
            FanOwnColours.Always=>true,
            FanOwnColours.WithStaticOrBreathing=>s.DeskKind is EffectKind.Static or EffectKind.Breathing,
            _=>false,
        };
        return allows?o:null;
    }
    static FanColor? OwnOf(FanScene s,FanLight l)=>OwnRgb(s,l) is{} o?Of(o):null;
    // "Follow the desk" for this light (design 8.4).
    static FanColor Desk(FanScene s,FanLight l,double nowMs)
    {
        var bas=OwnRgb(s,l)??s.Shared;
        if(s.Point is not{} p) return Of(bas);
        return Of(LightingEffects.Evaluate(s.DeskKind,FanMap.PointOf(p,l),nowMs,s.DeskParams??new EffectParams(),bas));
    }
    public static FanColor Light(FanScene scene,FanLight light,double t,double nowMs)=>scene.Dark?Black:One(scene,light,t,nowMs,FanPalette.For(scene.WaveColours,nowMs));
    public static FanColor[] Frame(FanScene scene,double t,double nowMs,double fade=1)
    {
        var lights=scene.Map.Lights;var f=new FanColor[lights.Count];
        if(scene.Dark) return f;
        var pal=FanPalette.For(scene.WaveColours,nowMs);
        for(var i=0;i<f.Length;i++) f[i]=Mul(One(scene,lights[i],t,nowMs,pal),fade);
        return f;
    }
    static FanColor One(FanScene s,FanLight l,double t,double nowMs,FanPalette p)=>s.Effect switch
    {
        FanEffectCatalogue.Follow=>Desk(s,l,nowMs),
        FanEffectCatalogue.FirstLight=>First(s,l,t,nowMs,p),
        FanEffectCatalogue.Lighthouse=>Lighthouse(s,l,t,p),
        FanEffectCatalogue.Hearth=>Hearth(s,l,t,p),
        FanEffectCatalogue.Meteor=>Meteor(s,l,t,p),
        FanEffectCatalogue.Scanner=>Scanner(s,l,t,p),
        FanEffectCatalogue.Drift=>Drift(s,l,t,p),
        FanEffectCatalogue.Gears=>Gears(s,l,t,p),
        _=>Black,
    };
    static FanColor First(FanScene s,FanLight L,double t,double nowMs,FanPalette P)
    {
        var dir=Str(s,"dir","up");var dn=dir=="down";
        double q=dn?1-L.H:dir=="diag"?L.H+L.X*0.07:L.H;
        double hc=L.Fan==0?1/FanMap.Height:L.Fan==1?0.5:1-1/FanMap.Height,qc=dn?1-hc:hc;
        var o=dn?2-L.Fan:L.Fan;
        var tgt=Desk(s,L,nowMs);var hot=P.Hot;var outc=Black;double v,d;
        if(t>0.3&&t<2)
        {
            d=q-(-0.12+1.32*(1-Math.Pow(1-Cl((t-0.3)/0.9),1.4)));
            v=Gauss(d,0.05)*1.3;
            if(d<0) v+=Math.Exp(d/0.17)*0.55*(0.4+0.6*Hash(L.Index*3.1+Math.Floor(t*24)))*(1-Sm(1,1.9,t));
            outc=Mul(Mix(hot,P.C0,Cl(-d*3)),v);
        }
        var a=t-(0.3+0.9*(1-Math.Pow(1-(qc+0.12)/1.32,1/1.4)));
        if(a>0)
        {
            double sg=o%2!=0?-1:1,g=Sm(2,3.5,a),fin=Sm(3.5,4.3,a);
            var head=(dn?1:-1)*Math.PI/2+sg*Tau*(a<2?0.5*a+1-Math.Pow(1-a/2,3):2+0.5*(a-2));
            if(L.Rim)
            {
                var db=Wrap(sg*(head-L.Angle));var len=1.7+(Tau-1.7)*g;
                v=Math.Max(Gauss(Math.Min(db,Tau-db),0.42)*1.25*(1-g),db<len?Math.Pow(1-db/len,1.6*(1-g)):0)*Sm(0,0.25,a);
                v*=1+0.35*Sm(3.1,3.5,a)*(1-fin);
                outc=Add(outc,Mul(Mix(hot,tgt,Cl(0.75*g*g+0.25*g*db/Tau+fin)),v));
                if(a>3.3&&a<4.1&&Hash(L.Index*9.7+Math.Floor(a*18))>0.7) outc=Add(outc,Mul(White,0.7*(1-Math.Abs(a-3.7)/0.4)));
            }
            else
            {
                v=0.1*Sm(0,0.4,a)*(1-g)+Sm(3.3,3.6,a)*(1+0.4*(1-fin));
                outc=Add(outc,Mul(Mix(hot,tgt,0.4+0.6*fin),v));
            }
        }
        return outc;
    }
    static FanColor Lighthouse(FanScene s,FanLight L,double t,FanPalette P)
    {
        var dir=Str(s,"dir","cw");
        double sg=dir=="ccw"?1:-1,th=sg*t*1.1,k=1,w=0.25+Num(s,"width",45)/100*0.7;
        if(dir=="swing"){th=-Math.PI/2+Math.Sin(t*0.8)*2.9;k=Math.Cos(t*0.8);sg=k<0?-1:1;k=Math.Abs(k);}
        double ux=Math.Cos(th),uy=Math.Sin(th),v=Gauss(L.Y*ux-L.X*uy,w)*Sm(-0.6,0.5,L.X*ux+L.Y*uy);
        var glow=L.X*L.X+L.Y*L.Y>0.25?Math.Exp(-Wrap(sg*(th-Math.Atan2(L.Y,L.X)))/0.8)*0.3*k:0;
        return Add(Mul(P.C0,0.1),Add(Mul(Mix(P.C1,White,0.3),v*1.2),Mul(P.C1,glow)));
    }
    static FanColor Hearth(FanScene s,FanLight L,double t,FanPalette P)
    {
        double ht=0.5+Num(s,"height",55)/100*0.8,lv=0.5+Num(s,"live",50)/100*1.5;
        var n=Noise(L.X*1.3+7,L.Y*0.9-t*lv*1.5,t*lv*0.4);var m=Noise(L.X*2.7,L.Y*2.3-t*lv*2.8,t*0.9+5);
        var q=Cl(1.15-L.H/ht+(n-0.5)*(0.3+1.5*L.H)+(m-0.5)*0.45);
        if(Str(s,"col","desk")=="fire") return new(Cl(q*2.6),Cl(q*2.6-0.9)*0.85,Cl(q*2.6-1.9)*0.6);
        return q<0.45?Mul(P.C0,q/0.45):q<0.85?Mix(P.C0,P.C1,(q-0.45)/0.4):Mix(P.C1,White,(q-0.85)/0.15*0.7);
    }
    static FanColor Meteor(FanScene s,FanLight L,double t,FanPalette P)
    {
        double per=3.8-Num(s,"often",50)/100*3,k0=Math.Floor(t/per);
        var q=Str(s,"dir","fall")=="rise"?1-L.H:L.H;var outc=Mul(P.C0,0.08);
        for(var k=k0;k>k0-4;k--)
        {
            var a=t-(k+Hash(k*1.9)*0.4)*per;if(a<0) continue;
            var d=q-(1.1-1.2*Math.Pow(a/1.1,1.15));
            var side=Gauss(L.X-(Hash(k*2.7+2)-0.5)*1.3,0.8);var v=Gauss(d,0.035)*1.3*side;
            if(d>0) v+=Math.Exp(-d/0.24)*(Hash(L.Index*5.3+k*11+Math.Floor(t*16))>0.4?0.7:0.18)*side*Math.Exp(-Math.Max(0,a-1.1)*3);
            outc=Add(outc,Mul(Mix(P.Hot,Mix(P.C1,P.C0,Cl(d*2.5)),Cl(d*9)),v));
            if(a>1.02&&q<0.3) outc=Add(outc,Mul(Mix(P.C1,White,0.3),Math.Exp(-(a-1.02)*3.5)*(1-q/0.3*0.7)*0.9));
        }
        return outc;
    }
    static FanColor Scanner(FanScene s,FanLight L,double t,FanPalette P)
    {
        var vel=Math.Sin(t*1.25);var d=(0.5-0.47*Math.Cos(t*1.25)-L.H)*(vel<0?-1:1);
        var v=Gauss(d,0.03+Num(s,"thick",35)/100*0.09)+(d>0?Math.Exp(-d/(0.04+Num(s,"trail",50)/100*0.4))*0.55*Math.Abs(vel):0);
        return Add(Mul(P.C0,0.12),Mul(Mix(Mix(P.C0,White,0.5),P.C1,Sm(-0.4,0.4,vel)),Math.Min(v,1.2)));
    }
    static FanColor Drift(FanScene s,FanLight L,double t,FanPalette P)
    {
        var z=1.15-Num(s,"size",55)/100*0.85;
        var n=(Noise(L.X*z,L.Y*z+t*0.07,t*0.16)+0.5*Noise(L.X*z*2+9,L.Y*z*2,t*0.23+4))/1.5;
        return Mul(P.At(Cl(0.5+(n-0.5)*(1.5+Num(s,"con",50)/100*5))),0.3+0.7*Sm(0.25,0.75,Noise(L.X*z+20,L.Y*z+3,t*0.13+7)));
    }
    static FanColor Gears(FanScene s,FanLight L,double t,FanPalette P)
    {
        var col=OwnOf(s,L)??P.C0;if(!L.Rim) return Mul(P.C1,0.3);
        var count=(int)Num(s,"n",2);if(count is<1 or>3) count=2;
        double sec=Tau/count,sg=L.Fan==1?-1:1;
        var w=Wrap(sg*(sg*t*2.2+(L.Fan==1?sec/2:0)-L.Angle));var db=w%sec;var tl=0.35+Num(s,"tail",50)/100*(sec-0.7);
        if(count>1&&(long)Math.Floor((w+0.6)%Tau/sec)%2==1) col=P.C1;
        return Add(Mul(col,0.05),Mul(col,Math.Max(Gauss(Math.Min(db,sec-db),0.4),db<tl?Math.Pow(1-db/tl,1.5)*0.9:0)));
    }
}
// What a colour becomes before it is shown or sent (design 8.7).
public static class FanBytes
{
    static double Clamp(double v)=>!(v>0)?0:v>1?1:v;
    static (double r,double g,double b) Spilled(FanColor c)
    {
        double r=c.R,g=c.G,b=c.B,m=Math.Max(r,Math.Max(g,b));
        if(m>1){var x=0.55*(m-1);r+=x;g+=x;b+=x;}
        return (Clamp(r),Clamp(g),Clamp(b));
    }
    public static Rgb Shown(FanColor c)
    {
        var (r,g,b)=Spilled(c);
        byte Ch(double v)=>(byte)Math.Round(v*255,MidpointRounding.AwayFromZero);
        return new(Ch(r),Ch(g),Ch(b));
    }
    public static Rgb Sent(FanColor c,bool dark,DeviceTuning? tuning,int pageBrightness)
    {
        if(dark) return Rgb.Black;
        var (r,g,b)=Spilled(c);
        return LightingLayers.TuneExact(r*255,g*255,b*255,tuning,pageBrightness);
    }
}
