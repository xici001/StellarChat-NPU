using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Interop;
using WF=System.Windows.Forms;
using B=System.Windows.Media.Brushes;
namespace Aemeath;
internal partial class ChatWindow:Window {
    readonly Options opt=Options.Load();
    readonly Engine engine=new();
    readonly Semantic vectors=new();
    readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromSeconds(10)};
    readonly CancellationTokenSource life=new();
    Journal db;
    Card card;
    long editing,earliest;
    WF.NotifyIcon tray;
    OrbWindow orb;
    System.Drawing.Icon sysIcon;
    ImageSource head;
    CancellationTokenSource sending;
    DateTime last=DateTime.Now;
    bool exiting,preview,busy,selecting,hot,started,unread,firstFocus=true;
    byte[] picture;
    Border oldButton;
    nint hwnd;
    readonly Dictionary<string,string> choices=new();
    static Brush Color(string hex)=>(Brush)new BrushConverter().ConvertFromString(hex);
    static BitmapImage ImageFor(string path,int w=256){
        using var input=File.OpenRead(path);return ImageFor(input,w);
    }
    static BitmapImage ImageFor(Stream input,int w){
        var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=input;img.DecodePixelWidth=w;img.EndInit();img.Freeze();return img;
    }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h,int attr,ref int value,int bytes);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    internal ChatWindow(bool test){
        preview=test;opt.Api??=new();InitializeComponent();
        if(!Engine.Devices.Contains(opt.Backend))opt.Backend="NPU";
        if(!Engine.Available(opt.ModelSize,opt.Backend)){
            if(!File.Exists(Options.FileName))opt.Backend=Engine.Devices.FirstOrDefault(d=>Engine.Sizes.Any(z=>Engine.Available(z,d)))??"NPU";
            opt.ModelSize=Engine.Sizes.FirstOrDefault(z=>Engine.Available(z,opt.Backend))??"4B";
        }
        engine.Select(opt.ModelSize,opt.Backend);
        var wa=SystemParameters.WorkArea;
        Width=Math.Clamp(opt.W,MinWidth,Math.Max(MinWidth,wa.Width));Height=Math.Clamp(opt.H,MinHeight,Math.Max(MinHeight,wa.Height-12));
        Left=opt.X==double.MinValue?Math.Max(wa.Left,wa.Right-Width-34):Math.Clamp(opt.X,wa.Left,Math.Max(wa.Left,wa.Right-Width));
        Top=opt.Y==double.MinValue?Math.Max(wa.Top,wa.Top+(wa.Height-Height)*0.46):Math.Clamp(opt.Y,wa.Top,Math.Max(wa.Top,wa.Bottom-Height));
        FromHour.ItemsSource=ToHour.ItemsSource=Enumerable.Range(0,24).Select(h=>h.ToString("00")+":00").ToList();
        ReplyStyle.ItemsSource=new[]{"自然","简短","细腻"};
        sysIcon=File.Exists(Paths.R(@"assets\app.ico"))?new System.Drawing.Icon(Paths.R(@"assets\app.ico")):
            System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath)??(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        Icon=Imaging.CreateBitmapSourceFromHIcon(sysIcon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            int corner=2;DwmSetWindowAttribute(hwnd,33,ref corner,4);
            if(!test){
                HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
                hot=RegisterHotKey(hwnd,504,0x4003,0x53);
                if(!hot)Eye.ToolTip="点此框选或整屏预览。快捷键已被占用。";
            }
        };
        SetupGlass();SetCard();
        Loaded+=async(_,_)=>{if(!preview)await Start();ToBottom();};
        ContentRendered+=(_,_)=>{if(firstFocus){Input.Focus();firstFocus=false;}ToBottom();};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.M && Keyboard.Modifiers==ModifierKeys.Control && !Confirming){
                e.Handled=true;ToOrb();return;
            }
            if(e.Key==Key.T && Keyboard.Modifiers==ModifierKeys.Control && !Overlay.IsVisible && !Confirming){
                e.Handled=true;SwitchGlass();return;
            }
            if(e.Key!=Key.Escape)return;
            if(CancelMicrophone()){e.Handled=true;return;}
            if(Confirming)CancelDeletion(null,null);else if(Overlay.IsVisible)Dismiss(null,null);else if(GlassBar.IsVisible)ToggleGlass(null,null);else if(picture!=null)DetachClick(null,null);
            else if(busy)sending?.Cancel();else ToTray();e.Handled=true;
        };
        Closing+=(_,e)=>{if(!exiting){e.Cancel=true;ToTray();}};
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized&&orb==null){CancelMicrophone();FoldReading();}};
        Activated+=(_,_)=>{unread=false;SetStatus();};
        if(!test){
            CreateTray();
            Application.Current.SessionEnding+=(_,_)=>ExitApp();
            clock.Tick+=async(_,_)=>await Tick();
        }
    }
    nint Hook(nint h,int msg,nint wp,nint lp,ref bool handled){
        if(msg==0x0312&&wp==505){handled=true;sending?.Cancel();return 0;}
        if(msg==0x0312 && wp==504){handled=true;Dispatcher.BeginInvoke(()=>_=SelectPicture(false));}return 0;
    }
    void SetCard(){
        try{card=Card.Read(Card.Resolve(opt.Selected));}
        catch{opt.Selected=Card.DefaultFile;card=Card.Read(Card.Resolve(opt.Selected));}
        card=opt.Current.Edited??card;
        db=new Journal(vectors,opt.Selected);
        tasks=opt.AssistantMode?new WorkTasks(opt.Selected):null;
        ResetAgent();UpdateWorkMode();
        bool builtIn=opt.Selected=="Aemeath.json";
        var original=OriginalFace(opt.Selected);LoadFaces(original);
        Title=card.Name+" · 星间来信";TitleName.Text=card.Name;
        SubName.Text=builtIn?"A E M E A T H   /   飞行雪绒":"星 间 来 信   /   角色对话";
        builtIn=builtIn&&File.Exists(Paths.R(@"assets\portrait.png"));
        Cover.Source=builtIn?ImageFor(Paths.R(@"assets\portrait.png"),1110):original;
        Cover.Width=builtIn?610:205;Cover.Height=builtIn?605:205;
        Canvas.SetTop(Cover,builtIn?-57:0);Canvas.SetLeft(Cover,builtIn?-145:63);
        Hint.Text=ChatHint;
        Reload();SetStatus();
    }
    async Task Start(){
        if(started)return;started=true;RestoreWorkspace();clock.Start();
        if(UsingApi||!opt.Preload&&!preview){SetStatus();return;}
        try{await engine.Ready(life.Token);SetStatus();}catch(Exception e){if(!exiting){ShowNotice(e.Message);SetStatus();}}
    }
    public async void StartTray(){new WindowInteropHelper(this).EnsureHandle();await Start();}
    void SetTop(){
        Topmost=opt.Top;Pin.SetResourceReference(Button.BackgroundProperty,opt.Top?"SelectedPin":"GlyphFill");Pin.ToolTip=opt.Top?"取消置顶":"窗口置顶";
    }
    void SetStatus(){
        bool lazy=!UsingApi&&!opt.Preload&&!engine.Loaded&&!busy;
        string state=ThinkingNow?"正在思考…":readingScreen?"正在看屏幕…":watchUntil>DateTime.Now?"看屏中 · 点此停止":
            UsingApi?reading!=null?(voiceState.StartsWith("正在朗读")?"API · 朗读中":"API · 合成中"):busy?"API · 正在回复":"API · "+Paths.Clip(opt.Api.Model,18):
            !engine.Loaded?(lazy?"待机 · "+engine.Device:busy||started?"启动 "+engine.Device+"…":"准备中"):
            reading!=null?(voiceState.StartsWith("正在朗读")?"正在朗读":"正在准备语音…"):
            busy?"正在回复…":HasScreenGrant?"在线 · 按需看屏":"在线 · 本地 "+engine.Device;
        if(FullMode)state="完全权限 · "+state;
        State.Text=state;Dot.Fill=Color(readingScreen||watchUntil>DateTime.Now?"#F3658F":engine.Loaded?(opt.LightTheme?"#1FA68A":"#46E3BC"):"#F3AD5A");
        orb?.SetMode(busy,engine.Loaded,unread,watchUntil>DateTime.Now,started);
        if(UsingApi&&orb!=null)orb.ShortState.Text=busy?"API 回复中":"API";
        if(lazy&&orb!=null)orb.ShortState.Text="待机";
        if(reading!=null&&orb!=null&&!readingScreen&&!ThinkingNow)orb.ShortState.Text=voiceState.StartsWith("正在朗读")?"朗读中":"合成中";
        UpdateToolAppearance();
        RefreshThinking();RefreshSpeech();
        MicVisual(micHint);
        if(FullMode&&orb!=null)orb.ShortState.Text="完全权限";
        if(tray!=null)tray.Text=(unread?"有新消息 · ":"")+Paths.Clip(card.Name,18)+" · "+state;
    }
    void ShowNotice(string s){Notice.Text=s;NoticePanel.Visibility=Visibility.Visible;orb?.NoticeLine(s);}
    void ClearNotice(object sender,RoutedEventArgs e){NoticePanel.Visibility=Visibility.Collapsed;orb?.NoticeLine(null);}
    void DragTitle(object sender,MouseButtonEventArgs e){
        if(e.ChangedButton!=MouseButton.Left)return;
        if(watchUntil>DateTime.Now && e.GetPosition(Hero) is var p && p.X<185&&(p.Y>100||(opt.GlassTransparency==100&&p.Y>29))){StopWatch();return;}
        if(e.ClickCount==2)WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        else if(e.ButtonState==MouseButtonState.Pressed)try{DragMove();}catch{}
    }
    void PinClick(object s,RoutedEventArgs e){opt.Top=!opt.Top;SetTop();opt.Save();}
    void OrbClick(object s,RoutedEventArgs e)=>ToOrb();
    void MinClick(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void TrayClick(object s,RoutedEventArgs e)=>ToTray();
    void ExitClick(object s,RoutedEventArgs e)=>ExitApp();
    void SavePos(){
        if(WindowState==WindowState.Normal&&ActualWidth>=MinWidth){
            opt.X=Left;opt.Y=Top;opt.W=ActualWidth;opt.H=ActualHeight;
        }
    }
    void CreateTray(){
        tray=new WF.NotifyIcon{Icon=sysIcon,Text="星间来信",Visible=true};
        tray.MouseClick+=(_,e)=>{if(e.Button==WF.MouseButtons.Left)Dispatcher.BeginInvoke(RestoreWindow);};
        tray.BalloonTipClicked+=(_,_)=>Dispatcher.BeginInvoke(RestoreWindow);
        var menu=new WF.ContextMenuStrip();
        void Item(string title,Action f)=>menu.Items.Add(title,null,(_,_)=>Dispatcher.BeginInvoke(f));
        Item("打开聊天",RestoreWindow);Item("切换到悬浮球",ToOrb);Item("切换语音回复",()=>VoiceClick(null,null));
        Item("分享画面…",()=>_=SelectPicture(false));Item("停止定时看屏陪伴",StopWatch);
        disableLookItem=menu.Items.Add("关闭按需看屏",null,(_,_)=>Dispatcher.BeginInvoke(DisableScreenTool));
        disableLookItem.Enabled=opt.OfferScreenTool;
        Item("切换模式与工作台",OpenWork);
        Item("记忆与设置",()=>{RestoreWindow();SettingsClick(null,null);});
        menu.Items.Add(new WF.ToolStripSeparator());Item("退出并释放模型",ExitApp);tray.ContextMenuStrip=menu;
    }
    internal void RestoreWindow(){
        if(exiting||selecting||requestingDisplay)return;
        CloseOrb();
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();Topmost=true;SetTop();if(Confirming)KeepMessages.Focus();else if(!Overlay.IsVisible)Input.Focus();unread=false;SetStatus();ToBottom();
    }
    void ToTray(){
        if(requestingDisplay)return;
        CancelMicrophone();
        FoldReading();
        if(toolTurn)sending?.Cancel();
        SavePos();CloseOrb();opt.Save();
        Hide();
    }
    internal void SwitchToOrb()=>ToOrb();
    void Notify(){
        if(IsActive&&IsVisible&&WindowState!=WindowState.Minimized)return;
        if(orb is { IsVisible:true, Expanded:true }){unread=!orb.IsActive;SetStatus();return;}
        unread=true;SetStatus();
        if(!opt.Quiet(DateTime.Now.Hour))tray?.ShowBalloonTip(4000,card.Name,"你有一条新消息",WF.ToolTipIcon.None);
    }
    void ExitApp(){
        if(exiting)return;
        exiting=true;
        // Once restore is disabled, a failed cleanup must not leave the instance lock held.
        static void Cleanup(string name,Action release){
            try{release();}
            catch(Exception error){Paths.Log($"退出清理失败 · {name} · {error}");}
        }
        try{
            Cleanup("定时器",()=>{clock.Stop();saveSkin.Stop();});
            Cleanup("连接测试",CancelProbe);
            Cleanup("麦克风",()=>CancelMicrophone());
            Cleanup("后台任务",()=>life.Cancel());
            Cleanup("当前请求",()=>sending?.Cancel());
            picture=null;
            Cleanup("助手工具",ResetAgent);
            if(hot)Cleanup("快捷键",()=>UnregisterHotKey(hwnd,504));
            Cleanup("窗口位置",SavePos);
            Cleanup("设置",()=>opt.Save());
            Cleanup("托盘",()=>{tray?.Dispose();tray=null;});
            Cleanup("悬浮球",CloseOrb);
            Cleanup("语音",()=>speech.Dispose());
            Cleanup("模型",()=>engine.Dispose());
            Cleanup("语义检索",()=>vectors.Dispose());
            Cleanup("图标",()=>sysIcon?.Dispose());
        }finally{
            Application.Current.Shutdown();
        }
    }
}
