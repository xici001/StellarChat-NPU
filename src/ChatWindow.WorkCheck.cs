using System.Windows.Controls;
using System.IO.Compression;
namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyWork(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="sync-check")throw new InvalidOperationException();
        static bool Fails(Action test){
            try{test();return false;}catch(InvalidOperationException){return true;}
        }
        var now=new DateTime(2026,12,25,17,20,0);
        var r=WorkSchedule.Parse("明天上午九点提醒我交周报",now);
        check(r.Title=="交周报"&&r.Due==now.Date.AddDays(1).AddHours(9),"work tomorrow");
        check(WorkSchedule.Parse("半小时后提醒我喝水",now).Due==now.AddMinutes(30),"work relative reminder");
        check(WorkSchedule.Parse("工作日下午三点半 休息",now).Due==now.Date.AddDays(3).AddHours(15.5),"work next weekday");
        check(WorkSchedule.Parse("每周五下午三点 例会",now).Due==now.Date.AddDays(7).AddHours(15),"work weekly reminder");
        check(Fails(()=>WorkSchedule.Parse("今天3点 提交",now))&&Fails(()=>WorkSchedule.Parse("明天25:10 错误",now)),"work invalid time rejected");
        check(WorkRequest.Parse("明早九点提醒我交周报")?.Verb=="提醒"&&WorkRequest.Parse("帮我加个待办 去银行")?.Arg=="去银行"&&
            WorkRequest.Parse("说说提醒我这几个字是什么意思")==null&&WorkRequest.Parse("帮我读取文件 讨论.docx")?.Arg=="讨论.docx","work natural requests");
        check(Fails(()=>WorkRequest.Proposal("""{"Verb":"委托","Arg":"no"}"""))&&Fails(()=>WorkRequest.Proposal("{}"))&&
            WorkRequest.Proposal("""{"verb":"找文件","arg":"*.xlsx"}""").Arg=="*.xlsx","work constrained model actions");
        var role=Guid.NewGuid().ToString("N");
        var list=new WorkTasks(role);
        var once=list.Add(new[]{"开会"},now)[0];
        list.Add(new[]{"休息"},now,Repeat.Workdays);
        list=new WorkTasks(role);
        check(list.Due(now).Count==2&&list.Due(now).Count==0&&list.List().Single(t=>t.Id!=once).Due==now.AddDays(3),"work restart, deduplication and repeats");
        check(!new WorkTasks(opt.Selected).Change(once,"删除")&&list.Change(once,"稍后",now.AddMinutes(10))&&list.Due(now).Count==0&&list.Due(now.AddMinutes(10)).Count==1,"work role isolation and snooze");
        check(list.Change(once,"完成")&&list.List(true).Single().Id==once&&list.Change(once,"恢复")&&list.Change(once,"删除"),"work finish, restore and remove");
        check(RequiresReview(WorkPermission.Ask,false,false)&&!RequiresReview(WorkPermission.Workspace,false,false)&&
            RequiresReview(WorkPermission.Workspace,true,false)&&!RequiresReview(WorkPermission.Full,true,false)&&!RequiresReview(WorkPermission.Full,false,true),"work permission matrix and voice review");
        string root=Paths.D("sandbox-"+role);
        Directory.CreateDirectory(root);
        var ws=new Workspace(root,WorkPermission.Workspace);
        check(Fails(()=>ws.Resolve(@"..\outside.md",true))&&Fails(()=>ws.Resolve(@"C:\other.txt",true))&&
            Fails(()=>ws.Resolve("a.txt:hidden.txt",true))&&Fails(()=>ws.Resolve("job.cmd",true))&&Fails(()=>ws.Resolve("CON.txt",true)),"work path and type restrictions");
        check(new Workspace(root,WorkPermission.Full).Resolve(@"..\outside.md",true)==Paths.D("outside.md"),"work full absolute destination resolution");
        const string body="项目进度\n编号 7319，已完成初审。\n附录 <A & B>";
        ws.Write("进度.docx",body);ws.Write("work-fixture.md",body);
        check(ws.Read("进度.docx").ReplaceLineEndings("\n")==body&&ws.Read("work-fixture.md")==body,"work DOCX roundtrip and UTF-8");
        check(Fails(()=>ws.Write("进度.docx","replace"))&&ws.Read("进度.docx").Contains("7319"),"work no overwrite");
        ws.Write("备忘.md","第一期与第一期\r\n成本 380 元");
        check(Fails(()=>ws.ReplaceOnce("备忘.md","第一期","A"))&&Fails(()=>ws.ReplaceOnce("进度.docx","初审","终审")),"work refuses ambiguous edits and binary changes");
        var backup=ws.ReplaceOnce("备忘.md","380 元","420 元");
        check(ws.Read("备忘.md").EndsWith("420 元")&&ws.Read(backup).EndsWith("380 元"),"work targeted edit retains original");
        check(ws.Search("*.docx",false,life.Token).Contains("进度.docx")&&ws.Search("初审",true,life.Token).Contains("work-fixture.md"),"work search names and text");
        foreach(var ext in new[]{"xlsx","pptx"}){
            using(var zip=ZipFile.Open(Path.Combine(root,"demo."+ext),ZipArchiveMode.Create)){
                using var w=new StreamWriter(zip.CreateEntry(ext=="xlsx"?"xl/worksheets/sheet1.xml":"ppt/slides/slide1.xml").Open());
                w.Write(ext=="xlsx"?"<sheet><row><c r='B2'><v>7319</v></c></row></sheet>":"<slide><p><t>7319</t></p></slide>");
            }
            check(ws.Read("demo."+ext).Contains("7319"),"work extraction "+ext);
        }
        check(WorkRequest.Parse("你好看下\"D:\\Demo\"目录下有什么文件")==new WorkRequest("目录",@"D:\Demo")&&
            WorkRequest.Parse("帮我看看 D:\\Demo 下有哪些文件？")?.Arg==@"D:\Demo","native folder intent");
        check(ToolContract.ToPixel(999,100)==99&&DesktopTools.Keys("Ctrl+A").Length==2&&Fails(()=>DesktopTools.Keys("Win+R")),"window input constraints");
        bool speak=opt.Current.Speak;opt.Current.Speak=false;
        try{
            check(!opt.AssistantMode&&tasks==null&&!opt.WorkFiles&&desktopTarget==null&&!commandGrant&&!opt.AllowWebTools&&Permission==WorkPermission.Ask,"work opt-in defaults");
            OpenWork();UpdateLayout();
            check(CompanionPanel.IsVisible&&!AssistantPanel.IsVisible,"companion default hides work controls");
            SelectChatMode(AssistantModeButton,null);UpdateLayout();
            check(WorkPage.IsVisible&&AssistantPanel.IsVisible&&WorkPolicy.Items.Count==3&&Options.Load().AssistantMode,"work mode accessible and persisted");
            check(commandGrant&&AllowCommands.IsChecked==true&&opt.WorkFiles&&opt.WorkFolder==DefaultWorkspace&&Directory.Exists(opt.WorkFolder),"assistant creates a separate default folder and enables PowerShell");
            WorkPolicy.SelectedIndex=2;
            check(Permission==WorkPermission.Full&&WorkPolicy.SelectedIndex==2&&Review("test")&&FullMode,"full mode accepts enabled tools without dialogs");
            AllowWeb.IsChecked=true;ToggleWeb(null,null);
            ResetAgent();SaveWorkOptions();
            check(WorkPolicy.SelectedIndex==2&&FullMode&&Permission==WorkPermission.Full,"full mode survives tool changes and session resets");
            AllowWeb.IsChecked=false;ToggleWeb(null,null);
            await VerifyDesktopAccess(check);
            WorkPolicy.SelectedIndex=1;
            ResetAgent();SaveWorkOptions();
            check(WorkPolicy.SelectedIndex==1&&Permission==WorkPermission.Workspace&&!Options.Load().WorkspaceAccess,"workspace mode survives updates and resets on restart");
            WorkPolicy.SelectedIndex=0;
            WorkEntry.Text="明早九点提醒我交周报";AddWork(null,null);
            check(tasks.List().Any(t=>t.Title=="交周报"&&t.Due?.Hour==9),"work panel create reminder");
            AllowFiles.IsChecked=false;ToggleFiles(null,null);
            Dismiss(null,null);
            await Talk("/写入 禁止.txt | x",null,false);
            check(db.Recent().Last().Reply.Contains("已关闭"),"work files require opt-in");
            await Talk("/点击 500 500",null,false);
            check(db.Recent().Last().Reply==BindHelp,"mouse requires bound window");
            opt.WorkFiles=true;opt.WorkFolder=root;
            await Talk("/写入 禁止.txt | x",null,false);
            check(!File.Exists(Path.Combine(root,"禁止.txt"))&&db.Recent().Last().Reply==NotGranted,"work denied request has no side effect");
            opt.WorkspaceAccess=true;
            Directory.CreateDirectory(Path.Combine(root,"子目录"));
            File.WriteAllText(Path.Combine(root,"游戏.exe"),"not executable");
            var listing=ws.ListDirectory(life.Token);
            check(listing.Contains("子目录")&&listing.Contains("游戏.exe"),"folder lists directories and non-document files");
            check(Fails(()=>Workspace.Folder(Path.GetDirectoryName(root),root,Permission)),"folder scope");
            await Talk("/写入 结果.docx | work-fixture",null,false);
            check(ws.Read("结果.docx")=="work-fixture","work chat produces Word document");
            await Talk("/替换 备忘.md | 420 元 | 512 元",null,false);
            check(ws.Read("备忘.md").EndsWith("512 元"),"work chat edits only selected text");
            await Talk("十分钟后提醒我喝水",null,false);
            check(tasks.List().Any(t=>t.Title=="喝水"),"work chat schedules reminder");
            tasks.Add(new[]{"work-fixture"},DateTime.Now.AddMinutes(-1));
            OpenWork();fullGrant=true;
            SelectChatMode(CompanionModeButton,null);Dismiss(null,null);
            check(!Options.Load().AssistantMode&&fullGrant&&!FullMode&&!Review("disabled")&&tasks==null&&!CheckDue(),"companion pauses tools without changing session policy");
            int before=db.Recent().Count;
            await Talk("/写入 禁止.txt | x",null,false);
            check(db.Recent().Count==before&&!File.Exists(Path.Combine(root,"禁止.txt"))&&Input.Text.Contains("禁止.txt"),"companion switch suppresses work without losing draft");
            Input.Clear();ClearNotice(null,null);OpenWork();SelectChatMode(AssistantModeButton,null);Dismiss(null,null);
            check(tasks.List().Any(t=>t.Title=="喝水")&&fullGrant&&FullMode&&WorkPolicy.SelectedIndex==2,"assistant resumes the same session policy and tasks");
            fullGrant=false;UpdateWorkMode();
            check(CheckDue()&&!CheckDue()&&db.Recent().Last().Reply.Contains("work-fixture"),"work chat reminder delivered once");
            check(db.Recent(40,true).All(t=>!t.Reply.Contains("work-fixture")&&!t.User.Contains("work-fixture")),"work excluded from chat context");
            if(Environment.GetCommandLineArgs().Contains("--with-chat")){
                var proposal=await WorkModel("只输出 JSON 对象，使用 Verb 和 Arg 两个字段，查找文件时 Verb 是 找文件，Arg 是文件名。","找文件 评审.docx",new TextBlock(),life.Token,120);
                check(WorkRequest.Proposal(proposal).Verb=="找文件","work NPU structured intent");
                await Talk("/报告 新报告.docx | work-fixture.md",null,false);
                check(File.Exists(Path.Combine(root,"新报告.docx"))&&ws.Read("新报告.docx").Contains("7319"),"work NPU report preserves source number");
                if(Environment.GetCommandLineArgs().Contains("--plan-test")){
                    await Talk("/工作 先用目录工具列出工作区文件，然后读取 work-fixture.md 并告诉我里面的项目编号。",null,false);
                    var answer=db.Recent().Last().Reply;
                    check(answer.Contains("目录")&&answer.Contains("读取")&&answer.Contains("7319"),"NPU agent multi-step goal");
                }
            }
        }finally{opt.AssistantMode=opt.WorkFiles=opt.WorkspaceAccess=fullGrant=false;tasks=null;opt.WorkFolder="";opt.Current.Speak=speak;UpdateWorkMode();opt.Save();}
    }
    async Task VerifyWorkApi(Action<bool,string> check,ApiFixture fake){
        if(!preview||apiTestTransport==null)throw new InvalidOperationException();
        string root=Paths.D("api-work-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try{
            opt.WorkFiles=opt.WorkspaceAccess=true;opt.WorkFolder=root;
            File.WriteAllText(Path.Combine(root,"test.md"),"material-9817");
            int count=fake.Requests;
            await Talk("/委托 work-fixture",null,false);
            check(fake.Requests==count&&!CheckDue(),"companion mode never sends a work command to API");
            Input.Clear();ClearNotice(null,null);
            opt.AssistantMode=true;tasks=new WorkTasks(opt.Selected);
            await Talk("/整理 test.md",null,false);
            check(fake.Requests==count&&db.Recent().Last().Reply==NotGranted,"work no API transfer without consent");
            fullGrant=true;
            await VerifyReadTools(check,fake,root);
            await VerifyDesktopPlanner(check,fake);
            await VerifyLaunch(check,fake);
            fake.RejectTools=true; // Verify structured fallback for APIs without function support.
            fake.Steps.Enqueue("""{"Verb":"目录","Arg":"."}""");
            fake.Steps.Enqueue("""{"Verb":"读取","Arg":"test.md"}""");
            fake.Steps.Enqueue("""{"Verb":"答复","Arg":"material-9817"}""");
            int reviews=0;
            var result=await RunAgent(new("工作","请找出材料编号"),new TextBlock(),life.Token,(_,_)=>{reviews++;return true;});
            check(reviews==2&&fake.Steps.Count==0&&result.Contains("目录 → 读取")&&result.Contains("material-9817")&&fake.Body.Contains("material-9817"),"agent runs directory, read and answer against isolated API");
            fake.Steps.Enqueue("""{"Verb":"读取","Arg":"test.md"}""");
            result=await RunAgent(new("工作","核对材料编号"),new TextBlock(),life.Token,(_,_)=>false);
            check(result.Contains(NoShare)&&!result.Contains("material-9817")&&!fake.Body.Contains("material-9817")&&!fake.Body.Contains("api-work-"),"declined sharing leaves file contents and workspace path local");
        }finally{fake.RejectTools=false;fullGrant=opt.AssistantMode=opt.WorkFiles=opt.WorkspaceAccess=false;tasks=null;opt.WorkFolder="";UpdateWorkMode();}
    }
}
