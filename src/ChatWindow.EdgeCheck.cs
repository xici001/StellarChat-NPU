namespace Aemeath;

internal partial class ChatWindow {
    // Deterministic routing checks. None of these requests reaches a tool or the desktop.
    static void VerifyRoutes(Action<bool,string> check){
        void Route(string question,string verb=null,string arg=null){
            var result=WorkRequest.Parse(question);
            check(result?.Verb==verb&&(arg==null||arg==result?.Arg),"route "+question+
                (result==null?" -> chat":" -> "+result.Verb+" / "+result.Arg));
        }
        foreach(var text in new[]{"帮我启动游戏鸣潮","帮我把游戏《鸣潮》打开","你能帮我启动鸣潮游戏吗？",
            "帮我打开《鸣潮》这款游戏","打开游戏：鸣潮","小星，帮我启动一下游戏《鸣潮》吧","你能帮我打开游戏《鸣潮》吗？",
            "可以帮我启动一下游戏《鸣潮》吗？","小星，帮我启动游戏鸣潮，可以吗？","请帮我启动游戏「鸣潮」。","／启动游戏：鸣潮"})
            Route(text,"启动游戏","鸣潮");
        foreach(var text in new[]{"打开鸣潮启动器","你能帮我打开一下鸣潮的启动器吗？","请打开《鸣潮》的启动器",
            "帮我把鸣潮打开一下","/打开应用 鸣潮","打开游戏鸣潮的启动器","请打开游戏《鸣潮》的启动器"})
            Route(text,"打开应用","鸣潮");
        Route("打开应用腾讯游戏","打开应用","腾讯游戏");
        Route("打开软件库洛游戏","打开应用","库洛游戏");
        Route("启动游戏云游戏","启动游戏","云游戏");
        Route("打开 Visual Studio Code","打开应用","Visual Studio Code");
        Route("启动 VS Code","打开应用","VS Code");
        Route("打开记事本，行吗？","打开应用","记事本");
        Route("打开记事本并写下早安","电脑");
        Route("帮我启动记事本，然后输入早安","电脑");
        Route("请在记事本中输入「早安」","电脑");
        Route("请帮我打开微信并在搜索框里输入测试","电脑");
        foreach(var text in new[]{"别启动游戏鸣潮","请别打开记事本","打开鸣潮会卡吗","为什么启动不了鸣潮","打开游戏鸣潮会怎么样？",
            "启动游戏鸣潮失败了怎么办","启动游戏鸣潮需要多久","打开游戏鸣潮后黑屏怎么办","启动游戏鸣潮有什么风险",
            "打开记事本是什么意思","打开记事本安全吗","打开记事本是不是很快","你能教我启动游戏吗",
            "打开记事本只是个例子","我想知道怎么打开鸣潮","启动游戏鸣潮没用","打开记事本会发生什么",
            "我想打开你的心扉","打开新世界的大门","打开麦克风","打开语音回复","打开自动看屏","开启思考模式","打开悬浮球",
            "请不要运行命令 Get-Date","我刚才打开了记事本","你能帮我启动游戏吗","下次提醒我打开记事本吗"})
            Route(text);
        Route("请查看目录 D:\\Demo","目录",@"D:\Demo");
        Route(@"看下本机的“D:\Game Files”里面有什么","目录",@"D:\Game Files");
        Route(@"帮我看看 D:\Demo\周报.txt 的内容","读取",@"D:\Demo\周报.txt");
        Route(@"帮我查看 D:\Demo\周报.txt 的内容。","读取",@"D:\Demo\周报.txt");
        Route(@"看看 D:\Game Files 里的文件","目录",@"D:\Game Files");
        Route(@"看看 D:\Game Files 下有哪些文件","目录",@"D:\Game Files");
        Route(@"读取文件 “D:\Release Notes\总结.md”","读取",@"D:\Release Notes\总结.md");
        Route(@"帮我看看 D:\demo.v1 里面有啥","目录",@"D:\demo.v1");
        Route(@"看看 D:\项目目录\周报.md","读取",@"D:\项目目录\周报.md");
        Route(@"看看 D:\删除测试\整理\周报.txt 的内容","读取",@"D:\删除测试\整理\周报.txt");
        Route(@"看看 D:\Game Files\更新目录","目录",@"D:\Game Files\更新目录");
        Route(@"看看 D:\资料\文件夹","目录",@"D:\资料\文件夹");
        Route(@"看看 D:\测试目录\更新目录 里面有什么","目录",@"D:\测试目录\更新目录");
        Route(@"看看 D:\Game Files\更新目录\周报.md 里面写了什么","读取",@"D:\Game Files\更新目录\周报.md");
        Route("看看工作区里有什么文件","目录","");
        foreach(string goal in new[]{
            @"那你再""D:\Demo""目录下帮我写一个能接收数据的exe程序",
            @"帮我在 D:\Demo 目录下写个 EXE",
            @"在D:\Demo目录下做一个工具",
            @"在“D:\Game Files”文件夹内开发一个程序",
            @"查看目录 D:\Demo 后编译一个小程序",
            @"在 D:\Demo 下写个小工具",
            @"在D:\Demo里帮我写个工具",
            @"请在 D:\Demo 帮我生成一份报告",
            @"在「D:\Demo」这个项目里分析代码并写一个程序"}){
            Route(goal,"工作");
            check(AssistantRequest(goal)==new WorkRequest("助手",goal)&&AnalysisRoot(goal)==null,"delivery preserves original goal "+goal);
        }
        Route(@"看看 D:\打包工具\创建程序.md","读取",@"D:\打包工具\创建程序.md");
        Route(@"看看 D:\Demo 目录下有没有编译好的 exe","目录",@"D:\Demo");
        Route(@"/目录 D:\新建项目","目录",@"D:\新建项目");
        check(AssistantRequest(@"在 D:\Demo 目录下只解释如何写一个程序，不要写入")?.Verb=="问答"&&
            AssistantRequest(@"只分析 D:\Demo 的代码，先不要编译")?.Verb=="问答","analysis-only and negative constraints keep tools off");
        Route("打开第二个网页","浏览","2");
        Route("打开第2条结果","浏览","2");
        Route("打开网页 https://example.org","网页","https://example.org");
        Route("帮我打开 https://example.org","网页","https://example.org");
        Route("运行命令 Get-Date","命令","Get-Date");
        Route("帮我查一下知识库 项目验收","知识库","项目验收");
        Route("看看今天还有哪些待办","今日","");
        Route("一个小时后提醒我喝水","提醒");
        Route("下周一上午九点提醒我开会","提醒");
        Route("下周五下午两点半提醒我复查","提醒");
        var now=new DateTime(2026,12,25,17,20,0);
        void Due(string request,DateTime expected,string goal){
            try{
                var r=WorkSchedule.Parse(request,now);
                check(r.Due==expected&&r.Title==goal,$"due {request} -> {r.Due:MM/dd HH:mm} {r.Title}");
            }catch(InvalidOperationException){check(false,"due "+request+" rejected");}
        }
        Due("一个小时后提醒我喝水",now.AddHours(1),"喝水");
        Due("一个半小时后提醒我开会",now.AddMinutes(90),"开会");
        Due("两个小时后提醒我休息",now.AddHours(2),"休息");
        Due("两小时后提醒我休息",now.AddHours(2),"休息");
        Due("十分钟后提醒我保存",now.AddMinutes(10),"保存");
        Due("明天上午九点零五分提醒我出发",now.Date.AddDays(1).AddHours(9).AddMinutes(5),"出发");
        Due("明早九点一刻提醒我出发",now.Date.AddDays(1).AddHours(9.25),"出发");
        Due("明天下午三点三刻提醒我交稿",now.Date.AddDays(1).AddHours(15.75),"交稿");
        Due("今天晚上十二点提醒我睡觉",now.Date.AddDays(1),"睡觉");
        Due("今晚12点提醒我睡觉",now.Date.AddDays(1),"睡觉");
        Due("明天中午十二点提醒我吃饭",now.Date.AddDays(1).AddHours(12),"吃饭");
        Due("下周一上午九点提醒我开会",now.Date.AddDays(3).AddHours(9),"开会");
        Due("下周日上午10:30提醒我出门",now.Date.AddDays(9).AddHours(10.5),"出门");
        Due("每周五下午两点半提醒我复查",now.Date.AddDays(7).AddHours(14.5),"复查");
        foreach(string bad in new[]{"今天15:05提醒我休息","明天25点提醒我喝水","明天9点65分提醒我出发","明天9:123提醒我开会","周一九点提醒我"}){
            bool blocked=false;
            try{WorkSchedule.Parse(bad,now);}catch(InvalidOperationException){blocked=true;}
            check(blocked,"reject invalid reminder "+bad);
        }
        foreach(var (text,want) in new (string,string)[]{
            ("现在是晚上七点，再过四十五分钟是几点？用 24 小时制的数字告诉我。","19:45"),
            ("23:35 加 40 分钟是几点","次日00:15"),
            ("从上午十点一刻往前推半个小时是几点？","09:45"),
            ("下午3点半一个半小时后是几点","17:00"),
            ("00:10提前十五分钟是几点？","前一天23:55"),
            ("00:00再过半小时是几点？","00:30"),
            ("晚上十点，过两个小时是几点？","次日00:00"),
            ("十一点再过45分钟是几点？","11:45"),
            ("现在几点了",null),("九点提醒我开会",null),
            ("下午四点再过一个小时再往前推五分钟是几点？",null),
            ("25:61再过五分钟是几点",null),("明天上午九点是几点",null)})
            check(WorkSchedule.ClockAnswer(text)==want,"clock "+text);
        check(WorkSchedule.CheckedAnswer("我觉得是 18:30。","19:45")=="算下来是 19:45。"&&
            WorkSchedule.CheckedAnswer("八点半，也就是 19:45。","19:45")=="算下来是 19:45。"&&
            WorkSchedule.CheckedAnswer("19:45 或者 20:30。","19:45")=="算下来是 19:45。","incorrect and conflicting times never reach playback");
        check(WorkSchedule.CheckedAnswer("正好是 19:45 啦。","19:45")=="正好是 19:45 啦。"&&
            WorkSchedule.CheckedAnswer("19:45 见！",null)=="19:45 见！"&&
            WorkSchedule.CheckedAnswer("00:30","次日00:30").Contains("次日 00:30"),"valid conversation stays unchanged and day rollover is retained");
        check(!DesktopTools.IsStartLabel("PLAY.exe")&&!DesktopTools.IsStartLabel("登录游戏")&&DesktopTools.IsStartLabel("进 入 游 戏"),
            "launch label accepts OCR spaces and rejects app filenames or login");
        check(WorkRequest.LaunchPrefix("小星，打开记事本，然后输入早安")==new WorkRequest("打开应用","记事本")&&
            WorkRequest.LaunchPrefix("帮我打开记事本后输入早安")==new WorkRequest("打开应用","记事本")&&
            WorkRequest.LaunchPrefix("打开记事本并写下早安")==new WorkRequest("打开应用","记事本"),"compound launch captures only the application name");
        void Scope(string verb,string original,string proposed,bool expected){
            bool allowed=true;
            try{CheckReadCall(new(verb,original),new(verb,proposed));}catch(InvalidOperationException){allowed=false;}
            check(allowed==expected,"scope "+verb+" "+original+" => "+proposed);
        }
        Scope("目录",@"D:\Demo","D:/Demo/",true);
        Scope("读取","a.txt","b.txt",false);
        Scope("目录","reports","..",false);
        Scope("找文件","*.docx","*",false);
        Scope("找文件","资料 | *.docx","资料 | *.xlsx",false);
        Scope("找文件","资料 | *.docx","资料|*.docx",true);
        Scope("搜索","项目甲","工资表",false);
        Scope("知识库","项目验收","私人日记",false);
        Scope("联网","周末天气","未授权的其他查询",false);
        Scope("网页","1","2",false);
        Scope("浏览","https://example.org","https://example.org/",true);
        Scope("网页","https://example.org/Case","https://example.org/case",false);
    }
    WorkRequest observedLaunch;
    async Task LaunchExamples(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||apiTestTransport!=null)throw new InvalidOperationException();
        var args=Environment.GetCommandLineArgs();
        int pos=Array.IndexOf(args,"--local-launch-model");
        if(pos>0){
            if(!ushort.TryParse(args[pos+1],out ushort port)||port==0)throw new InvalidOperationException();
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[pos+2],Enabled=true,Stream=true};
        }else if(UsingApi)throw new InvalidOperationException();
        opt.AssistantMode=fullGrant=true;
        tasks=new WorkTasks(opt.Selected);
        const string game=@"C:\Demo\Games\launcher.exe",editor=@"C:\Demo\notepad.exe",studio=@"C:\Demo\Code.exe";
        allowedApps[game]="鸣潮";allowedApps[editor]="记事本";allowedApps[studio]="VS Code";
        if(args.Contains("--compound-test")){
            var target=FakeWindow(1,"notepad",editor,"空白便签");
            testTargets.Add(target);
            testTargets.Add(FakeWindow(2,"Code",studio,"A"));
            const string prompt="帮我打开记事本，然后在编辑框里输入「早安」。";
            var job=WorkRequest.Parse(prompt);
            check(job?.Verb=="电脑","compound routes to desktop agent");
            var result=await RunAgent(job,new System.Windows.Controls.TextBlock(),life.Token,Review);
            File.WriteAllText(Paths.D("compound-result.txt"),string.Join("\n",testInputs.Select(t=>t.Window.AppName+" "+t.Action.Verb+" "+t.Action.Arg))+"\n"+result);
            check(testLaunches.SequenceEqual(new[]{editor}),"compound model asks to launch the right program once");
            check(testInputs.Count>=2&&testInputs[0].Action.Verb=="控件"&&testInputs.All(t=>t.Window==target)&&
                testInputs.Count(t=>t.Action==new WorkRequest("输入","早安"))==1,"compound desktop control read and exact input on one mocked target");
            return;
        }
        foreach(var (prompt,expected) in new[]{(SampleQuestion,game),("请帮我打开《鸣潮》的启动器",game),
            ("小星，帮我启动一下游戏《鸣潮》吧",game),("帮我把鸣潮打开一下",game),("打开记事本，行吗？",editor),
            ("你能帮我启动鸣潮游戏吗？",game),("启动 VS Code",studio),("请打开记事本",editor)}){
            testLaunches.Clear();observedLaunch=null;
            if(WorkRequest.Parse(prompt)?.Launch==true)await Talk(prompt,null,false);
            check(testLaunches.SequenceEqual(new[]{expected}),"dry-run "+prompt+" -> "+(observedLaunch?.Arg??"no matching call"));
        }
    }
}
