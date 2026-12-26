using System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace Aemeath;

internal partial class ChatWindow {
    readonly List<DesktopTarget> testTargets=new();
    readonly List<(DesktopTarget Window,WorkRequest Action)> testInputs=new();
    static DesktopTarget FakeWindow(int n,string name,string exe,string title="测试")=>new(n,100+n,n,title,name){Executable=exe};
    void VerifyAvatars(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||Directory.Exists(Paths.D("config/avatars")))throw new InvalidOperationException("Use an empty test directory.");
        string key=opt.Selected;
        var original=Paths.R(@"characters\Default.png");
        byte[] before=File.ReadAllBytes(original);
        var photo=CropAvatar(original);
        SettingsClick(null,null);
        pendingAvatars[key]=photo;pendingAvatars[""]=photo;PreviewAvatars(key);
        check(RoleFacePreview.ImageSource is BitmapSource{PixelWidth:256,PixelHeight:256}&&MyFacePreview.ImageSource!=null,"both avatar previews and square export");
        Dismiss(null,null);
        check(pendingAvatars.Count==0&&!File.Exists(AvatarPath(key))&&!File.Exists(AvatarPath("")),"cancel discards avatar changes");
        pendingAvatars[key]=photo;pendingAvatars[""]=photo;SaveAvatars();
        var cover=Cover.Source;LoadFaces(OriginalFace(key));
        check(Face(true) is BitmapSource&&SmallFace.ImageSource==Face(false)&&Avatar("other.json",null)==null&&File.Exists(AvatarPath(""))&&Cover.Source==cover,"user photo shared, role photo scoped, wallpaper retained");
        pendingAvatars[key]=null;SaveAvatars();
        check(File.Exists(AvatarPath(""))&&!File.Exists(AvatarPath(key)),"independent avatar reset");
        pendingAvatars[""]=null;SaveAvatars();LoadFaces(OriginalFace(key));
        check(!File.Exists(AvatarPath(""))&&File.ReadAllBytes(original).SequenceEqual(before),"avatar restore leaves source unchanged");
    }
    async Task VerifyDesktopAccess(Action<bool,string> check){
        if(!preview||!FullMode)throw new InvalidOperationException();
        bool Reject(Action test){try{test();return false;}catch(InvalidOperationException){return true;}}
        var editor=FakeWindow(1,"notepad",@"C:\Demo\notepad.exe","A");
        var second=FakeWindow(2,"notepad",editor.Executable,"B");
        var other=FakeWindow(3,"mspaint",@"C:\Demo\mspaint.exe","记事本");
        var lookalike=FakeWindow(4,"notepad",@"C:\Other\notepad.exe","A");
        int prompts=0;
        bool Allow(string message,string title){prompts++;return message.Contains(editor.Executable);}
        check(!AuthorizeApp(editor,Allow)&&prompts==0,"full policy never prompts for or silently grants an unlisted app");
        WorkPolicy.SelectedIndex=0;
        check(!AuthorizeApp(editor,(_,_)=>false)&&!Granted(editor)&&AuthorizeApp(editor,Allow)&&prompts==1,"on-demand consent identifies exact executable and supports denial");
        Grant(editor);Grant(other);
        check(Granted(editor)&&Granted(second)&&Granted(other)&&!Granted(lookalike)&&GrantedList.Children.Count==2,"multiple allowed programs, same-name executable outside grant blocked");
        WorkPolicy.SelectedIndex=2;UpdateWorkMode();
        ShowWindows(new(){editor,other},false);DesktopPicker.SelectedIndex=0;
        check(Granted(other)&&Permission==WorkPermission.Full&&WorkPolicy.SelectedIndex==2&&desktopTarget==other,"browsing targets keeps active app and full access");
        ShowWindows(new(),false);
        check(MatchTarget(new[]{editor,second,other},"记事本",null,out _)==null&&
            MatchTarget(new[]{editor,second,other},"notepad.exe | B",null,out _)==second&&
            MatchTarget(new[]{other},"记事本",null,out _)==null,"ambiguous windows and misleading titles do not switch apps");
        RevokeApplication(other.Executable);
        check(desktopTarget==null&&Granted(editor)&&!Granted(other)&&FullMode,"revocation unbinds target and keeps other grants");
        RevokeApplication(editor.Executable);
        check(DesktopTools.Keys("Ctrl+Shift+S").Length==3&&DesktopTools.Keys("Alt+F4")[1]==115&&DesktopTools.Keys("NumPad3")[0]==99&&
            DesktopTools.KeyArgs("Down 5",false).Count==5&&DesktopTools.KeyArgs("A 500",true).Duration==500,"key chords, repeat and bounded key hold");
        check(Reject(()=>DesktopTools.Keys("Alt+Tab"))&&Reject(()=>DesktopTools.Keys("Ctrl+Alt+Del"))&&Reject(()=>DesktopTools.Keys("Esc"))&&
            Reject(()=>DesktopTools.KeyArgs("Shift 999999",true))&&Reject(()=>DesktopTools.KeyArgs("A 31",false)),"reserved shortcuts and excessive repetition rejected");
        check(DesktopTools.ParseMouse("拖动","Ctrl+右键 1 2 30 40") is {Button:"right",Points.Length:4,Mods.Length:1}&&
            DesktopTools.ParseMouse("三击","中键 500 500") is {Button:"middle",Amount:3}&&DesktopTools.ParseMouse("按住","X1 #2 500") is {Button:"x1",Amount:500}&&
            DesktopTools.ParseMouse("横滚","-3 20 80").Amount==-3&&DesktopTools.ParseMouse("相对移动","-2 5").Points[0]==-2,"mouse buttons, modified drag, hold, horizontal wheel and relative movement");
        check(Reject(()=>DesktopTools.ParseMouse("拖动","1 0 1000 30"))&&Reject(()=>DesktopTools.ParseMouse("按住","50 50 3001"))&&
            Reject(()=>DesktopTools.ParseMouse("滚动","11")),"mouse coordinate, duration and scroll bounds");
        check(WorkRequest.Parse("帮我在记事本里输入你好")?.Verb=="电脑"&&WorkRequest.Parse("/使用软件 notepad")?.Verb=="选择软件"&&
            WorkRequest.Parse("在记事本输入文字没反应怎么办")==null,"desktop intent and ordinary troubleshooting distinguished");
        using var stop=new CancellationTokenSource();stop.Cancel();
        try{await DesktopTools.Perform(editor,new("输入","测试"),stop.Token);check(false,"cancel before input");}
        catch(OperationCanceledException){check(true,"desktop cancellation precedes focus or input");}
    }
    async Task VerifyLocalDesktop(Action<bool,string> check){
        if(!preview||UsingApi||Paths.Data==Paths.Root||apiTestTransport!=null)throw new InvalidOperationException();
        var editor=FakeWindow(1,"notepad",@"C:\Demo\notepad.exe");
        var paint=FakeWindow(2,"mspaint",@"C:\Demo\mspaint.exe");
        bool assistant=opt.AssistantMode,full=fullGrant;
        var prior=tasks;
        try{
            opt.AssistantMode=fullGrant=true;
            tasks=new WorkTasks(opt.Selected);
            testTargets.AddRange(new[]{editor,paint});Grant(editor);Grant(paint);
            string reply=await RunAgent(new("电脑","请在记事本的编辑框里输入「早安」，完成后告诉我。"),new TextBlock(),life.Token,Review);
            File.WriteAllText(Paths.D("desktop-planner.txt"),string.Join("\n",testInputs.Select(t=>t.Window.AppName+" "+t.Action.Verb+" "+t.Action.Arg))+"\n"+reply);
            check(testInputs.Count>=2&&testInputs.First().Action.Verb=="控件"&&testInputs.All(t=>t.Window==editor)&&
                  testInputs.Count(t=>t.Action==new WorkRequest("输入","早安"))==1,"local model selects approved app, observes and types in simulated window");
        }finally{
            opt.AssistantMode=assistant;fullGrant=full;tasks=prior;testTargets.Clear();testInputs.Clear();
            allowedApps.Clear();desktopTarget=null;UpdateWorkMode();
        }
    }
    async Task VerifyDesktopPlanner(Action<bool,string> check,ApiFixture fake){
        if(!preview||!FullMode||apiTestTransport==null)throw new InvalidOperationException();
        var editor=FakeWindow(1,"notepad",@"C:\Demo\notepad.exe","private-note");
        var paint=FakeWindow(2,"mspaint",@"C:\Demo\mspaint.exe","other-private");
        testTargets.AddRange(new[]{editor,paint});Grant(editor);Grant(paint);
        try{
            fake.Steps.Enqueue("""{"Verb":"输入","Arg":"不能发给旧窗口"}""");
            var job=new WorkRequest("电脑","在记事本里输入早安");
            var response=await RunAgent(job,new TextBlock(),life.Token,Review);
            check(testInputs.Count==0&&response.Contains("选择目标")&&!fake.Body.Contains("other-private"),"planner cannot act on stale target or see titles before selection");
            fake.Steps.Enqueue("""{"Verb":"选择软件","Arg":"记事本"}""");
            fake.Steps.Enqueue("""{"Verb":"控件","Arg":""}""");
            fake.Steps.Enqueue("""{"Verb":"点击","Arg":"#1"}""");
            fake.Steps.Enqueue("""{"Verb":"输入","Arg":"早安"}""");
            fake.Steps.Enqueue("""{"Verb":"答复","Arg":"已输入早安"}""");
            response=await RunAgent(job,new TextBlock(),life.Token,Review);
            check(response.Contains("已输入早安")&&testInputs.Count==3&&testInputs.All(x=>x.Window==editor)&&
                testInputs.Last().Action.Arg=="早安"&&!fake.Body.Contains("other-private"),"model selects, observes and sends mouse and keyboard steps to one mock application");
            var compound=new WorkRequest("电脑","打开记事本并写下早安");
            fake.Steps.Enqueue("""{"Verb":"选择软件","Arg":"画图"}""");
            response=await RunAgent(compound,new TextBlock(),life.Token,Review);
            check(testInputs.Count==3&&testLaunches.Count==0&&response.Contains("先启动"),"launch step cannot be silently skipped");
            fake.Steps.Enqueue("""{"Verb":"打开应用","Arg":"记事本"}""");
            fake.Steps.Enqueue("""{"Verb":"选择软件","Arg":"画图"}""");
            response=await RunAgent(compound,new TextBlock(),life.Token,Review);
            check(testLaunches.SequenceEqual(new[]{editor.Executable})&&testInputs.Count==3&&response.Contains("不一致"),
                "after launch, a model cannot redirect input to another granted app");
            fake.Steps.Enqueue("""{"Verb":"打开应用","Arg":"记事本"}""");
            fake.Steps.Enqueue("""{"Verb":"控件","Arg":""}""");
            fake.Steps.Enqueue("""{"Verb":"点击","Arg":"#1"}""");
            fake.Steps.Enqueue("""{"Verb":"输入","Arg":"早安"}""");
            fake.Steps.Enqueue("""{"Verb":"答复","Arg":"已写下早安"}""");
            response=await RunAgent(compound,new TextBlock(),life.Token,Review);
            check(response.Contains("已写下早安")&&testLaunches.Count==2&&testInputs.Count==6&&testInputs.All(t=>t.Window==editor),
                "launch, inspect, click and enter text stay on one instance");
            var twin=FakeWindow(3,"notepad",editor.Executable,"second");
            bool stopped=false;
            try{ChooseLaunchWindow(new[]{editor,twin},paint);}catch(InvalidOperationException){stopped=true;}
            check(stopped&&ChooseLaunchWindow(new[]{editor,twin},twin)==twin,"ambiguous windows stop unless explicitly bound");
            testInputs.RemoveRange(3,3);testLaunches.Clear();
            RevokeApplication(paint.Executable);
            fake.Steps.Enqueue("""{"Verb":"选择软件","Arg":"画图"}""");
            response=await RunAgent(new("电脑","在画图中点击"),new TextBlock(),life.Token,Review);
            check(response.Contains(BindHelp)&&testInputs.Count==3&&desktopTarget==null,"unapproved target stops action and clears old binding");
        }finally{testTargets.Clear();testInputs.Clear();allowedApps.Clear();desktopTarget=null;UpdateDesktopPanel();}
    }
}
