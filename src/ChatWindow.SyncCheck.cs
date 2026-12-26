using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
namespace Aemeath;

internal partial class ChatWindow {
    internal async Task VerifySync(){
        if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="sync-check")throw new InvalidOperationException();
        string file=Paths.D("sync-test.txt");File.WriteAllText(file,"");
        var watch=Stopwatch.StartNew();
        void Log(string s)=>File.AppendAllText(file,watch.ElapsedMilliseconds+" "+s+"\n");
        void Check(bool ok,string name){if(!ok)throw new Exception(name);Log("OK "+name);}
        async Task Wait(Func<bool> test,int ms=50000){
            long start=watch.ElapsedMilliseconds;
            while(!test()){if(watch.ElapsedMilliseconds-start>ms)throw new TimeoutException();await Task.Delay(25);}
        }
        try{
            opt.Reach=false;opt.Thinking=false;opt.OfferScreenTool=false;
            firstFocus=false;ShowActivated=false;ShowInTaskbar=false;Left=-16000;Top=-16000;
            new WindowInteropHelper(this).EnsureHandle();Show();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            speech.TestingSilent=true;
            if(Environment.GetCommandLineArgs().Contains("--exit-check")){
                ToTray();
                Check(!IsVisible,"close to tray");
                RestoreWindow();
                Check(IsVisible,"restore from tray");
                using var fault=life.Token.Register(()=>throw new FileNotFoundException("exit-check-simulated"));
                using var request=new CancellationTokenSource();
                sending=request;
                ExitApp();
                Check(request.IsCancellationRequested,"cleanup continues after a missing dependency");
                Check(File.ReadAllText(Paths.D(@"logs\app.log")).Contains("exit-check-simulated"),"cleanup failure logged");
                Check(File.Exists(Options.FileName),"settings saved");
                Log("PASS");return;
            }
            VerifyAvatars(Check);
            if(Environment.GetCommandLineArgs().Contains("--delegate-check")){
                await VerifyHandoff(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--command-check")){
                await VerifyCommandReport(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--delivery-check")){
                await VerifyDelivery(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--resume-check")){
                await VerifyResume(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--workspace-check")){
                await VerifyWorkspaceEntry(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--format-check")){
                await VerifyFormat(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--repair-check")){
                await VerifyRepairs(Check,Log);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Any(a=>a is "--assistant-check" or "--assistant-local")){
                await VerifyAssistant(Check,Log);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Any(a=>a is "--route-test" or "--launch-examples")){
                int bad=0;
                void Result(bool ok,string label){if(!ok)bad++;Log((ok?"OK ":"FAIL ")+label);}
                if(Environment.GetCommandLineArgs().Contains("--route-test"))VerifyRoutes(Result);
                if(Environment.GetCommandLineArgs().Contains("--launch-examples"))await LaunchExamples(Result);
                if(bad!=0)throw new Exception($"Failed cases: {bad}");
                Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--launcher-check")){
                await VerifyLauncherSetup(Check);Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--desktop-plan-test")){
                await VerifyLocalDesktop(Check);
                Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--loopback-query-test")){
                await VerifyLoopbackRead(Check);
                Log("PASS");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--query-test")){
                await VerifyWork(Check);
                await VerifyAgent(Check);
                await VerifyApi(Check);
                Log("PASS");return;
            }
            VoiceChoice system=speech.Choices().FirstOrDefault(x=>x.Id!=Speech.PackId);
            var p=opt.Current;p.Speak=true;
            p.Voice=Speech.HasPack?Speech.PackId:system?.Id??throw new Exception("No test voice installed");
            p.SpeechDevice="NPU";
            CheckNumberSpeech(Check);
            CheckCues(Check);
            const string first="[<停顿半秒，语气放平>]本周共计 12,345.60 元。",second="比上周少了 1,020 元。[<微笑>]";
            string full=first+second;
            var test=new ReadAlong(_=>{});
            Check(test.Feed("第3.14段",false)&&!test.Parts.TryRead(out _),"decimal retained");
            Check(test.Feed("第3.14段。",false)&&test.Parts.TryRead(out var part)&&part.Text=="第3.14段。","first boundary");
            Check(!test.Feed("改写过的开头",true),"rewrite rejected");
            if(Environment.GetCommandLineArgs().Contains("--pcm-clock")){
                speech.TestPcmClock=true;
                Log("PCM timing test only, no audio output opened");
            }else if(Environment.GetCommandLineArgs().Contains("--probe-output")){
                var sample=new ReadAlong(_=>{});
                var probe=ReadReplyAloud(reading=sample,p);
                sample.Feed(first,false);
                await Wait(()=>sample.Visible.Length>0||probe.IsCompleted,16000);
                bool failed=probe.IsCompleted;
                if(!failed)sample.Feed(first,true);
                await probe;
                Check(sample.Visible==first&&reading==null&&!speech.Playing,failed?"audio output unavailable, pending text revealed without waiting for next clause":"audio device opened and played silent sample");
                Log("PASS");return;
            }
            var marks=new List<(string step,int offset,long ms)>();
            speech.Observe=(step,n)=>{marks.Add((step,n,watch.ElapsedMilliseconds));Log(step+" "+n);};
            var silent=new ReadAlong(_=>{});
            const string aside="[<停顿半秒，语气放平>]";
            silent.Feed(aside,true);
            await speech.Read(silent,p,_=>{});
            Check(marks.Count==0&&silent.Visible==aside,"cue-only reply displayed without synthesis");
            speech.Prime(p);
            var row=Bubble("···",false,DateTime.Now);
            ToOrb();
            var shown=new List<string>();
            var line=reading=new ReadAlong(s=>{row.Text=s;shown.Add(s);Log("display "+s.Length);});
            var run=ReadReplyAloud(line,p);
            Check(line.Feed(first,false),"accepted real first sentence");
            await Wait(()=>marks.Any(m=>m.step=="play")||run.IsCompleted);
            Check(!run.IsCompleted&&marks.Any(m=>m.step=="play"),"started before end of text");
            Check(line.Feed(full,true),"queued second sentence");
            await Wait(()=>shown.Count>0||run.IsCompleted);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var mirror=(TextBlock)((Border)orb.Stream.Children[orb.Stream.Children.Count-1]).Tag;
            Check(mirror.Text==row.Text&&row.Text.Length<full.Length,"live orb mirrors partial text");
            await run;
            Check(row.Text==full&&shown.Count>=5&&shown.All(s=>full.StartsWith(s,StringComparison.Ordinal)),"prefix progression and final exact answer");
            foreach(string amount in new[]{"12,345.60 元","1,020 元"}){
                int at=full.IndexOf(amount,StringComparison.Ordinal);
                Check(at>=0&&shown.All(s=>s.Length<=at||s.Length>=at+amount.Length),"no partial amount during playback");
            }
            var done=marks.First(m=>m.step=="done");
            Check(marks.Count(m=>m.step=="play")==2&&marks.First(m=>m.step=="synthesize"&&m.offset!=0).ms<done.ms,"synthesized ahead during playback");
            Check(marks.Last(m=>m.step=="play").ms>=done.ms,"sequential output");
            var stale=reading=new ReadAlong(s=>row.Text=s);
            var interrupted=ReadReplyAloud(stale,p);
            stale.Feed(full,true);
            await Wait(()=>stale.Visible.Length>0||interrupted.IsCompleted);
            VoiceClick(null,null);
            Check(row.Text==full&&!speech.Playing&&!speech.Loaded&&reading==null,"mute reveals full response and releases audio");
            row.Text="下一轮";await interrupted;await Task.Delay(120);
            Check(row.Text=="下一轮","cancelled audio cannot overwrite next reply");
            if(system!=null){
                p.Speak=true;p.Voice=system.Id;
                int countBefore=marks.Count;
                var w=reading=new ReadAlong(s=>row.Text=s);
                var t=ReadReplyAloud(w,p);w.Feed(first,true);await t;
                Check(marks.Count>countBefore&&marks.Last().step=="done"&&row.Text==first&&w.Visible==first,"system speech");
            }
            RestoreWindow();
            if(Environment.GetCommandLineArgs().Contains("--with-chat")){
                bool gpu=Environment.GetCommandLineArgs().Contains("--gpu-voice");
                if(gpu){Check(Speech.HasPack&&Speech.HasGpu,"DirectML pack installed");p.SpeechDevice="GPU";}
                p.Speak=true;p.Voice=Speech.HasPack?Speech.PackId:system.Id;
                marks.Clear();
                int count=db.Recent().Count;
                await Talk("请只用两句简短中文向我问好。",null,false);
                Check(db.Recent().Count==count+1,"committed once");
                string answer=db.Recent().Last().Reply;
                var target=((ValueTuple<bool,TextBlock>)History.Children.OfType<Grid>().Last().Tag).Item2;
                Check(reading!=null&&target.Text!=answer,"no full answer displayed on commit");
                await Wait(()=>reading==null,90000);
                Check(target.Text==answer&&marks.Count>0&&marks.Last().step=="done","real NPU answer and spoken display agree");
                if(gpu)Check(engine.Device=="NPU"&&engine.Loaded&&speech.ActiveDevice=="GPU"&&speech.Loaded,"NPU chat with live DirectML voice");
                VoiceClick(null,null);
                marks.Clear();
                await Talk("请只回答两个字，你好。",null,false);
                Check(marks.Count==0&&db.Recent().Count==count+2&&reading==null,"muted chat remains streaming text");
            }
#if VOICE_INPUT
            await VerifyMicrophonePipeline(Check);
#endif
            await VerifyWork(Check);
            await VerifyAgent(Check);
            await VerifyApi(Check);
            Log("PASS");
        }catch(Exception e){Log(e.ToString());}
        finally{ExitApp();}
    }
}
