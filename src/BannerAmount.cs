using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

// The toast draws its multiplier in a smaller font, in a column left of the item name.
// Chinese OCR often finds the name while omitting this entire column.
internal static class BannerAmount
{
    sealed class Glyph
    {
        public char Value;
        public double Aspect;
        public bool[] Pixels;
    }
    static readonly Lazy<List<Glyph>> Alphabet=new Lazy<List<Glyph>>(BuildAlphabet);
    static Glyph Sample(bool[,] mask,Rectangle box,char value) {
        var glyph=new Glyph{Value=value,Aspect=(double)box.Width/box.Height,Pixels=new bool[16*20]};
        for(int y=0;y<20;y++) for(int x=0;x<16;x++)
            glyph.Pixels[y*16+x]=mask[box.Left+(2*x+1)*box.Width/32,box.Top+(2*y+1)*box.Height/40];
        return glyph;
    }
    static Rectangle Bounds(bool[,] mask,int start,int end) {
        int l=end,r=start,t=mask.GetLength(1),b=-1;
        for(int x=start;x<end;x++) for(int y=0;y<mask.GetLength(1);y++) if(mask[x,y]) {
            l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
        }
        return b<0?Rectangle.Empty:Rectangle.FromLTRB(l,t,r+1,b+1);
    }
    static void AddPattern(List<Glyph> alphabet,char c,string pattern) {
        var lines=pattern.Split('/');var mask=new bool[lines[0].Length,lines.Length];
        for(int y=0;y<lines.Length;y++) for(int x=0;x<lines[y].Length;x++) mask[x,y]=lines[y][x]=='#';
        alphabet.Add(Sample(mask,Bounds(mask,0,mask.GetLength(0)),c));
    }
    static List<Glyph> BuildAlphabet() {
        var list=new List<Glyph>();
        AddPattern(list,'x',"..##....##/...##..##./...##.##../....###.../....##..../...####.../..##.##.../.##...##../.#.....#..");
        AddPattern(list,'1',"..##/####/..##/..#./..#./.##./.##./.##./.##./.#../.#../##../.#..");
        using(var b=new Bitmap(52,40))
        using(var g=Graphics.FromImage(b)) {
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            foreach(var family in new[]{"Segoe UI","Arial","Times New Roman"})
            foreach(var style in new[]{FontStyle.Regular,FontStyle.Italic})
            foreach(int size in new[]{15,17,21})
            using(var f=new Font(family,size,style,GraphicsUnit.Pixel))
            foreach(char c in "x0123456789") {
                g.Clear(Color.Black);g.DrawString(c.ToString(),f,Brushes.White,2,1);
                var mask=new bool[b.Width,b.Height];
                for(int y=0;y<b.Height;y++) for(int x=0;x<b.Width;x++) mask[x,y]=b.GetPixel(x,y).R>=110;
                var box=Bounds(mask,0,b.Width);
                if(!box.IsEmpty) list.Add(Sample(mask,box,c));
            }
        }
        return list;
    }
    static char Identify(bool[,] mask,Rectangle box,bool marker) {
        var observed=Sample(mask,box,'?');double best=0,runner=0;char value='?';
        foreach(var group in Alphabet.Value.Where(g=>(g.Value=='x')==marker).GroupBy(g=>g.Value)) {
            double score=0;
            foreach(var model in group) {
                int overlap=0,area=0;
                for(int i=0;i<model.Pixels.Length;i++) {
                    if(model.Pixels[i]||observed.Pixels[i]) area++;
                    if(model.Pixels[i]&&observed.Pixels[i]) overlap++;
                }
                score=Math.Max(score,(double)overlap/Math.Max(1,area)*Math.Sqrt(Math.Min(model.Aspect,observed.Aspect)/Math.Max(model.Aspect,observed.Aspect)));
            }
            if(score>best){runner=best;best=score;value=group.Key;} else runner=Math.Max(runner,score);
        }
        return best>=(marker?.64:.61) && best-runner>=.045?value:'?';
    }
    internal static int Read(Bitmap image,int left,int top,int height) {
        if(height<6 || left<height*2) return 0;
        var rect=Rectangle.Intersect(new Rectangle(0,0,image.Width,image.Height),
            Rectangle.FromLTRB(left-height*7,top-height/5,left-height/2,top+height+height/4));
        if(rect.Width<4 || rect.Height<4) return 0;
        var mask=new bool[rect.Width,rect.Height];
        for(int x=0;x<rect.Width;x++) for(int y=0;y<rect.Height;y++) {
            var c=image.GetPixel(rect.X+x,rect.Y+y); mask[x,y]=Math.Min(c.R,Math.Min(c.G,c.B))>=150;
        }
        var boxes=new List<Rectangle>();int start=-1;
        for(int x=0;x<=rect.Width;x++) {
            bool ink=x<rect.Width && !Bounds(mask,x,x+1).IsEmpty;
            if(ink && start<0) start=x;
            if(!ink && start>=0) {
                var box=Bounds(mask,start,x);start=-1;
                if(box.Height>=height*.28 && box.Height<=height*1.2) boxes.Add(box);
            }
        }
        for(int i=0;i+1<boxes.Count;i++) {
            var mark=boxes[i];
            if(Identify(mask,mark,true)!='x') continue;
            int n=0;var prev=mark;
            for(int j=i+1;j<boxes.Count;j++) {
                var digit=boxes[j];
                if(digit.Left-prev.Right>height*.65 || Math.Abs(digit.Bottom-mark.Bottom)>height*.35) break;
                var c=Identify(mask,digit,false);
                if(c=='?' || n>99999) return 0;
                n=10*n+c-'0';prev=digit;
            }
            if(n>0) return n;
        }
        return 0;
    }
}
