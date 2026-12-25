using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
namespace Aemeath;

internal partial class ChatWindow {
    const int ThinkSeconds=75;
    CancellationTokenSource pendingThought;
    bool ThinkingNow=>pendingThought!=null;
    internal void ThinkChanged(object sender,RoutedEventArgs e){
        if(((ToggleButton)sender).IsChecked==opt.Thinking)return;
        if(ThinkingNow){
            // Skip just the optional step. The send/stop button still cancels the whole turn.
            pendingThought.Cancel();
        }else if(!busy&&!exiting){
            opt.Thinking=!opt.Thinking;
            try{opt.Save();}catch(Exception){ShowNotice("已切换模式，但未能保存，下次启动时请重新选择。");}
        }
        RefreshThinking();
        if(orb!=null)orb.FocusEditor();else Input.Focus();
    }
    void RefreshThinking(){
        void Update(ToggleButton b){
            if(UsingApi){
                b.IsChecked=false;b.IsEnabled=false;b.Content="API";
                b.ToolTip="思考由 API 模型控制。切回本地后恢复原思考开关。";
                return;
            }
            b.IsChecked=opt.Thinking;
            b.IsEnabled=!busy||ThinkingNow;
            b.Content=ThinkingNow?"跳过":"思考";
            b.ToolTip=ThinkingNow?"仅本轮改用快速回复，下次仍会思考":opt.Thinking?
                "已开启思考 · 等待时间较长，点击关闭":"开启思考 · 让她在回复前多想一会儿";
            System.Windows.Automation.AutomationProperties.SetName(b,ThinkingNow?"跳过本轮思考":"思考模式");
        }
        Update(Think);
        if(orb!=null){
            Update(orb.Think);
            if(ThinkingNow)orb.ShortState.Text="思考中";
        }
    }
    async Task<string> Reply(List<Line> messages,Action<string> stream,CancellationToken ct,bool image,int limit,
                             bool precise,bool think,TextBlock bubble){
        if(UsingApi)return await ModelApi.Send(opt.Api,messages,stream,ct,preview?apiTestTransport:null);
        if(!think)return await engine.Send(messages,stream,ct,image,limit,precise);
        await engine.Ready(ct);
        ct.ThrowIfCancellationRequested();
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        var elapsed=Stopwatch.StartNew();
        bool skipped=false;
        void FinishWait(){
            if(!ThinkingNow)return;
            budget.CancelAfter(Timeout.Infinite);
            timer.Stop();pendingThought=null;
            if(!exiting)SetStatus();
        }
        void ShowProgress(){
            if(!ThinkingNow||exiting)return;
            int seconds=(int)elapsed.Elapsed.TotalSeconds;
            bubble.Text=seconds==0?"正在思考…":$"正在思考 · {seconds} 秒";
        }
        try{
            pendingThought=budget;budget.CancelAfter(TimeSpan.FromSeconds(ThinkSeconds));
            timer.Tick+=(_,_)=>ShowProgress();
            timer.Start();ShowProgress();SetStatus();orb?.Tail(true);ToBottom();
            return await engine.Send(messages,text=>{
                budget.Token.ThrowIfCancellationRequested();
                FinishWait();stream(text);
            },budget.Token,image,limit,precise,think:true);
        }catch(OperationCanceledException) when(!ct.IsCancellationRequested && budget.IsCancellationRequested){
            skipped=elapsed.Elapsed.TotalSeconds<ThinkSeconds-0.1;
        }catch(NoThinkingAnswer){
            // No visible answer within the model's output allowance.
        }finally{FinishWait();}
        ct.ThrowIfCancellationRequested();
        bubble.Text="正在快速回复…";
        if(!skipped)ShowNotice("思考未能及时完成，本轮已切换为快速回复。");
        Paths.Log(skipped?"已跳过本轮思考":"思考未得到正文，切换快速回复");
        // Reuse the prepared input only. Never invoke the screen tool or index memory twice.
        return await engine.Send(messages,stream,ct,image,limit,precise);
    }
}
