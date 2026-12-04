using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Media.Ocr;

internal sealed class PickupReader
{
    readonly string[] known;
    const string Marker=@"[xX×✕＊*+]";
    static readonly Regex Prefix=new Regex(@"^(?:获得(?:了|物品|道具)?|获取(?:物品|道具)?|拾取|采集成功)[:：]?");
    static readonly Regex Count=new Regex(@"^(?:(?:"+Marker+@")([0-9]+)(?:个|份)?|([0-9]+)(?:个|份)?)$");
    static readonly Regex LeadingCount=new Regex(@"^"+Marker+@"([0-9]+)(.+)$");
    internal PickupReader(params string[] names) {
        known=names.Select(Normalize).Where(n=>n.Length>0).Distinct().OrderByDescending(n=>n.Length).ToArray();
    }
    internal static string Normalize(string s) {return Game.Compact((s??"").Normalize(NormalizationForm.FormKC));}
    static int Amount(string digits) {
        int n;return Int32.TryParse(digits,out n) && n>0 ? n : 0;
    }
    // Keep row boundaries: a number in a quest or in the next pickup belongs to a different line.
    internal Dictionary<string,List<int>> Parse(IEnumerable<string> rows)
    {
        var result=new Dictionary<string,List<int>>();
        foreach(string raw in rows) {
            string line=Normalize(raw);
            var prefix=Prefix.Match(line);
            string body=line.Substring(prefix.Length), item=null; int quantity=0;
            var leading=LeadingCount.Match(body);
            if(leading.Success) {
                item=leading.Groups[2].Value;
                if(!known.Contains(item)) continue;
                quantity=Amount(leading.Groups[1].Value);
            } else foreach(var name in known) {
                if(!body.StartsWith(name,StringComparison.Ordinal)) continue;
                string suffix=body.Substring(name.Length);
                if(suffix.Length==0) {if(prefix.Success) {item=name;quantity=1;} break;}
                var count=Count.Match(suffix);
                if(count.Success) {item=name;quantity=Amount(count.Groups[1].Value+count.Groups[2].Value);break;}
            }
            if(item==null || quantity==0) continue;
            List<int> list;
            if(!result.TryGetValue(item,out list)) result[item]=list=new List<int>();
            list.Add(quantity);
        }
        return result;
    }
    internal List<PickupLine> Frame(OcrResult result,Bitmap bitmap)
    {
        var rows=result.Lines.Where(l=>l.Words.Count>0).Select(l=>new {
            Text=Normalize(l.Text), Left=l.Words.Min(w=>w.BoundingRect.Left),Right=l.Words.Max(w=>w.BoundingRect.Right),
            Top=l.Words.Min(w=>w.BoundingRect.Top), Bottom=l.Words.Max(w=>w.BoundingRect.Bottom)
        }).ToArray();
        var found=new List<PickupLine>();
        foreach(var row in rows) {
            string name=row.Text;
            if(known.Contains(name)) {
                int height=(int)Math.Ceiling(row.Bottom-row.Top);
                var amount=rows.Where(q=>q.Right<=row.Left+2 && row.Left-q.Right<6*height &&
                    Math.Min(row.Bottom,q.Bottom)-Math.Max(row.Top,q.Top)>=.5*Math.Min(height,q.Bottom-q.Top) &&
                    Regex.IsMatch(q.Text,"^"+Marker+"[0-9]+$")).OrderByDescending(q=>q.Right).FirstOrDefault();
                int n=BannerAmount.Read(bitmap,(int)row.Left,(int)row.Top,height);
                if(n>0) name="×"+n+name;
                else if(amount!=null) name=amount.Text+name;
            }
            var parsed=Parse(new[]{name}).FirstOrDefault();
            if(parsed.Key==null && !known.Contains(row.Text)) continue;
            found.Add(new PickupLine {
                Name=parsed.Key??row.Text, Quantity=parsed.Key==null?0:parsed.Value[0],
                X=(int)row.Left,Y=(int)Math.Round((row.Top+row.Bottom)/2),Height=(int)Math.Ceiling(row.Bottom-row.Top)
            });
        }
        return found.OrderBy(r=>r.Y).ToList();
    }
}

internal sealed class PickupLine
{
    internal string Name;
    internal int X,Y,Height,Quantity;
}

internal sealed class PickupWindow
{
    sealed class Track
    {
        internal string Name;
        internal int X,Y,Quantity,LastSeen;
        internal bool Baseline;
    }
    readonly List<Track> tracks=new List<Track>();
    List<PickupLine> previous;
    int scroll;
    int sample;

