using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
namespace Aemeath;
internal partial class ChatWindow {
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetStyle(nint handle,int index);
    [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern nint SendCheck(nint h,int msg,nint wp,nint lp);
    static void InvokeTest(Button b){
        var peer=new ButtonAutomationPeer(b);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
    }
    static void SaveTestImage(BitmapSource r,string path){
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(r));
        using var image=File.Create(Paths.D(path+".png"));png.Save(image);
    }
    // Render a synthetic backdrop behind the WPF control tree. No desktop capture.
    RenderTargetBitmap DrawTestWindow(string label,int background=0,FrameworkElement view=null){
        view??=GlassRoot;
        view.UpdateLayout();
        int w=(int)(view.ActualWidth+view.Margin.Left+view.Margin.Right),h=(int)(view.ActualHeight+view.Margin.Top+view.Margin.Bottom);
        var r=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);
        if(background>0){
            var back=new DrawingVisual();
            using(var g=back.RenderOpen()){
                GradientStop G(string hex,double pos)=>new(((SolidColorBrush)Color(hex)).Color,pos);
                var fill=new LinearGradientBrush(new GradientStopCollection{
                    G("#0D1221",0),G("#172443",.4),G("#432F56",.68),G("#202944",1)},new Point(.03,.01),new Point(.95,.86));
                g.DrawRectangle(background==2?Brushes.White:fill,null,new Rect(0,0,w,h));
                if(background==1){
                    var rng=new Random(42);
                    for(int i=0;i<210;i++){
                        var p=new Point(rng.NextDouble()*w,rng.NextDouble()*h);double radius=rng.NextDouble()*.9;
                        g.DrawEllipse(Color(i%4==0?"#85EBE7FA":"#52CCDDFF"),null,p,radius,radius);
                    }
                    for(int i=0;i<62;i++){
                        var guide=new StreamGeometry();
                        using(var s=guide.Open()){
                            s.BeginFigure(new Point(-10,h*.65+i*1.3),false,false);
                            s.BezierTo(new Point(w*.38,h*.90-i*.7),new Point(w*.68,h*.88-i*1.8),new Point(w+10,h*.42+i*1.6),true,true);
                        }
                        g.DrawGeometry(null,new Pen(Color(i%3==0?"#44EEA5D7":"#3385C2FF"),.8),guide);
                    }
                }
            }
            r.Render(back);
        }
        r.Render(view);SaveTestImage(r,label);return r;
    }
    static int ReadAlpha(RenderTargetBitmap frame,int x,int y){
        byte[] pixel=new byte[4];frame.CopyPixels(new Int32Rect(x*2,y*2,1,1),pixel,4,0);return pixel[3];
    }
    internal async Task VerifyGlass(){
        string file=Paths.D("glass-test.txt");File.WriteAllText(file,DateTime.Now+"\n");
        void Log(string s)=>File.AppendAllText(file,s+"\n");
        void Assert(bool ok,string label){if(!ok)throw new Exception(label);Log("OK  "+label);}
        async Task Refresh(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        try{
            if(!preview || Paths.Data==Paths.Root)throw new InvalidOperationException("test profile required");
            opt.Reach=false;opt.LightTheme=false;opt.Top=false;db.Wipe();Reload();
            Width=456;Height=690;ShowInTaskbar=false;ShowActivated=false;Left=-16000;Top=-16000;
            ApplyTheme();GlassLevel.Value=100;
            Show();await Refresh();
            var source=HwndSource.FromHwnd(hwnd);var hwndTarget=source.CompositionTarget;
            Log("HWND target background "+hwndTarget.BackgroundColor+" ex-style "+GetStyle(hwnd,-20).ToString("X8"));
            Assert((GetStyle(hwnd,-20)&0x80000)!=0 && hwndTarget.BackgroundColor.A==0 && AllowsTransparency,"layered HWND, transparent composition target");
            var point=GlassRoot.PointToScreen(new Point(2,290));
            nint xy=(int)point.X&65535|((int)point.Y<<16);
            var side=SendCheck(hwnd,0x84,0,xy);
            Assert(side==10,"resize border hit test");
            Bubble("今天终于有空打两局了，你来选地图？",true,DateTime.Now);
            Bubble("那就海边那张！上次光顾着看日落，差点忘了你还在桥那头等我。",false,DateTime.Now);
            await Refresh();
            var full=DrawTestWindow("alpha");
            int alpha=ReadAlpha(full,219,468);
            Assert(alpha==0&&ReadAlpha(full,217,592)<=2&&HeroRow.ActualHeight==60,"100% transparent center, invisible composer and slim header");
            DrawTestWindow("clear-dark",1);DrawTestWindow("clear-white",2);
            InvokeTest(GlassButton);await Refresh();Assert(GlassBar.IsVisible,"appearance controls opened");
            GlassLevel.Value=44;await Refresh();
            DrawTestWindow("adjust",1);
            ToggleGlass(null,null);await Refresh();
            int glass=ReadAlpha(DrawTestWindow("glass-alpha"),212,513);
            Log("44% transparency -> sampled alpha "+glass);
            Assert(Math.Abs(glass-143)<=2&&HeroRow.ActualHeight==158,"glass alpha and expanded header");
            DrawTestWindow("glass",1);
            GlassLevel.Value=0;await Refresh();
            Assert(ReadAlpha(DrawTestWindow("opaque"),212,513)==255,"opaque option");
            ThemeClick(null,null);await Refresh();DrawTestWindow("light",2);
            Assert(((SolidColorBrush)Skin("Ink")).Color.R<90,"light theme");
            ThemeClick(null,null);GlassLevel.Value=56;FullGlass(null,null);await Refresh();
            opt.Save();var saved=Options.Load();
            Assert(saved.GlassTransparency==100&&saved.LastGlass==56,"preferences round-trip");
            Width=380;Height=500;ToggleGlass(null,null);await Refresh();
            DrawTestWindow("small",1);
            Assert(GlassLevel.ActualWidth>=150&&GlassButton.ActualWidth>=30&&SettingsBtn.ActualWidth>=25,"compact layout");
            ToggleGlass(null,null);Width=456;Height=690;await Refresh();
            InvokeTest(OrbButton);await Refresh();
            Assert(orb!=null&&orb.IsVisible&&orb.Topmost&&orb.Expanded&&orb.Draft.IsVisible&&orb.Outputs.IsVisible&&!IsVisible,"floating mini chat with editor and output");
            DrawTestWindow("orb-chat",1,orb.Root);
            Input.Text="还没发送的草稿";await Refresh();
            Assert(orb.Draft.Text==Input.Text&&orb.Draft.Text.Length>0,"editing shared with main window");
            orb.Draft.SetCurrentValue(TextBox.TextProperty,"小窗里写下的新草稿");await Refresh();
            Assert(Input.Text=="小窗里写下的新草稿","draft sync back from orb");
            InvokeTest(orb.FoldButton);await Refresh();
            Assert(orb.ActualWidth==62&&!orb.Expanded&&!IsVisible,"fold into avatar only");
            DrawTestWindow("orb",0,(FrameworkElement)orb.Content);
            orb.SetExpanded(true);SwitchGlass();await Refresh();
            Assert(orb.Expanded&&orb.Draft.Text==Input.Text&&!IsVisible&&orb.Tint.Opacity>0,"open mini chat without full window, keep draft and glass");
            Input.Clear();await Refresh();DrawTestWindow("orb-glass",1,orb.Root);
            SwitchGlass();await Refresh();
            InvokeTest(orb.OpenButton);await Refresh();Assert(IsVisible&&orb==null&&GlassLevel.Value==100,"return from orb retains transparency");

            var other=new Journal(vectors,"test-other.json");other.Wipe();
            other.Commit("我家有只狗叫糯米。","我记住了。",false,true,"轻松");
            db.Edit("手记：我喜欢喝热茶。");
            var first=db.Commit("请记住小猫叫芝麻。","芝麻睡着了。",false,true,"开心");
            var second=db.Commit("今天有点累，先让我歇会。","嗯，靠过来吧。",false,true,"担心");
            var proactive=db.Commit("","早点休息哦。",false,true,"放轻声音");
            db.Commit("帮我看看这个活动。","七点开始。",true,true,"轻松");
            Reload();await Refresh();
            var recentRow=History.Children.OfType<Grid>().Last();
            var lastMenu=recentRow.Children.OfType<Border>().Last().ContextMenu;
            var deleteItem=lastMenu.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()=="删除这条消息");
            deleteItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(Confirming&&pendingDelete.Length==1&&pendingDelete[0]==new MessageKey(db.Recent(1).Single().Id,false),"context menu targets exactly one reply");
            CancelDeletion(null,null);
            MemoryClick(null,null);await Refresh();DrawTestWindow("notes");
            ManageHistory(null,null);await Refresh();
            Assert(db.MessageCount()==7&&pageChecks.Count==7&&InManager,"history shows individual messages including images and proactive chats");
            pageChecks[new MessageKey(first,true)].IsChecked=true;
            pageChecks[new MessageKey(second,false)].IsChecked=true;
            await Refresh();DrawTestWindow("history");
            InvokeTest(DeleteSelection);await Refresh();DrawTestWindow("confirm");
            Assert(Confirming&&ConfirmTitle.Text.Contains("2"),"explicit count and confirmation");
            InvokeTest(KeepMessages);await Refresh();
            Assert(!Confirming&&db.MessageCount()==7&&marked.Count==2,"cancel leaves database unchanged");
            InvokeTest(DeleteSelection);await Refresh();InvokeTest(ConfirmRemoval);await Refresh();
            Assert(db.MessageCount()==5&&db.MessageCount("芝麻")==1&&db.MessageCount("靠过来")==0,"only selected sides removed");
            Assert(db.Notes().All(n=>!n.Text.Contains("芝麻"))&&db.Notes().Any(n=>n.Text.Contains("有点累")),"deleted source removed from vector memory, surviving source retained");
            Assert(!db.Recall("芝麻",new()).Contains("芝麻")&&!db.Recent(16,true).Any(t=>t.Id==first),"deleted source cannot be recalled via orphan reply");
            Assert(db.Recent().Single(t=>t.Id==second).User.Length>0&&db.Recent().Single(t=>t.Id==second).Reply=="","no unintended loss of paired user message");
            FilterLogs.Text="早点";Assert(pageChecks.Count==1&&DeleteHistory.Visibility!=Visibility.Visible,"filtered list disables global clear");
            SelectPageClick(null,null);DeleteSelectedClick(null,null);PerformDeletion(null,null);
            Assert(!db.Recent().Any(t=>t.Id==proactive),"single proactive row removed");
            FilterLogs.Clear();
            for(int i=0;i<15;i++)db.Commit("第"+i+"轮","好",false,false,"开心");
            RenderMessagePage();SelectPageClick(null,null);PageForward(null,null);
            Assert(pageIndex==1&&marked.Count==24&&pageChecks.Count==10,"selection survives page changes");
            FilterLogs.Text="第";Assert(marked.Count==0&&pageChecks.Count==15,"new filter clears out-of-view selections");
            FilterLogs.Clear();
            var charData=File.ReadAllText(Card.Resolve(opt.Selected));var prefs=opt.Custom;
            ClearAllClick(null,null);Assert(Confirming&&pendingClear,"clear all needs confirmation");
            PerformDeletion(null,null);await Refresh();db=new Journal(vectors,opt.Selected);
            Assert(db.MessageCount()==0&&db.Recent().Count==0&&db.Notes().Single().Text.Contains("热茶"),"clear all survives reopen, manual note retained");
            Assert(File.ReadAllText(Card.Resolve(opt.Selected))==charData&&prefs==opt.Custom&&other.MessageCount()==2&&other.Notes().Count==1,"persona, preferences and other profiles intact");
            Assert(!InManager&&!Confirming&&!Overlay.IsVisible&&Main.IsEnabled,"conversation usable after clearing");
            Log("PASS");
        }catch(Exception e){Log(e.ToString());}
        finally{ExitApp();}
    }
}
