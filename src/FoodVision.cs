using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

internal sealed class FoodView
{
    internal bool World, Bag, Items, Ordinary, Buff, CanEat;
    internal Point? PinnedNoodles;
}

internal sealed class FoodVision
{
    // All positions refer to the 1920 x 1080 game UI.
    sealed class Frame {
        internal readonly int Width;
        internal readonly byte[] Color,Gray;
        internal Frame(Bitmap b) {
            Width=b.Width;
            var data=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            Color=new byte[b.Width*b.Height*4];
            try {for(int y=0;y<b.Height;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),Color,y*Width*4,Width*4);}
            finally {b.UnlockBits(data);}
            Gray=new byte[b.Width*b.Height];
            for(int i=0;i<Gray.Length;i++)Gray[i]=(byte)((Color[4*i]*29+Color[4*i+1]*150+Color[4*i+2]*77)>>8);
        }
        internal bool Gold(int x,int y,int w,int h) {
            int hits=0;
            for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
                int k=4*(j*Width+i);
                if(Color[k+2]>110 && Color[k+2]-Color[k]>55 && Color[k+1]-Color[k]>19)hits++;
            }
            return hits>w*h/28;
        }
    }
    sealed class Pattern {
        readonly List<int> offsets=new List<int>(),values=new List<int>();
        readonly int bright,dark;
        readonly double energy,mean;
        internal Pattern(Bitmap image) {
            var f=new Frame(image);
            int sum=0,squares=0,lo=256,hi=-1;
            for(int y=0;y<image.Height;y+=2)for(int x=0;x<image.Width;x+=2){
                int value=f.Gray[y*f.Width+x],offset=y*1920+x;
                offsets.Add(offset);values.Add(value);sum+=value;squares+=value*value;
                if(value<lo){lo=value;dark=offset;}
                if(value>hi){hi=value;bright=offset;}
            }
            mean=(double)sum/values.Count;energy=squares-sum*mean;
        }
        internal bool Hit(Frame f,int x,int y,double threshold) {
            int pos=y*f.Width+x;
            if(f.Gray[pos+bright]-f.Gray[pos+dark]<18)return false;
            int sum=0,squares=0;long dot=0;
            for(int i=0;i<values.Count;i++){
                int v=f.Gray[pos+offsets[i]];sum+=v;squares+=v*v;dot+=values[i]*v;
            }
            double centered=dot-sum*mean;
            return centered>0 && centered*centered>=threshold*threshold*energy*(squares-(double)sum*sum/values.Count);
        }
    }
    readonly Dictionary<string,Pattern> patterns=new Dictionary<string,Pattern>();
    internal FoodVision() {
        foreach(string name in new[]{"world","chatkey","tabkey","bag","ordinary","noodles","star","name","eat","buff","buff_shadow"}){
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("food_"+name+".png"))
            using(var image=new Bitmap(s))patterns[name]=new Pattern(image);
        }
    }
    bool Find(Frame f,string key,int x,int y,int w,int h,double threshold) {
        var p=patterns[key];
        for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)if(p.Hit(f,i,j,threshold))return true;
        return false;
    }
    internal FoodView Inspect(Bitmap image,bool checkDetails=false) {
        if(Math.Abs((double)image.Width/image.Height-16.0/9)>.025)
            throw new InvalidOperationException("炒鸡面识别需要 16:9 游戏画面，建议 1920×1080。");
        Frame f;
        using(var scaled=image.Width==1920 && image.Height==1080?null:new Bitmap(image,1920,1080))
            f=new Frame(scaled??image);
        var v=new FoodView();
        v.Bag=Find(f,"tabkey",1336,153,5,5,.78) && Find(f,"bag",1536,151,5,5,.76);
        v.World=!v.Bag && Find(f,"world",1788,16,5,5,.77) && Find(f,"chatkey",17,1017,5,5,.68);
        if(!v.Bag && !v.World)return v;
        v.Buff=Find(f,"buff",730,915,440,51,.74) || Find(f,"buff_shadow",730,915,440,51,.74);
        if(!v.Bag)return v;
        v.Items=f.Gold(1538,153,31,35) && Find(f,"ordinary",1425,210,7,7,.72);
        v.Ordinary=v.Items && f.Gold(1428,213,100,29);
        if(!v.Ordinary)return v;
        for(int row=0;row<7 && !v.PinnedNoodles.HasValue;row++)for(int col=0;col<6;col++){
            int x=1339+(int)Math.Round(col*91.2),y=264+(int)Math.Round(row*91.2);
            if(f.Gold(x+55,y+3,19,19) && Find(f,"star",x+54,y+1,7,7,.78) &&
                Find(f,"noodles",x+5,y+18,9,9,.82)){
                v.PinnedNoodles=new Point(x+38,y+39);break;
            }
        }
        if(checkDetails && v.PinnedNoodles.HasValue)
            v.CanEat=Find(f,"name",450,90,1040,750,.86) && Find(f,"eat",850,180,930,838,.87);
        return v;
    }
}
