using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Aemeath;
internal partial class ChatWindow {
    const string BrowserQuestion="打开我的google浏览器,看看现在在什么界面";
    async Task VerifyRepairs(Action<bool,string> check,Action<string> log){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        var argv=Environment.GetCommandLineArgs();
        opt.AssistantMode=opt.WorkFiles=fullGrant=true;opt.Current.Speak=false;
        commandsDisabled=true;opt.AllowWebTools=false;tasks=new WorkTasks(opt.Selected);
        string dir=Paths.D("隔离工作区");Directory.CreateDirectory(dir);opt.WorkFolder=dir;
        var fake=new ApiFixture();using var test=new HttpClient(fake);
        int model=Array.IndexOf(argv,"--local-model");
        bool live=model>0;
        if(live){
            if(!ushort.TryParse(argv[model+1],out ushort port)||port==0)throw new InvalidOperationException();
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=argv[model+2],Enabled=true,AllowImage=true,Stream=true};
        }else{
            apiTestTransport=test;
            opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,AllowImage=true};
        }
        if(!live&&argv.Contains("--capture-fixture")){
            var fixture=new Window{Width=470,Height=260,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,
                Left=SystemParameters.WorkArea.Right-485,Top=SystemParameters.WorkArea.Bottom-275,Background=Brushes.White,
                Content=new Border{Background=Brushes.SteelBlue,Margin=new Thickness(35),
                    Child=new TextBlock{FontSize=32,Text="StellarChat 7359",VerticalAlignment=VerticalAlignment.Center,
                        HorizontalAlignment=HorizontalAlignment.Center,Foreground=Brushes.White}}};
            fixture.Show();
            try{
                await Task.Delay(300);
                byte[] data=await WindowCapture.Read(new WindowInteropHelper(fixture).Handle,life.Token);
                using var image=new System.Drawing.Bitmap(new MemoryStream(data));
                var corner=image.GetPixel(10,10);var center=image.GetPixel(image.Width/3,image.Height/3);
                log("fixture "+image.Width+" × "+image.Height+"  "+corner+" / "+center);
                check(corner.R>210&&center.B>center.R+45,"one isolated window captured, expected background and foreground colors");
            }finally{fixture.Close();}
        }
        var want=new WorkRequest("打开并查看","Chrome");
        foreach(string text in new[]{BrowserQuestion,"打开我的 Google Chrome 浏览器，看看现在是什么页面","打开谷歌浏览器然后看下当前界面","打开 Chrome 并看看现在是什么界面","打开Chrome看看现在是什么页面","打开我的Google浏览器，截屏看看，不要操作"}){
            check(AssistantRequest(text)==want,"view route "+text);
        }
        check(AssistantRequest("看看我的Google浏览器现在是什么界面")==new WorkRequest("看窗口","Chrome"),"inspect an existing window only");
        check(AssistantRequest("帮我截屏查看我的Google浏览器窗口")==new WorkRequest("看窗口","Chrome"),"explicit named capture without launch");
        check(WorkRequest.Parse("请打开我的google浏览器")==new WorkRequest("打开应用","Chrome")&&
            WorkRequest.Parse("打开我的世界")?.Arg=="我的世界","plain browser and proper noun");
        check(WorkRequest.WindowRequest("打开Chrome，不要截图")==null&&WorkRequest.WindowRequest("打开谷歌浏览器，看看密码")==null&&
            WorkRequest.WindowRequest("打开Chrome并输入文字")==null,"no implied capture or mixed controls");
        check(AssistantRequest("只打开我的Google浏览器，不要操作")==new WorkRequest("打开应用","Chrome")&&
              AssistantRequest("不要打开Chrome")?.Launch!=true,"launch-only positive request and negation");
        check(!ConsistentWithFrame("当前页面是模型配置界面","今日安排 天文社 北楼 406 电影社 礼堂")&&
               ConsistentWithFrame("画面上写着今日安排","今日安排 天文社 北楼 406 电影社 礼堂"),"reject unsupported description of text-rich window");
        const string chrome=@"C:\Demo\Chrome\Application\chrome.exe";
        appNames=new AppCatalog();appNames.Add("Google Chrome",chrome);
        testTargets.Add(FakeWindow(8,"chrome",chrome,"Synthetic page"));
        if(argv.Contains("--catalog-check")){
            var real=await Task.Run(AppCatalog.Scan);
            var actual=real.Resolve("我的google浏览器",new(),true);
            check(actual.Length==1&&AppCatalog.LocalExe(actual.Single())&&Path.GetFileName(actual.Single()).Equals("chrome.exe",StringComparison.OrdinalIgnoreCase),"locally installed Chrome resolved, never launched");
        }
        if(!live)fake.Calls.Enqueue(("launch_application","{\"name\":\"Google Chrome\"}"));
        await Talk("打开我的google浏览器",null,false);
        check(testLaunches.SequenceEqual(new[]{chrome})&&allowedApps.Count==0&&desktopTarget==null&&!commandGrant,"plain launch without control, command or application grants");
        int captures=0;
        testWindowFrame=t=>{captures++;return t.Executable==chrome?Test.Sample():null;};
        if(!live){
            fake.Calls.Enqueue(("open_and_view_window","{\"name\":\"Chrome\"}"));
            fake.Steps.Enqueue("测试画面显示今日安排和天文社。");
        }
        await Talk(BrowserQuestion,null,false);
        var answer=db.Recent().Last().Reply;log(Paths.Clip(answer,180));
        check(captures==1&&testLaunches.SequenceEqual(new[]{chrome,chrome})&&allowedApps.Count==0&&testInputs.Count==0&&desktopTarget==null,"open and capture one isolated window without mouse rights");
        check(live?answer.Contains("天文")||answer.Contains("教室")||answer.Contains("课表")||answer.Contains("社团"):fake.Body.Contains("image_url")&&answer.Contains("测试画面"),"image received and analyzed");
        if(!live){
            fake.Calls.Enqueue(("view_window","{\"name\":\"Edge\"}"));
            await Talk("看看Chrome现在是什么界面",null,false);
            check(captures==1&&testInputs.Count==0,"wrong model-specified target cannot be viewed");
            fake.Calls.Enqueue(("view_window","{\"name\":\"Chrome\"}"));
            opt.Api.AllowImage=false;
            await Talk("看看Chrome现在是什么界面",null,false);
            check(captures==1&&db.Recent().Last().Reply.Contains("没有截屏"),"API image switch blocks capture");
            opt.Api.AllowImage=true;
            fake.Calls.Enqueue(("view_window","{\"name\":\"Chrome\"}"));
            testTargets.Add(FakeWindow(9,"chrome",chrome,"Synthetic second window"));
            await Talk("看看Chrome现在是什么界面",null,false);
            check(captures==1&&db.Recent().Last().Reply.Contains("多个窗口"),"ambiguous window does not capture");
            check(SelectForLaunch(testTargets,true)==testTargets[0],"open-only prefers first restored instance of the verified executable");
            ShowWindows(testTargets.ToList(),false);DesktopPicker.SelectedIndex=1;
            check(SelectForLaunch(testTargets,true)==testTargets[1],"picker preference works without granting input");
            bool matched=false;
            testWindowFrame=t=>{matched=t.SameInstance(testTargets[1]);return Test.Sample();};
            fake.Calls.Enqueue(("view_window","{\"name\":\"Chrome\"}"));
            fake.Steps.Enqueue("这是今日安排和天文社的测试画面。");
            await Talk("看看Chrome现在是什么界面",null,false);
            check(matched&&allowedApps.Count==0&&testInputs.Count==0&&desktopTarget==null,"named screenshot follows the selected window without any input grants");
            ShowWindows(new(),false);
        }
        testWindowFrame=null;testTargets.Clear();testLaunches.Clear();
        string root=Paths.D("服务器维护");Directory.CreateDirectory(root);
        const string id="STAR7359";
        File.WriteAllText(Path.Combine(dir,"README.md"),"WRONG_MARKER");
        string[] files={"README.md","main.py","api.py","storage.py","views.py","checks.py"};
        File.WriteAllText(Path.Combine(root,files[0]),"# 星桥 "+id+"\n本项目用于分析本地服务器的维护日志。main.py 读取日志并调用 checks.py 核对异常，views.py 输出报告。没有远程访问。");
        foreach(string file in files.Skip(1))File.WriteAllText(Path.Combine(root,file),"# 星桥 "+id+" 日志分析原型\n# "+file);
        string input="\""+root+"\"分析一下这个项目";
        check(AnalysisRoot(input)==root&&AnalysisRoot(root+" 分析一下这个项目")==root&&AnalysisRoot(input+"并修改代码")==null,"explicit read-only project scope");
        bool blocked=false;
        try{ProjectRead(new("读取",@"..\外部文件.md"),root);}
        catch(InvalidOperationException){blocked=true;}
        check(blocked,"project traversal rejected");
        if(!live){
            fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
            foreach(string file in files)fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path=file})));
            fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path=Path.Combine(root,"README.md")})));
            fake.Steps.Enqueue("项目星桥 "+id+" 用于分析本地服务器维护日志。");
        }
        await Talk(input,null,false);
        var result=db.Recent().Last().Reply;log(Paths.Clip(result,370));
        check(result.Contains("读取")&&!result.Contains("阻止重复")&&
            (ReportBody(result).Contains(id)||live&&ReportBody(result).Contains("星桥"))&&opt.WorkFolder==dir,"project answer grounded in selected folder and workspace unchanged");
        if(!live)check(!fake.Body.Contains("WRONG_MARKER")&&fake.Body.Contains(id)&&!fake.Body.Contains("\"tools\"")&&
            result.Split("README.md").Length==2&&fake.Calls.Count==0,"six files read once, repeated path ends with evidence-only summary");
        if(!live)await VerifyBatchRecovery(check,fake,root,input);
        var history=new TextBlock();
        check(SplitSteps(history,"已调用  ·  目录 → 读取\n\n完整报告")=="完整报告"&&
              ((string)history.GetValue(StepsProperty)).Contains("02    读取"),"legacy workflow collapses separately");
        apiTestTransport=null;
    }
    async Task VerifyBatchRecovery(Action<bool,string> check,ApiFixture fake,string root,string input){
        var log=Path.Combine(root,"sample.txt");
        File.WriteAllLines(log,Enumerable.Range(1,901).Select(n=>n==901?"FINAL_PAGE_7163":"Line "+n+"  "+new string('T',36)));
        var space=new Workspace(root,WorkPermission.Workspace);
        check(space.ReadPage("sample.txt",1,2,life.Token).Contains("offset=3")&&
            space.ReadPage("sample.txt",901,1,life.Token).Contains("901  FINAL_PAGE_7163"),"line paging beyond the first 24k characters");
        check(space.Search("FINAL_PAGE_7163",true,life.Token).Contains("sample.txt  ·  第 901 行"),"search reports a line beyond the 24k preview");
        foreach(bool streaming in new[]{true,false}){
            opt.Api.Stream=streaming;
            fake.Batches.Enqueue(new[]{
                ("read_file","{\"path\":\"sample.txt\",\"limit\":2}"),
                ("read_file","{\"path\":\"README.md\"}"),
                ("read_file","{\"path\":\"sample.txt\",\"offset\":901,\"limit\":1}")});
            fake.Steps.Enqueue("已查到 FINAL_PAGE_7163。");
            int count=fake.Requests;
            await Talk(input,null,false);
            var reply=db.Recent().Last().Reply;
            using var json=JsonDocument.Parse(fake.Body);
            var messages=json.RootElement.GetProperty("messages");
            check(fake.Requests==count+2&&messages.GetArrayLength()==6&&messages[2].GetProperty("tool_calls").GetArrayLength()==3&&
                messages[3].GetProperty("content").GetString().Contains("offset=3")&&
                messages[4].GetProperty("content").GetString().Contains("STAR7359")&&
                messages[5].GetProperty("content").GetString().Contains("FINAL_PAGE_7163")&&reply.Contains("第 901 行起"),
                "three batched reads retain order and IDs, stream="+streaming);
        }
        opt.Api.Stream=true;
        fake.Calls.Enqueue(("read_file","{\"path\":\"missing.md\"}"));
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Calls.Enqueue(("read_file","{\"path\":\"README.md\"}"));
        fake.Steps.Enqueue("已改用 README.md 分析，编号 STAR7359。");
        await Talk(input,null,false);
        check(fake.Body.Contains("FILE_NOT_FOUND")&&fake.Body.Contains("STAR7359")&&
            db.Recent().Last().Reply.Contains("读取（未完成） → 目录 → 读取"),"recoverable tool errors are returned to the model");
        string target=Path.Combine(opt.WorkFolder,"rejected.txt");
        fake.Batches.Enqueue(new[]{("list_directory","{\"path\":\".\"}"),
            ("write_file","{\"path\":\"rejected.txt\",\"content\":\"ignored\"}")});
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Steps.Enqueue("已核实。");
        int attempts=fake.Requests;
        await Talk("帮我检查现有的本地资料情况。",null,false);
        string result=db.Recent().Last().Reply;
        check(attempts+3==fake.Requests&&!File.Exists(target)&&result.Contains("已调用  ·  目录\n")&&!result.Contains("写入")&&!result.Contains("目录 →"),
            "no partial execution for mixed batches, one corrected read");
        fake.Calls.Enqueue(("read_file","{\"path\":\"sample.txt\",\"offset\":-1}"));
        fake.Calls.Enqueue(("read_file","{\"path\":\"sample.txt\",\"offset\":901}"));
        fake.Steps.Enqueue("完成。");
        await Talk(input,null,false);
        check(fake.Body.Contains("FINAL_PAGE_7163")&&!db.Recent().Last().Reply.Contains("读取 →"),"invalid page rejected and corrected");
        fake.Steps.Enqueue("我不能分析本机项目。");
        fake.Steps.Enqueue("没有获取文件。");
        await Talk(input,null,false);
        check(db.Recent().Last().Reply.Contains("未取得项目资料"),"refuse unsupported conclusions when the model did not call a tool");
    }
}