    internal PickupWindow(List<PickupLine> baseline) { Apply(baseline,true); }

    // Visible rows slide upward together. Measure their displacement before matching
    // them so a new toast in a vacated screen slot gets its own identity.
    static int ScrollStep(List<PickupLine> before,List<PickupLine> after)
    {
        var offsets=new HashSet<int>{0};
        foreach(var a in before) foreach(var b in after) {
            int up=a.Y-b.Y;
            if(a.Name==b.Name && Math.Abs(a.X-b.X)<=a.Height && up>0 && up<=3.5*a.Height)
                offsets.Add(up);
        }
        int best=0;
        double bestScore=0;
        // The oldest toast can stay pinned while the rows below it slide away.
        // When a lower slot appears to move DOWN, the next row has taken its place.
        bool replacing=before.Count>1 && after.Count>1 && before.Skip(1).Any(a=>
            after.Any(b=>b.Name==a.Name && Math.Abs(a.X-b.X)<=a.Height &&
                b.Y-a.Y>Math.Max(3,a.Height*.22) && b.Y-a.Y<a.Height));
        foreach(int up in offsets.OrderBy(v=>v)) {
            double score=0;
            foreach(var a in before) {
                double closest=0;
                foreach(var b in after) {
                    if(a.Name!=b.Name || Math.Abs(a.X-b.X)>a.Height) continue;
                    double error=Math.Abs(a.Y-up-b.Y);
                    closest=Math.Max(closest,1-error/Math.Max(3.0,a.Height*.38));
                }
                score+=closest*(replacing && a==before[0] ? .65 : 1);
            }
            if(score>bestScore+.08) {best=up;bestScore=score;}
        }
        return best;
    }

    internal Dictionary<string,long> Update(List<PickupLine> lines) {return Apply(lines,false);}
    Dictionary<string,long> Apply(List<PickupLine> lines,bool baseline)
    {
        var changes=new Dictionary<string,long>();
        sample++;
        tracks.RemoveAll(r=>sample-r.LastSeen>12);
        if(tracks.Count==0) {previous=null;scroll=0;}
        if(lines.Count==0) return changes;
        if(previous!=null) scroll+=ScrollStep(previous,lines);
        var used=new HashSet<Track>();
        foreach(var line in lines) {
            int y=line.Y+scroll;
            var track=tracks.Where(r=>!used.Contains(r) && r.Name==line.Name &&
                Math.Abs(r.Y-y)<=line.Height*.9 && Math.Abs(r.X-line.X)<=line.Height*1.6)
                .OrderBy(r=>Math.Abs(r.Y-y)).FirstOrDefault();
            if(track==null) {
                track=new Track{Name=line.Name,Y=y,Baseline=baseline};
                tracks.Add(track);
            }
            track.X=line.X;
            track.Y=y;
            track.LastSeen=sample;
            used.Add(track);
            if(line.Quantity>track.Quantity) {
                long sum;changes.TryGetValue(line.Name,out sum);
                if(!track.Baseline) changes[line.Name]=sum+line.Quantity-track.Quantity;
                track.Quantity=line.Quantity;
            }
        }
        previous=lines;
        return changes;
    }
}

internal sealed class RunTotals
{
    readonly Dictionary<string,long> amounts;
    internal RunTotals(params string[] selected) {
        amounts=selected.Select(PickupReader.Normalize).Where(n=>n.Length>0).Distinct().ToDictionary(n=>n,n=>0L);
    }
    internal int Confirmed;
    internal long Count(string name) {
        long n;return amounts.TryGetValue(PickupReader.Normalize(name),out n)?n:0;
    }
    internal string Add(Dictionary<string,long> changes) {
        var entries=new List<string>();
        foreach(var pair in changes) {
            if(!amounts.ContainsKey(pair.Key)) continue;
            amounts[pair.Key]+=pair.Value;
            entries.Add(pair.Key+" +"+pair.Value);
        }
        return String.Join("、",entries);
    }
    internal string Summary() {
        var totals="确认采集 "+Confirmed+" 次";
        if(amounts.Count>0) totals+="  ·  指定物品合计 "+amounts.Values.Sum()+" 个\n"+String.Join("、",amounts.Select(p=>p.Key+" "+p.Value+" 个"));
        return totals;
    }
    internal bool LimitReached(Options o) {
        return (o.goods1_threshold>0 && Count(o.goods_name_1)>=o.goods1_threshold) ||
               (o.goods2_threshold>0 && Count(o.goods_name_2)>=o.goods2_threshold);
    }
}
