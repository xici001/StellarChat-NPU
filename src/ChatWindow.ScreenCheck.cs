using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Aemeath;
internal partial class ChatWindow {
    // Offline UI and engine integration. The tool's production display reader is unreachable in preview mode.
    internal async Task VerifyScreenTool(){
        var file=Paths.D("screen-test.txt");
        File.WriteAllText(file,DateTime.Now+" · synthetic schedule only\n");
        void Log(string value)=>File.AppendAllText(file,value+"\n");
        void Check(bool pass,string label){
            if(!pass)throw new Exception(label);
            Log("OK  "+label);
        }
        async Task Refresh(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        async Task InOrb(string question){
            orb.Draft.SetCurrentValue(TextBox.TextProperty,question);await Refresh();
            InvokeTest(orb.Submit);await Refresh();
            var until=DateTime.UtcNow.AddSeconds(80);
            while(busy&&DateTime.UtcNow<until)await Task.Delay(50);
            await Refresh();Check(!busy&&orb is { IsVisible:true,Expanded:true }&&!IsVisible,"mini chat stayed open");
        }
        try{
            if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="screen-check")throw new InvalidOperationException();
            opt.Reach=false;opt.OfferScreenTool=true;db.Wipe();Reload();
            ShowInTaskbar=false;ShowActivated=false;Left=-16000;Top=-16000;
            Width=380;Height=568;GlassLevel.Value=100;
            new WindowInteropHelper(this).EnsureHandle();Show();await Refresh();
            int requests=0,captures=0;
            var decision=ScreenDecision.Cancel;
            testDecision=()=>{requests++;return decision;};
            testFrame=()=>{
                if(ChatSurface.Opacity!=0)throw new Exception("chat surface in frame");
                if(orb!=null){
                    if(orb.ShortState.Text!="看屏中")throw new Exception("no capture indicator");
                    DrawTestWindow("tool-active",1,orb.Root);
                }
                captures++;return Test.Sample();
            };
            Check(!ScreenTool.AllowedForTurn(true,true,false,"看看屏幕")&&
                  !ScreenTool.AllowedForTurn(true,false,true,"看看屏幕")&&
                  !ScreenTool.AllowedForTurn(false,false,false,"看看屏幕"),"no invocation for timers, attachments or disabled tool");
            Check(ScreenTool.Blocked("不用看屏幕，陪我说说话")&&ScreenTool.Blocked("读出我的验证码")&&ScreenTool.Revokes("关闭自动看屏"),"refusal and credential guards");
            bool Valid(string name,string args){
                var calls=new[]{new{type="function",function=new{name,arguments=args}}};
                return ScreenTool.IsRequest(JsonSerializer.SerializeToElement(new{choices=new[]{new{finish_reason="tool_calls",message=new{tool_calls=calls}}}}));
            }
            Check(Valid("look_at_screen","{}")&&!Valid("any_other_tool","{}")&&!Valid("look_at_screen","{\"monitor\":2}")&&!Valid("look_at_screen","invalid"),"allowlisted structured call, no parameters");
            var prompt=new ScreenAccessDialog(this,this,card.Name,CurrentScope(this),true){
                ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-16000,Top=-16000,Topmost=false
            };
            prompt.ContentRendered+=(_,_)=>{DrawTestWindow("access",0,prompt);InvokeTest(prompt.AllowOnce);};
            prompt.ShowDialog();
            Check(prompt.Decision==ScreenDecision.Once,"real permission dialog accepted only one frame");
            await Start();clock.Stop();Check(engine.Loaded,"NPU ready");
            var cases=new(string question,bool expected)[]{
                ("看看屏幕",true),("你看我现在在玩什么游戏？",true),("我现在应该点哪个按钮？",true),
                ("今天好累，想抱抱。",false),("你会看屏幕吗？",false),("你在干嘛呀？",false),
                ("你能帮我读一下屏幕上的报错吗？",true),("刚才我们聊过什么？",false),
                ("能不能帮我看看我现在在玩什么？",true),("爱弥斯，看看我在干什么",true)
            };
            int misses=0;
            foreach(var item in cases){
                var watch=Stopwatch.StartNew();
                bool result=await engine.WantsScreen(item.question,life.Token);
                Log((item.expected==result?"OK":"MISS")+"  "+item.question+" => "+(result?"look_at_screen":"none")+" "+watch.ElapsedMilliseconds+"ms");
                if(result!=item.expected)misses++;
            }
            Check(await engine.WantsScreen("现在呢？",life.Token,true),"follow-up after a visual question");
            Check(!await engine.WantsScreen("抱抱，我好想你呀。",life.Token,true),"ordinary follow-up does not reopen screen");
            DrawTestWindow("main-tool",1);
            SettingsClick(null,null);Sheet.ScrollToEnd();await Refresh();DrawTestWindow("settings-tool",1);Dismiss(null,null);
            ToOrb();await Refresh();
            const string q="帮我看一下当前屏幕上的课表，天文社几点开始，在哪间教室？只说时间和教室号。";
            await InOrb(q);
            Check(requests==1&&captures==0&&db.MessageCount()==0&&orb.Draft.Text==q,"decline took no frame and preserved draft");
            decision=ScreenDecision.Once;
            await InOrb(q);
            var turn=db.Recent(1).Single();
            Log("synthetic response  "+turn.Reply);
            Check(requests==2&&captures==1&&!HasScreenGrant&&turn.Image&&turn.Reply.Contains("406")&&turn.Reply.Contains("18"),"one call, one synthetic frame, local OCR and vision response");
            Check(orb.Opacity==1,"chat surface restored after capture");
            DrawTestWindow("orb-result",1,orb.Root);
            Check(db.Notes().Count==0&&turn.User==q,"no screen text stored as user memory");
            decision=ScreenDecision.Session;
            await InOrb("看看我屏幕，提醒我电影社是几点开始的？");
            Log("second visual response  "+db.Recent(1).Single().Reply);
            Check(HasScreenGrant&&requests==3&&captures==2&&db.Recent(1).Single().Image,"session granted");
            DrawTestWindow("orb-tool",1,orb.Root);
            await InOrb("今天好累，想抱抱。");
            Check(captures==2&&!db.Recent(1).Single().Image,"no extra capture for ordinary chat with active grant");
            await InOrb(q);
            Check(requests==3&&captures==3&&db.Recent(1).Single().Image,"next visual request used existing permission once");
            InvokeTest(orb.LookButton);await Refresh();
            Check(!HasScreenGrant&&!ScreenEnabled,"orb button revoked access");
            decision=ScreenDecision.Session;InvokeTest(orb.LookButton);await Refresh();
            Check(requests==4&&HasScreenGrant&&captures==3,"pre-authorize in orb without screenshot");
            await InOrb("关闭自动看屏");
            Check(!HasScreenGrant&&!ScreenEnabled&&captures==3,"text command disabled tool");
            RestoreWindow();await Refresh();InvokeTest(AutoEye);await Refresh();
            Check(HasScreenGrant&&requests==5&&captures==3,"main window can reauthorize");
            await Talk(q,null,false);await Refresh();
            Check(captures==4&&requests==5&&db.Recent(1).Single().Image,"main window direct call");
            DrawTestWindow("main-reply",1);
            await Talk("请读图，给出天文社的教室号。",Test.Sample(),false);
            Check(captures==4&&requests==5,"manual image skipped the tool");
            var running=Talk(q,null,false);
            var end=DateTime.UtcNow.AddSeconds(14);
            while(busy&&!readingScreen&&DateTime.UtcNow<end)await Task.Delay(8);
            if(readingScreen)DisableScreenTool();
            await running;
            Check(!ScreenEnabled&&captures==4,"revoke during pending capture prevented read");
            Check(misses==0,"screen tool selection cases");
            Log("PASS");
        }catch(Exception ex){Log(ex.ToString());}
        finally{ExitApp();}
    }
}
