using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Aemeath;
internal partial class ChatWindow {
    // Separate synthetic profile. No desktop frames and no model reasoning are recorded.
    internal async Task VerifyThinking(){
        var path=Paths.D("thinking-test.txt");
        void Log(string s)=>File.AppendAllText(path,DateTime.Now.ToString("HH:mm:ss")+" "+s+"\n");
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Log("OK  "+label);}
        async Task Refresh(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        async Task WaitUntil(Func<bool> f,int seconds=130){
            var sw=Stopwatch.StartNew();
            while(!f()&&sw.Elapsed.TotalSeconds<seconds)await Task.Delay(35);
            if(!f())throw new TimeoutException("state change");
            await Refresh();
        }
        static void Toggle(ToggleButton b){
            var peer=new ToggleButtonAutomationPeer(b);
            ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
        }
        try{
            if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="thinking-check")throw new InvalidOperationException();
            File.WriteAllText(path,"");
            opt.Thinking=false;opt.Reach=opt.OfferScreenTool=false;db.Wipe();Reload();
            ShowInTaskbar=false;ShowActivated=false;Left=-16000;Top=-16000;
            Width=380;Height=540;GlassLevel.Value=100;
            new WindowInteropHelper(this).EnsureHandle();Show();await Refresh();
            Check(!new Options().Thinking && Think.IsChecked==false,"fast default");
            Check(Engine.VisibleAnswer("<th")==""&&Engine.VisibleAnswer("<think>hidden</thi")==""&&
                Engine.VisibleAnswer("<think>hidden</think>\nreply")=="reply","split reasoning tags suppressed");
            Check(SettingsBtn.ActualWidth>=28&&Think.ActualWidth>=54&&Send.ActualWidth>44,"toolbar fits minimum width");
            Toggle(Think);await Refresh();
            Check(opt.Thinking&&Think.IsChecked==true&&Options.Load().Thinking,"main switch persists");
            DrawTestWindow("think-small",1);
            Width=460;Height=670;GlassLevel.Value=42;await Refresh();
            DrawTestWindow("think-glass",1);
            ToOrb();await Refresh();
            Check(orb.Think.IsChecked==true&&orb.Think.ActualWidth==48&&orb.Think.Template!=null,"mini chat mirrors main switch");
            Toggle(orb.Think);await Refresh();
            Check(Think.IsChecked==false&&!opt.Thinking&&!Options.Load().Thinking,"orb switch persists");
            await Start();clock.Stop();Check(engine.Loaded,"NPU ready "+engine.Pid);
            using var clientProcess=Process.GetCurrentProcess();
            using var serverProcess=Process.GetProcessById(engine.Pid);
            double Cpu(){clientProcess.Refresh();serverProcess.Refresh();return (clientProcess.TotalProcessorTime+serverProcess.TotalProcessorTime).TotalSeconds;}
            const string q="现在是晚上七点，再过四十五分钟是几点？用 24 小时制的数字告诉我。";
            async Task Measure(bool think){
                string label=think?"think":"fast";
                db.Wipe();Reload();await Refresh();
                orb.Draft.SetCurrentValue(TextBox.TextProperty,q);await Refresh();
                double before=Cpu();var sw=Stopwatch.StartNew();
                InvokeTest(orb.Submit);await WaitUntil(()=>busy,3);
                if(think){
                    await WaitUntil(()=>ThinkingNow&&engine.ReceivedReasoning,12);
                    Check(orb.ShortState.Text=="思考中"&&orb.Think.Content.ToString()=="跳过"&&db.MessageCount()==0,"native reasoning stream, no intermediate memory writes");
                    await Task.Delay(1100);DrawTestWindow("think-orb-active",1,orb.Root);
                }
                await WaitUntil(()=>!busy);
                var time=sw.Elapsed.TotalSeconds;var cpu=(Cpu()-before)*100/time/Environment.ProcessorCount;
                var record=db.Recent(1).Single();
                var visible=((TextBlock)orb.Stream.Children.OfType<Border>().Last().Tag).Text;
                Log($"{label} · seconds {time:F2} · CPU {cpu:F2}% · first visible {engine.First:F2}s · reasoning {engine.ReceivedReasoning} · continued {engine.ContinuedAnswer} · answer {record.Reply}");
                Check(!record.Reply.Contains("<think>")&&record.Reply==visible&&db.MessageCount()==2&&record.User==q&&record.Reply.Length>0,"single final response and matching saved turn");
                Check(think==engine.ReceivedReasoning,"expected reasoning mode");
                Check(Regex.IsMatch(record.Reply,@"(?<!\d)19\s*[:：]\s*45(?!\d)"),"correct clock calculation in "+label+" mode");
                if(think)DrawTestWindow("think-orb-complete",1,orb.Root);
            }
            await Measure(false);
            Toggle(orb.Think);await Refresh();
            await Measure(true);
            RestoreWindow();await Refresh();DrawTestWindow("think-main",1);
            var request=Talk("帮我认真想一下，周末可以一起做些什么？",null,false);
            await WaitUntil(()=>ThinkingNow&&engine.ReceivedReasoning,10);
            Toggle(Think);await request;await Refresh();
            Check(!busy&&!ThinkingNow&&opt.Thinking&&Think.IsChecked==true&&!engine.ReceivedReasoning&&db.MessageCount()==4,"skip once, single quick reply and mode retained");
            ToOrb();await Refresh();
            const string draft="等一下，我想再改改这个问题。";
            request=Talk(draft,null,false);
            await WaitUntil(()=>ThinkingNow&&engine.ReceivedReasoning,10);
            InvokeTest(orb.Submit);await request;await Refresh();
            Check(db.MessageCount()==4&&!busy&&!ThinkingNow&&orb.Draft.Text==draft,"stop restores draft and never commits");
            orb.Draft.SetCurrentValue(TextBox.TextProperty,"");
            await Talk("现在发来一条你想发的消息。",null,true);
            Check(!engine.ReceivedReasoning&&opt.Thinking&&db.MessageCount()==5,"proactive remains fast");
            int grants=0,reads=0;
            opt.OfferScreenTool=true;
            testDecision=()=>{grants++;return ScreenDecision.Once;};
            testFrame=()=>{reads++;return Test.Sample();};
            request=Talk("帮我看看屏幕上的课表，天文社在几号教室？",null,false);
            await WaitUntil(()=>ThinkingNow&&engine.ReceivedReasoning,18);
            Toggle(orb.Think);await request;await Refresh();
            var lastTurn=db.Recent(1).Single();
            Check(grants==1&&reads==1&&lastTurn.Image&&db.MessageCount()==7&&lastTurn.Reply.Length>0&&opt.Thinking,"one look and one reply after skipping visual reasoning");
            Log("PASS");
        }catch(Exception e){Log(e.ToString());}
        finally{ExitApp();}
    }
}
