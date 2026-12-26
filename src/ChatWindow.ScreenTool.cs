using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using WF=System.Windows.Forms;

namespace Aemeath;
internal partial class ChatWindow {
    sealed class LookUnavailable(string message):Exception(message);
    DisplayScope? permittedDisplay;
    bool requestingDisplay,readingScreen,toolTurn,lastTurnUsedTool;
    int screenVersion;
    DateTime lastLook;
    WF.ToolStripItem disableLookItem;
    // Synthetic data providers are reachable only from the isolated diagnostic launch.
    Func<ScreenDecision> testDecision;
    Func<byte[]> testFrame;
    bool ScreenEnabled=>!UsingApi&&opt.OfferScreenTool&&(!preview||(testDecision!=null&&testFrame!=null));
    Window ChatSurface=>orb==null?this:orb;
    static DisplayScope CurrentScope(Window window)=>DisplayScope.At(new WindowInteropHelper(window).Handle);
    bool StillVisible(Window window)=>window==ChatSurface&&window.IsVisible&&window.WindowState!=WindowState.Minimized&&
        (orb==null||orb.Expanded)&&!exiting&&!selecting&&!Confirming&&!Overlay.IsVisible;
    internal bool HasScreenGrant=>permittedDisplay.HasValue;
    internal string ScreenHint{
        get{
            if(UsingApi)return "API 模式不自动看屏。";
            string summary=readingScreen?"正在本地看屏 · 点击停止":
                permittedDisplay is DisplayScope display?"已允许按需看屏 · "+display.Label+" · 点击关闭":
                opt.OfferScreenTool?(FullMode?"按需看屏 · 完全权限免确认 · 点击关闭":"按需看屏 · 首次使用会询问 · 点击预先授权"):"自动看屏已关闭 · 点击开启";
            return lastLook==default?summary:summary+"\n上次读取于 "+lastLook.ToString("HH:mm:ss");
        }
    }
    void UpdateToolAppearance(){
        if(AutoEye==null)return;
        AutoEye.ToolTip=ScreenHint;
        AutoEye.Foreground=readingScreen?Color("#FF799E"):HasScreenGrant?Skin("Accent"):Skin("Ink");
        ToolLight.Visibility=readingScreen||HasScreenGrant?Visibility.Visible:Visibility.Collapsed;
        ToolLight.Fill=readingScreen?Color("#FF6889"):Color("#37D6AD");
        if(disableLookItem!=null)disableLookItem.Enabled=!UsingApi&&(opt.OfferScreenTool||HasScreenGrant||readingScreen);
        ScreenPolicy.Text=HasScreenGrant?"已允许本次运行按需查看"+permittedDisplay.Value.Label+"。换角色或退出后需重新授权。":
            opt.OfferScreenTool&&FullMode?"完全权限下，本地模型可以在收到消息后直接查看一帧当前屏幕。可随时关闭。":
            opt.OfferScreenTool?"发消息时由本地模型判断是否需要画面，首次读取前会询问。每条消息最多一帧，不在空闲时调用。":"自动看屏已关闭。仍可手动分享画面。";
        if(UsingApi||Provider.SelectedIndex==1)ScreenPolicy.Text="API 模式不自动取图。开启发图后可在助手模式点名查看窗口，发给远程服务前会询问。";
        AutoAccess.Content=HasScreenGrant||FullMode&&opt.OfferScreenTool?"停止授权":"允许按需看屏";
        DisableAuto.Visibility=opt.OfferScreenTool&&!HasScreenGrant&&!FullMode?Visibility.Visible:Visibility.Collapsed;
        orb?.RenderScreenStatus(HasScreenGrant,readingScreen,ScreenHint);
    }
    void ReleaseTool(bool disable){
        screenVersion++;
        if(toolTurn||readingScreen)sending?.Cancel();
        permittedDisplay=null;lastTurnUsedTool=false;
        if(disable){opt.OfferScreenTool=false;SaveStyle();}
        readingScreen=false;
        SetStatus();
    }
    void DisableAutoClick(object s,RoutedEventArgs e)=>DisableScreenTool();
    void DisableScreenTool(){
        ReleaseTool(true);
        ShowNotice("自动看屏已关闭。点眼睛图标可以重新授权。");
    }
    void AccessClick(object s,RoutedEventArgs e)=>ToggleScreenAccess();
    internal void ToggleScreenAccess(){
        if(UsingApi){ShowNotice("API 模式不自动看屏。");return;}
        if(HasScreenGrant||readingScreen||FullMode&&opt.OfferScreenTool){DisableScreenTool();return;}
        if(FullMode){opt.OfferScreenTool=true;SaveStyle();SetStatus();return;}
        if(busy||selecting||requestingDisplay||exiting||Confirming)return;
        var surface=ChatSurface;
        if(!surface.IsVisible)return;
        var scope=CurrentScope(surface);
        var answer=DecideAccess(surface,scope,false);
        if(answer==ScreenDecision.Session)ShowNotice("已允许按需查看"+scope.Label+"，只在收到你的消息后使用。");
    }
    ScreenDecision DecideAccess(Window surface,DisplayScope scope,bool forCall){
        if(requestingDisplay||exiting)return ScreenDecision.Cancel;
        if(forCall&&FullMode&&opt.OfferScreenTool)return ScreenDecision.Once;
        requestingDisplay=true;
        ScreenDecision choice=ScreenDecision.Cancel;
        try{
            if(preview)choice=testDecision?.Invoke()??ScreenDecision.Cancel;
            else{
                var dialog=new ScreenAccessDialog(this,surface,card.Name,scope,forCall);
                dialog.ShowDialog();choice=dialog.Decision;
            }
        }finally{requestingDisplay=false;}
        if(exiting||surface!=ChatSurface||!surface.IsVisible||scope!=CurrentScope(surface))return ScreenDecision.Cancel;
        if(choice==ScreenDecision.Off){
            opt.OfferScreenTool=false;permittedDisplay=null;screenVersion++;SaveStyle();
        }else if(choice==ScreenDecision.Session){
            opt.OfferScreenTool=true;permittedDisplay=scope;SaveStyle();
        }
        SetStatus();
        if(!Overlay.IsVisible){if(orb!=null)orb.FocusEditor();else Input.Focus();}
        return choice;
    }
    // A scheduled message, a tray timer and the vision reply never get a tool definition.
    async Task<byte[]> ReadForQuestion(string text,TextBlock status,CancellationToken ct){
        var surface=ChatSurface;
        if(!StillVisible(surface))return null;
        int version=screenVersion;
        var original=CurrentScope(surface);
        bool followup=lastTurnUsedTool&&DateTime.Now-lastLook<TimeSpan.FromMinutes(3);
        if(!await engine.WantsScreen(text,ct,followup))return null;
        ct.ThrowIfCancellationRequested();
        if(version!=screenVersion||!ScreenEnabled||!StillVisible(surface)||original!=CurrentScope(surface))
            throw new LookUnavailable("窗口状态已变化，本轮没有读取屏幕。请重新发送。");
        toolTurn=true;
        if(permittedDisplay!=original){
            permittedDisplay=null;
            if(!FullMode)status.Text="等待看屏授权…";
            var choice=DecideAccess(surface,original,true);
            if(choice is not (ScreenDecision.Session or ScreenDecision.Once))
                throw new LookUnavailable(choice==ScreenDecision.Off?"已关闭自动看屏，未读取画面。":"已取消，未读取画面。你也可以手动框选后发送。");
        }
        void Validate(){
            ct.ThrowIfCancellationRequested();
            if(!ScreenEnabled||version!=screenVersion||!StillVisible(surface)||CurrentScope(surface)!=original||
                (!preview&&Grab.GetForegroundWindow()==0))
                throw new LookUnavailable("授权或屏幕已变化，本轮已停止。");
        }
        Validate();
        status.Text="正在看屏幕…";readingScreen=true;SetStatus();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(180,ct);
        Validate();
        byte[] frame;
        // Keep keyboard focus on the chat while its surface is out of the frame.
        var previous=surface.Opacity;
        try{
            surface.Opacity=0;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Task.Delay(65,ct);DwmFlush();
            Validate();
            frame=preview?testFrame?.Invoke():Grab.Read(original.Bounds);
        }catch(Exception ex) when(!preview&&ex is not OperationCanceledException && ex is not LookUnavailable){
            throw new LookUnavailable("未能读取显示器。请试试窗口模式，或手动框选。");
        }finally{surface.Opacity=previous;}
        Validate();
        if(frame==null||frame.Length==0)throw new LookUnavailable("没有取到可用画面。");
        lastLook=DateTime.Now;
        status.Text="正在识别画面…";SetStatus();
        Paths.Log("look_at_screen · 已读取一帧");
        return frame;
    }
}
