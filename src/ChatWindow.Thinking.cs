using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
namespace Aemeath;

internal partial class ChatWindow {
    const int ThinkSeconds=75;
    CancellationTokenSource pendingThought;
    bool ThinkingNow=>pendingThought!=null;
    bool ThinkEnabled=>UsingApi?opt.AssistantMode&&opt.AssistantApiThinking:opt.Thinking;
    bool syncingThink;
    internal void ThinkChanged(object sender,RoutedEventArgs e){
        if(syncingThink||((ToggleButton)sender).IsChecked==ThinkEnabled)return;
        if(ThinkingNow){
            // Skip just the optional step. The send/stop button still cancels the whole turn.
            pendingThought.Cancel();
        }else if(!busy&&!exiting&&(!UsingApi||opt.AssistantMode)){
            if(UsingApi)opt.AssistantApiThinking=!opt.AssistantApiThinking;
            else opt.Thinking=!opt.Thinking;
            try{opt.Save();}catch(Exception){ShowNotice("已切换模式，但未能保存，下次启动时请重新选择。");}
        }
        RefreshThinking();
        if(orb!=null)orb.FocusEditor();else Input.Focus();
    }
    void RefreshThinking(){
        void Update(ToggleButton b){
            if(UsingApi&&!opt.AssistantMode){
                b.IsChecked=false;b.IsEnabled=false;b.Content="API";
                b.ToolTip="思考由 API 模型控制。切回本地后恢复原思考开关。";
                return;
            }
            b.IsChecked=ThinkEnabled;
            b.IsEnabled=!busy||ThinkingNow;
            b.Content=ThinkingNow?"跳过":"思考";
            b.ToolTip=ThinkingNow?"跳过当前模型请求的思考，保留开关设置":
                (ThinkEnabled?"已开启思考 · 点击关闭":"开启思考 · 可能增加等待时间")+
                (!UsingApi?"":NativeThinking?"\n将思考选项发送给模型，生效情况取决于接口。":"\n此接口使用提示词要求模型复核答案。");
            System.Windows.Automation.AutomationProperties.SetName(b,ThinkingNow?"跳过本轮思考":"思考模式");
        }
        syncingThink=true;
        try{
            Update(Think);
            if(orb!=null){
                Update(orb.Think);
                if(ThinkingNow)orb.ShortState.Text="思考中";
            }
        }finally{syncingThink=false;}
    }
    // Keep all assistant calls on the same setting, including tool selection and follow-up turns.
    bool declinedThinking;
    bool NativeThinking=>!declinedThinking&&(opt.Api.Model?.Contains("qwen",StringComparison.OrdinalIgnoreCase)==true
        ||Uri.TryCreate(opt.Api.Address,UriKind.Absolute,out var endpoint)&&endpoint.IsLoopback);
    async Task<string> SendApi(List<Line> lines,Action<string> stream,CancellationToken ct,ModelTools tools=null){
        var transport=preview?apiTestTransport:null;
        if(opt.AssistantMode&&NativeThinking){
            try{return await ModelApi.Send(opt.Api,lines,stream,ct,transport,tools,ThinkEnabled);}
            catch(ModelApi.ThinkingUnsupported){
                // Only an explicit parameter rejection can reach here. No tool has run for this request.
                declinedThinking=true;
                ShowNotice("接口不支持原生思考开关。本轮按接口默认方式生成，开启思考时会额外要求复核。");
                RefreshThinking();
            }
        }
        if(ThinkEnabled&&lines.Count>0&&lines[0] is {role:"system",content:string system}){
            lines=new List<Line>(lines);
            lines[0]=new("system",system+"\n请先认真检查任务约束、工具参数与已有证据，复核结论后再回答。保持原输出格式，不输出思考过程。");
        }
        return await ModelApi.Send(opt.Api,lines,stream,ct,transport,tools);
    }
    async Task<string> Reply(List<Line> messages,Action<string> stream,CancellationToken ct,bool image,int limit,
                             bool precise,bool think,TextBlock bubble){
        if(UsingApi)return await SendApi(messages,stream,ct);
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
                FinishWait();stream?.Invoke(text);
            },budget.Token,image,limit,precise,think:true,assistant:opt.AssistantMode);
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
