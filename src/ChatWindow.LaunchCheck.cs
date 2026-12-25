using System.Windows.Controls;

namespace Aemeath;
internal partial class ChatWindow {
    const string SampleQuestion="你能帮我启动游戏鸣潮吗";
    async Task VerifyLaunch(Action<bool,string> check,ApiFixture fake){
        if(!preview||!UsingApi||!FullMode||apiTestTransport==null)throw new InvalidOperationException();
        string entry=@"C:\Games\Wuthering Waves\launcher.exe",other=@"C:\Other\launcher.exe";
        var game=new WorkRequest("启动游戏","鸣潮");
        check(WorkRequest.Parse(SampleQuestion)==game,"polite game request");
        check(WorkRequest.Parse("小星，能不能帮我启动游戏《鸣潮》？")==game,"brackets and polite request");
        check(WorkRequest.Parse("把鸣潮打开") is {Verb:"打开应用",Arg:"鸣潮"},"inverted launch request");
        check(WorkRequest.Parse("/启动游戏 鸣潮")==game,"manual game request");
        check(SameLaunch(new("打开应用","鸣潮"),new("打开应用","鸣潮启动器"))&&
            SameLaunch(game,new("启动游戏","游戏鸣潮"))&&!SameLaunch(game,new("启动游戏","鸣潮2")),"model can preserve a launcher suffix but cannot substitute a game");
        check(WorkRequest.Parse("可以帮我打开一下鸣潮启动器吗") is {Verb:"打开应用",Arg:"鸣潮"}&&
            WorkRequest.Parse("请打开记事本") is {Verb:"打开应用",Arg:"记事本"}&&WorkRequest.Parse("打开第一个网页")?.Verb=="浏览"&&
            WorkRequest.Parse("打开网页 https://example.com")?.Verb=="网页","launcher-only requests and existing routes");
        check(new[]{"不要启动游戏鸣潮","能不能先别启动游戏鸣潮","你能告诉我怎么启动游戏鸣潮吗","启动游戏鸣潮失败了怎么办","启动游戏鸣潮要多久","打开记事本没反应","打开文件夹","请解释“启动游戏鸣潮”"}.All(t=>WorkRequest.Parse(t)?.Launch!=true),
            "negations, examples and troubleshooting are not launch instructions");
        check(!AppCatalog.SafeName(@"C:\Demo\launcher.exe")&&!AppCatalog.SafeName("launcher --delete")&&
            !AppCatalog.SafeName("launcher | start")&&!AppCatalog.SafeName("Uninstall Demo"),"no path, shell syntax, flags or uninstall target");
        var index=appNames;appNames=new();appNames.Add("鸣潮",entry);
        var f=new DesktopFrame(10,20,1280,756,new(){new(1,"Button","进入游戏",900,680)});
        var hit=DesktopTools.OnlyStart(f);
        check(hit!=null&&DesktopTools.Agrees(hit,hit)&&!DesktopTools.Agrees(hit,hit with{X=820})&&
            !DesktopTools.IsStartLabel("立即更新")&&!DesktopTools.IsStartLabel("登录"),"only stable game start labels can be clicked");
        f.Controls.Add(new(2,"Button","开始游戏",50,60));
        check(DesktopTools.OnlyStart(f)==null,"ambiguous launch buttons stop");
        check(LauncherIdentity.ChildPath(entry,@"C:\Games\Wuthering Waves\3.1.0\launcher_main.exe")&&
            !LauncherIdentity.ChildPath(entry,@"C:\Other\launcher_main.exe")&&!LauncherIdentity.ChildPath(entry,@"C:\Games\Wuthering Waves\uninst.exe"),"launcher handoff is scoped to a version directory");
        var normal=new DesktopTarget(12,100,1,"鸣潮","Client-Win64-Shipping"){
            Executable=@"C:\Games\Wuthering Waves\Wuthering Waves Game\Client\Binaries\Win64\Client-Win64-Shipping.exe"};
        check(LauncherIdentity.ClientWindow(entry,"鸣潮",normal)&&
            !LauncherIdentity.ClientWindow(entry,"鸣潮",normal with{Title="鸣潮 Fatal error"})&&
            !LauncherIdentity.ClientWindow(entry,"鸣潮",normal with{Executable=@"C:\Other\Client.exe"})&&
            !LauncherIdentity.ClientWindow(entry,"鸣潮",normal with{ProcessName="launcher_main"}),"game confirmation excludes unrelated paths, errors and launcher windows");
        try{
            allowedApps[other]="launcher";
            check(appNames.Resolve("鸣潮",allowedApps,false).Length==0&&appNames.Resolve("鸣潮",allowedApps,true).Single()==entry,
                "full mode cannot grant an unlisted shortcut, ask mode can propose it");
            allowedApps[entry]="launcher";
            check(appNames.Resolve("鸣潮",allowedApps,false).Single()==entry&&appNames.Resolve("launcher",allowedApps,false).Length==2,"shortcut name selects only the correct launcher");
            fake.Calls.Enqueue(("launch_application","{\"name\":\"鸣潮\"}"));
            await Talk(SampleQuestion,null,false);
            check(testLaunches.SequenceEqual(new[]{entry})&&db.Recent().Last().Reply.Contains("测试窗口")&&!fake.Plan.Contains("Games")&&!fake.Plan.Contains("Other"),
                "native API requests the correct authorized game without sending install paths");
            fake.Calls.Enqueue(("launch_application","{\"name\":\"other\"}"));
            await Talk(SampleQuestion,null,false);
            check(testLaunches.Count==1&&db.Recent().Last().Reply.Contains("未执行"),"model cannot swap the requested game");
            fake.RejectTools=true;
            fake.Steps.Enqueue("""{"Verb":"启动游戏","Arg":"鸣潮"}""");
            await Talk("/电脑 "+SampleQuestion,null,false);
            check(testLaunches.Count==2,"desktop planner supports compatible JSON launch tool");
            fake.RejectTools=false;
            int calls=fake.Requests;
            await Talk("/打开应用 鸣潮",null,false);
            check(calls==fake.Requests&&testLaunches.Count==3,"explicit local launch works without a model");
            var message=await RunWork(game,new TextBlock(),life.Token,true);
            check(message==NotGranted&&testLaunches.Count==3,"unrequested agent step cannot launch an executable");
            RevokeApplication(entry);
            await Talk("/启动游戏 鸣潮",null,false);
            check(testLaunches.Count==3&&FullMode&&db.Recent().Last().Reply.Contains("授权"),"revoked app never launches without a new grant");
            allowedApps[entry]="鸣潮";fullGrant=false;
            await Talk("/启动游戏 鸣潮",null,false);
            check(testLaunches.Count==3,"ask mode declines before process creation");
        }finally{
            fullGrant=true;fake.RejectTools=false;testLaunches.Clear();allowedApps.Clear();appNames=index;UpdateDesktopPanel();
        }
    }
    async Task VerifyLauncherSetup(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root)throw new InvalidOperationException();
        var args=Environment.GetCommandLineArgs();
        int pos=Array.IndexOf(args,"--launcher-check");
        string name=args[pos+1],entry=Path.GetFullPath(args[pos+2]);
        if(!AppCatalog.LocalExe(entry))throw new InvalidOperationException("Expected a local executable.");
        appNames=await Task.Run(AppCatalog.Scan);
        allowedApps[entry]="launcher";
        check(appNames.Resolve(name,allowedApps,false).Single()==entry,"real shortcut maps to the selected executable");
        var windows=DesktopTools.Windows(true);
        var actual=windows.FirstOrDefault(t=>LauncherIdentity.ChildPath(entry,t.Executable)&&!AppCatalog.PathsEqual.Equals(entry,t.Executable));
        if(args.Contains("--require-handoff"))check(actual!=null,"located the linked running launcher");
        if(actual!=null)check(LauncherIdentity.SamePublisher(entry,actual.Executable),"versioned launcher has the same trusted publisher");
        if(actual!=null&&actual.ProcessName.Equals("launcher_main",StringComparison.OrdinalIgnoreCase))
            check(AppCatalog.PathsEqual.Equals(entry,appNames.SignedEntry(actual.Executable))&&!allowedApps.ContainsKey(actual.Executable),
                "reverse shortcut lookup does not broaden software grants");
        if(args.Contains("--require-elevated-launcher"))check(actual!=null&&DesktopTools.HigherPermission(actual),"higher Windows permissions detected before input");
        if(args.Contains("--require-client"))check(windows.Any(t=>LauncherIdentity.ClientWindow(entry,name,t)),"identified the real game window separately from launcher");
        int loop=Array.IndexOf(args,"--local-launch-model");
        if(loop>0&&ushort.TryParse(args[loop+1],out ushort port)&&port>0){
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[loop+2],Enabled=true,Stream=true};
            opt.AssistantMode=fullGrant=true;tasks=new WorkTasks(opt.Selected);
            string question="你能帮我启动游戏"+name+"吗";
            await Talk(question,null,false);
            check(testLaunches.SequenceEqual(new[]{entry}),"loopback model issues exact launch call in dry run");
        }
        using var test=new System.Drawing.Bitmap(420,140);
        using(var g=System.Drawing.Graphics.FromImage(test)){
            g.Clear(System.Drawing.Color.Turquoise);
            using var font=new System.Drawing.Font("Microsoft YaHei UI",21,System.Drawing.FontStyle.Bold,System.Drawing.GraphicsUnit.Pixel);
            g.DrawString("进入游戏",font,System.Drawing.Brushes.Black,190,48);
        }
        check(await DesktopTools.ButtonText(test,life.Token)!=null,"local OCR identifies synthetic game button");
    }
}
