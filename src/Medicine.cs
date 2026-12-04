using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Ocr;

internal static class Medicine
{
    // Match the original inventory templates at five scales on a reduced grayscale image.
    static byte[] Gray(Bitmap source,int w,int h)
    {
        using(var scaled=new Bitmap(w,h,PixelFormat.Format32bppArgb)) {
            using(var g=Graphics.FromImage(scaled)) g.DrawImage(source,0,0,w,h);
            var pixels=new byte[w*h*4];
            var bits=scaled.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try { Marshal.Copy(bits.Scan0,pixels,0,pixels.Length); } finally { scaled.UnlockBits(bits); }
            var values=new byte[w*h];
            for(int i=0;i<values.Length;i++) values[i]=(byte)((pixels[4*i]*29+pixels[4*i+1]*150+pixels[4*i+2]*77)>>8);
            return values;
        }
    }
    static Point? Locate(Bitmap screen,string[] assets,double threshold,CancellationToken token)
    {
        const int step=4;
        int width=screen.Width/step,height=screen.Height/step;
        var image=Gray(screen,width,height);
        var sums=new double[height+1,width+1]; var squares=new double[height+1,width+1];
        for(int y=0;y<height;y++) {
            double row=0,sq=0;
            for(int x=0;x<width;x++) {
                int v=image[y*width+x]; row+=v; sq+=v*v;
                sums[y+1,x+1]=sums[y,x+1]+row; squares[y+1,x+1]=squares[y,x+1]+sq;
            }
        }
        Point? best=null; double score=threshold;
        foreach(string asset in assets)
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(asset))
        using(var template=new Bitmap(stream)) {
            foreach(double scale in new[]{1,.9,1.1,.8,1.2}) {
                int w=Math.Max(2,(int)Math.Round(template.Width*scale/step)),h=Math.Max(2,(int)Math.Round(template.Height*scale/step));
                var small=Gray(template,w,h);
                double mean=small.Average(v=>(double)v);
                var weights=small.Select(v=>v-mean).ToArray();
                double energy=weights.Sum(v=>v*v);
                for(int y=0;y<=height-h;y++) {
                    token.ThrowIfCancellationRequested();
                    for(int x=0;x<=width-w;x++) {
                        double sum=sums[y+h,x+w]-sums[y,x+w]-sums[y+h,x]+sums[y,x];
                        double sq=squares[y+h,x+w]-squares[y,x+w]-squares[y+h,x]+squares[y,x];
                        double norm=Math.Sqrt(energy*Math.Max(0,sq-sum*sum/(w*h)));
                        if(norm<1) continue;
                        double dot=0;
                        for(int j=0;j<h;j++) for(int i=0;i<w;i++) dot+=image[(y+j)*width+x+i]*weights[j*w+i];
                        if(dot>score*norm) {score=dot/norm; best=new Point((x+w/2)*step,(y+h/2)*step);}
                    }
                }
            }
        }
        return best;
    }
    static async Task ClickTemplate(IntPtr hwnd,string[] names,double threshold,CancellationToken t)
    {
        var area=Game.Area(hwnd,false);
        using(var screen=Game.Capture(area)) {
            var hit=await Task.Run(()=>Locate(screen,names,threshold,t),t);
            t.ThrowIfCancellationRequested();
            if(!hit.HasValue) throw new InvalidOperationException("未找到背包工具或所选药品。");
            Game.Click(hwnd,new Point(area.X+hit.Value.X,area.Y+hit.Value.Y));
        }
    }
    internal static async Task Use(IntPtr hwnd,OcrEngine engine,int drug,CancellationToken t)
    {
        Game.Key(hwnd,'B');
        try {
            await Task.Delay(500,t);
            await ClickTemplate(hwnd,new[]{"tool.png","tool2.png","tool3.png"},.8,t);
            await Task.Delay(500,t);
            var area=Game.Area(hwnd,false);
            using(var bmp=Game.Capture(area)) {
                var result=await Game.Read(engine,bmp,t);
                t.ThrowIfCancellationRequested();
                var hits=result.Lines.SelectMany(line=> {
                    var words=line.Words.ToList();
                    var boxes=new System.Collections.Generic.List<Windows.Foundation.Rect>();
                    for(int i=0;i<words.Count;i++) {
                        string text="";
                        for(int j=i;j<words.Count && text.Length<3;j++) {
                            text+=Game.Compact(words[j].Text);
                            if(text=="消耗品") {
                                var a=words[i].BoundingRect; var b=words[j].BoundingRect;
                                boxes.Add(new Windows.Foundation.Rect(a.X,a.Y,b.Right-a.X,Math.Max(a.Height,b.Height)));
                            }
                        }
                    }
                    return boxes;
                }).ToList();
                if(hits.Count==0) throw new InvalidOperationException("未找到“消耗品”。");
                var rect=hits[Math.Min(1,hits.Count-1)];
                Game.Click(hwnd,new Point(area.X+(int)(rect.X+rect.Width/2),area.Y+(int)(rect.Y+rect.Height/2)));
            }
            await Task.Delay(1000,t);
            await ClickTemplate(hwnd,new[]{drug==1?"med_template_med2.png":"med_template_med1.png"},.6,t);
            await Task.Delay(500,t); Game.Key(hwnd,'F'); await Task.Delay(500,t);
        } finally { if(!t.IsCancellationRequested && Game.Foreground()==hwnd) Game.Key(hwnd,'B'); }
    }
}
