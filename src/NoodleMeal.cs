using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

internal enum MealAction { Wait, Ready, Open, Items, Ordinary, Select, Eat, Close }
internal sealed class NoodleMeal
{
    enum Stage { Watch, CheckMissing, OpenBag, Items, Ordinary, Details, Effect, Closing }
    Stage stage;
    double deadline;
    double? unknownSince;
    const double EffectSeconds=600,PrepareSeconds=30,OpenReserve=7,CloseReserve=3;
    double? expires,earlyPress;
    double? freshPress;
    bool renewing;
    readonly FoodVision vision=new FoodVision();
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    internal bool CheckDetails {get{return stage==Stage.Details;}}
    internal MealAction Step(FoodView v,double now,double? collectAt=null) {
        double left=collectAt.HasValue?collectAt.Value-now:double.PositiveInfinity;
        if(freshPress.HasValue && v.Buff){
            expires=freshPress.Value+EffectSeconds;freshPress=null;earlyPress=null;
        }
        if(earlyPress.HasValue && expires.HasValue && now>expires.Value+2 && v.Buff){
            expires=earlyPress.Value+EffectSeconds;earlyPress=null;
        }
        if(left<=CloseReserve && v.Bag && stage!=Stage.Closing){
            stage=Stage.Closing;deadline=now+5;renewing=false;
            return MealAction.Close;
        }
        if(stage==Stage.Watch || stage==Stage.CheckMissing){
            if(!v.World && !v.Bag){
                stage=Stage.Watch;
                if(!unknownSince.HasValue)unknownSince=now;
                if(now-unknownSince.Value>=5)throw new InvalidOperationException("未识别到大世界或背包，请检查画面后重新开始。");
                return MealAction.Wait;
            }
            unknownSince=null;
            if(v.World && left<=OpenReserve){
                stage=Stage.Watch;renewing=false;return MealAction.Ready;
            }
            renewing=v.Buff && expires.HasValue && !earlyPress.HasValue && collectAt.HasValue && left<=PrepareSeconds &&
                expires.Value>=now && expires.Value>=collectAt.Value-PrepareSeconds &&
                expires.Value<=collectAt.Value+5;
            if(v.Buff && v.World && !renewing){stage=Stage.Watch;return MealAction.Ready;}
            if(!v.Bag){
                if(stage==Stage.Watch){stage=Stage.CheckMissing;deadline=now+.6;return MealAction.Wait;}
                if(now<deadline)return MealAction.Wait;
                stage=Stage.OpenBag;deadline=now+5;return MealAction.Open;
            }
            stage=Stage.OpenBag;deadline=now+5;
        }
        if(stage==Stage.Closing && v.World){
            stage=Stage.Watch;renewing=false;return MealAction.Ready;
        }
        if(now>=deadline)throw new InvalidOperationException(
            stage==Stage.Effect?"已按 F，但未确认采药增益，请检查游戏画面。":
            stage==Stage.Details?"未同时认出炒鸡面名称和「F 食用」，请检查所选物品。":
            stage==Stage.Ordinary && v.Ordinary?"普通道具首页未找到带黄色星标的炒鸡面，请检查库存和置顶。":
            "等待背包界面切换超时，请检查游戏画面。");
        if(!v.Bag || stage==Stage.Closing)return MealAction.Wait;
        if(v.Buff && (!renewing || stage==Stage.Effect)){
            stage=Stage.Closing;deadline=now+5;return MealAction.Close;
        }
        if(stage==Stage.OpenBag){
            stage=Stage.Items;deadline=now+5;
            if(!v.Items)return MealAction.Items;
        }
        if(stage==Stage.Items && v.Items){
            stage=Stage.Ordinary;deadline=now+5;
            if(!v.Ordinary)return MealAction.Ordinary;
        }
        if(stage==Stage.Ordinary && v.Ordinary && v.PinnedNoodles.HasValue){
            stage=Stage.Details;deadline=now+5;return MealAction.Select;
        }
        if(stage==Stage.Details && v.CanEat){
            if(renewing)earlyPress=now;
            else freshPress=now;
            stage=Stage.Effect;deadline=now+6;return MealAction.Eat;
        }
        return MealAction.Wait;
    }
    internal async Task Check(IntPtr hwnd,CancellationToken t,Action<string> log,double? secondsUntilCollect){
        double? collectAt=clock.Elapsed.TotalSeconds+secondsUntilCollect;
        if(stage==Stage.Watch && secondsUntilCollect<=OpenReserve)return;
        while(true){
            t.ThrowIfCancellationRequested();
            var area=Game.Area(hwnd,false);
            FoodView view;
            using(var frame=Game.Capture(area))
                view=await Task.Run(()=>vision.Inspect(frame,CheckDetails),t);
            t.ThrowIfCancellationRequested();
            if(Game.Area(hwnd,false)!=area)throw new FocusChanged();
            var action=Step(view,clock.Elapsed.TotalSeconds,collectAt);
            if(action==MealAction.Ready)return;
            if(action==MealAction.Open || action==MealAction.Close || action==MealAction.Eat){
                bool eat=action==MealAction.Eat;
                await Game.Tap(hwnd,Binding.Parse(eat?"F":"B"),t);
                log(eat?"已核对炒鸡面和食用提示，按 F 食用。":action==MealAction.Open?
                    (renewing?"采药增益预计在采集前后到期，提前打开背包补食。":"未检测到采药增益，打开背包。"):
                    (view.Buff?"已识别采药增益，关闭背包。":"临近采集，先关闭背包。"));
            }else if(action!=MealAction.Wait){
                Point point=action==MealAction.Items?new Point(1553,171):
                    action==MealAction.Ordinary?new Point(1478,228):view.PinnedNoodles.Value;
                await Game.Click(hwnd,new Point(area.Left+point.X*area.Width/1920,area.Top+point.Y*area.Height/1080),t);
            }
            await Task.Delay(action==MealAction.Wait?180:300,t);
        }
    }
}
