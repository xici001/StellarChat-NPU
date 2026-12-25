using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace Aemeath;
internal partial class ChatWindow {
    // Local verification only; the caller uses a separate profile directory and synthetic images.
    internal async Task VerifyClient(){
        string file=Paths.D("ui-test.txt");
        File.WriteAllText(file,DateTime.Now+"\n");
        void Assert(bool pass,string s){
            if(!pass)throw new Exception(s);
            File.AppendAllText(file,DateTime.Now.ToString("T")+" OK "+s+"\n");
        }
        void Shot(string path){
            var view=(Grid)Content;view.UpdateLayout();
            var r=new RenderTargetBitmap((int)view.ActualWidth*2,(int)view.ActualHeight*2,192,192,PixelFormats.Pbgra32);
            r.Render(view);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(r));
            using var image=File.Create(Paths.D(path+".png"));png.Save(image);
        }
        try{
            opt.Reach=false;db.Wipe();Reload();Width=456;Height=692;
            CreateTray();Assert(tray.Visible,"tray icon created");
            ShowInTaskbar=false;ShowActivated=false;Left=-18000;Top=-18000;
            new WindowInteropHelper(this).EnsureHandle();
            await Start();clock.Stop();Assert(engine.Loaded,"NPU ready "+engine.Pid);
            Show();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert(State.Text.Contains("在线")&&ActualWidth>300,"window loaded");
            Shot("welcome");
            SettingsClick(null,null);Assert(Overlay.IsVisible,"settings");
            Nick.Text="小舟";ApplyClick(null,null);
            MemoryClick(null,null);NewNote.Text="我有一只猫叫芝麻，平时喜欢躲在窗帘后面。";
            NoteClick(null,null);Assert(db.Notes().Any(m=>m.Text.Contains("芝麻")),"memory editor");
            Dismiss(null,null);
            await Talk("爱弥斯，我家的小猫叫什么，还记得它喜欢躲在哪里吗？",null,false);
            var turn=db.Recent(1).Single();
            File.AppendAllText(file,turn.Reply+"\n");
            Assert(turn.Reply.Contains("芝麻")&&turn.Reply.Contains("窗帘"),"real response from SQLite note");
            ToOrb();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert(orb!=null&&orb.IsVisible&&orb.Expanded&&!IsVisible,"mini chat only");
            orb.Draft.SetCurrentValue(TextBox.TextProperty,"刚改完六遍方案，他们又要回第一版。先别给我建议，我想抱抱。");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            InvokeTest(orb.Submit);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert(busy&&orb.Submit.Content.ToString()=="停止"&&orb.Draft.Text==""&&!IsVisible,"send in orb without opening main window");
            var timeout=DateTime.UtcNow.AddSeconds(60);bool sawPartial=false;
            TextBlock Latest()=>((Border)orb.Stream.Children[orb.Stream.Children.Count-1]).Child as TextBlock;
            while(busy&&DateTime.UtcNow<timeout){
                await Task.Delay(24);
                if(busy && Latest().Text!="" && Latest().Text!="···")sawPartial=true;
                if(IsVisible)throw new Exception("full window was opened by orb chat");
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert(sawPartial&&db.Recent().Count==2&&Latest().Text==db.Recent(1).Single().Reply&&orb.Expanded&&!IsVisible,"streamed real NPU reply visible and saved in mini chat");
            DrawTestWindow("orb-response",1,orb.Root);
            GlassLevel.Value=44;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            DrawTestWindow("orb-glass-response",1,orb.Root);
            GlassLevel.Value=100;
            RestoreWindow();
            Assert(db.Recent().Count==2,"second chat turn");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Shot("conversation");
            opt.Reach=true;opt.QuietFrom=opt.QuietTo=0;
            last=DateTime.Now.AddMinutes(-91);opt.LastHello=DateTime.MinValue;opt.Snooze=DateTime.MinValue;
            await Tick();
            Assert(db.Recent().Count==3&&db.Recent(1).Single().User=="","timer initiated a message after simulated idle");
            last=DateTime.Now.AddHours(-4);opt.LastHello=DateTime.MinValue;
            await Tick();Assert(db.Recent().Count==3,"no repeat when unanswered");
            await Talk("请读一下图里的天文社，告诉我开始时间和教室号。",Test.Sample(),false);
            var vision=db.Recent(1).Single();File.AppendAllText(file,vision.Reply+"\n");
            Assert(vision.Image&&vision.Reply.Contains("406")&&vision.Reply.Contains("18"),"image response");
            SettingsClick(null,null);Shot("settings");Dismiss(null,null);
            opt.OrbX=SystemParameters.WorkArea.Right-82;opt.OrbY=SystemParameters.WorkArea.Bottom-82;
            ToOrb();Assert(orb!=null&&orb.IsVisible&&!IsVisible,"floating avatar");
            ToTray();Assert(!IsVisible&&orb==null,"hidden");
            db=new Journal(vectors,opt.Selected);Assert(db.Recent().Count==4,"reopen history");
            var backup=Paths.D("backup-"+DateTime.Now.Ticks+".sqlite3");
            db.Backup(backup);Assert(File.Exists(backup)&&new FileInfo(backup).Length>4000,"database backup");
            var pid=engine.Pid;engine.Stop();
            await Task.Delay(500);
            bool alive=false;try{alive=!Process.GetProcessById(pid).HasExited;}catch(ArgumentException){}
            Assert(!alive,"private FLM process ended");
            File.AppendAllText(file,"PASS\n");
        }catch(Exception ex){File.AppendAllText(file,ex.ToString());}
        finally{ExitApp();}
    }
}
