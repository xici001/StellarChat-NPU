using System.Net.Http;
using System.Windows.Controls;

namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyAssistant(Action<bool,string> check,Action<string> log){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        string dir=Paths.D("agent-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string id=Random.Shared.Next(310000,910000).ToString();
        File.WriteAllText(Path.Combine(dir,"交接.md"),"抽查编号是 "+id+"。");
        var args=Environment.GetCommandLineArgs();
        opt.AssistantMode=opt.WorkFiles=opt.WorkspaceAccess=true;
        opt.WorkFolder=dir;opt.AllowWebTools=false;commandsDisabled=true;
        opt.Current.Speak=false;tasks=new WorkTasks(opt.Selected);
        UpdateWorkMode();
        const string question="这次抽查的编号是多少？依据是工作区的交接.md，请核实后回答。";
        check(WorkRequest.Parse(question)==null&&AssistantRequest(question).Verb=="助手","unmatched task enters agent");
        check(UseSpeech.Content.ToString().Contains("最终汇报")&&Hint.Text.Contains("任务"),"assistant controls and speech labels");
        check(ModelPath(new("读取","工作区/交接.md"),question).Arg=="交接.md"&&
            ModelPath(new("读取","工作区/交接.md"),"检查工作区/交接.md").Arg=="工作区/交接.md"&&
            ModelPath(new("写入","工作区/编号.txt | 工作区/demo"),question).Arg=="编号.txt| 工作区/demo","model workspace alias and literal subfolder precision");
        if(args.Contains("--assistant-local")){
            observeStep=step=>log("STEP "+step.Verb+" "+Paths.Clip(step.Arg,135));
            int index=Array.IndexOf(args,"--local-model");
            if(index>0){
                if(!ushort.TryParse(args[index+1],out ushort port)||port==0)throw new InvalidOperationException();
                opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[index+2],Enabled=true,Stream=true,ShareHistory=true};
            }
            fullGrant=true;
            await Talk(question,null,false);
            string first=db.Recent().Last().Reply;log(Paths.Clip(first,360));
            check(first.Contains("读取")&&ReportBody(first).Contains(id),"live model reads evidence absent from prompt");
            await Talk("麻烦把刚才的六位编号原样存为新的编号.txt，再读回来确认。",null,false);
            string second=db.Recent().Last().Reply;log(Paths.Clip(second,360));
            string result=Path.Combine(dir,"编号.txt");
            check(File.Exists(result)&&File.ReadAllText(result).Contains(id)&&second.Contains("写入")&&second.Contains("读取")&&ReportBody(second).Contains(id),
                "live model uses prior result, writes and verifies it");
            await Talk("什么是二分查找？用两句话概括即可。",null,false);
            string third=db.Recent().Last().Reply;log(Paths.Clip(third,200));
            check(!third.Contains("已调用")&&!third.Contains("\"Verb\"")&&!third.Contains("工作台")&&third.Length>10,"live model answers normally without unnecessary calls");
            return;
        }
        speech.TestPcmClock=true;
        var fake=new ApiFixture();
        using var test=new HttpClient(fake);
        apiTestTransport=test;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,ShareHistory=false};
        fullGrant=true;
        var reports=new List<string>();
        int synths=0,played=0;
        speech.Observe=(phase,offset)=>{if(phase=="synthesize")synths++;if(phase=="done")played++;};
        string atReport="";
        string VisibleResult()=>((ValueTuple<bool,TextBlock>)History.Children.OfType<Grid>().Last().Tag).Item2.Text;
        observeReport=text=>{reports.Add(text);atReport=VisibleResult();};
        const string final="已核实并保存编号，回读结果一致。";
        string details=final+"\n\x60\x60\x60txt\n"+new string('z',420)+"\n\x60\x60\x60";
        db.Commit("companion-private-519","private-note",false,false,"");
        check(!AgentRole.Contains(card.Name)&&!AssistantContext(question).Contains("private-note"),"assistant has no role or private conversation context");
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path="交接.md"})));
        fake.Calls.Enqueue(("write_file",JsonSerializer.Serialize(new{path="编号.txt",content=id})));
        fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path="编号.txt"})));
        fake.Steps.Enqueue(details);
        await Talk("这次的交接编号请帮忙核实，记到编号.txt 并复核。",null,false);
        string resultFile=Path.Combine(dir,"编号.txt");
        string full=db.Recent().Last().Reply;
        check(File.Exists(resultFile)&&File.ReadAllText(resultFile)==id&&full.Contains("目录 → 读取 → 写入 → 读取")&&ReportBody(full)==details,
            "four native functions complete and final text keeps code");
        check(VisibleResult()==details&&reading==null&&reports.Count==0&&synths==0,"muted reply has complete text and zero speech");
        var message=(StackPanel)((ValueTuple<bool,TextBlock>)History.Children.OfType<Grid>().Last().Tag).Item2.Parent;
        var workflow=message.Children.OfType<StackPanel>().Single();
        var button=(Button)workflow.Children[0];
        var section=(Border)workflow.Children[1];
        check(workflow.IsVisible&&!section.IsVisible&&((TextBlock)section.Child).Text.Contains("编号.txt"),"workflow details hidden initially");
        button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        check(section.IsVisible,"workflow expands");
        button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        check(!section.IsVisible&&VisibleResult()==details,"workflow collapses without changing the report");
        using(var body=JsonDocument.Parse(fake.Body)){
            var root=body.RootElement;
            var messages=root.GetProperty("messages");
            var names=root.GetProperty("tools").EnumerateArray().Select(t=>t.GetProperty("function").GetProperty("name").GetString()).ToArray();
            check(root.GetProperty("tool_choice").GetString()=="auto"&&messages.GetArrayLength()==10&&messages[9].GetProperty("content").GetString().Contains(id),"paired native call IDs and final observation");
            check(!names.Contains("powershell")&&!names.Contains("web_search")&&!names.Contains("mcp")&&names.Contains("write_file"),"disabled tools absent from schema");
            check(!fake.Body.Contains("companion-private-519")&&!messages[0].GetProperty("content").GetString().Contains(card.Name),"no role or companion history sent");
        }
        opt.Api.Stream=false;
        fake.Steps.Enqueue("没有共享之前的任务。");
        await Talk("上一轮的内容呢",null,false);
        check(!fake.Body.Contains("zzzzzz"),"API task history disabled");
        opt.Api.ShareHistory=true;
        fake.Steps.Enqueue("继续上一轮。");
        await Talk("还记得之前的结果吗",null,false);
        check(fake.Body.Contains("zzzzzz")&&!fake.Body.Contains("companion-private-519"),"only assistant history shared after opt-in");
        var previous=db.Recent(12,assistant:true).First(t=>t.Reply==full);
        db.RemoveMessages(new[]{new MessageKey(previous.Id,false)});
        check(!AssistantContext(question).Contains("zzzzzz")&&db.Recent(20,true).All(t=>t.Reply!="继续上一轮。"),"selective deletion and companion isolation");
        opt.Api.Stream=true;opt.Api.ShareHistory=false;opt.Current.Speak=true;
        opt.Current.Voice=Speech.HasPack?Speech.PackId:speech.Choices().First().Id;opt.Current.SpeechDevice="CPU";
        fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path="编号.txt"})));
        fake.Steps.Enqueue(details);
        await Talk(question,null,false);
        var audioTurn=db.Recent().Last().Reply;
        check(ReportBody(audioTurn)==details&&atReport!=details&&reports.SequenceEqual(new[]{final}),"one voice report with text withheld until speech starts");
        bool partial=false;
        for(int i=0;reading!=null&&i<5000;i++){
            string current=VisibleResult();
            if(current.Length>0&&current.Length<final.Length&&final.StartsWith(current))partial=true;
            await Task.Delay(20);
        }
        check(partial,"caption visibly advances with the PCM clock");
        check(played>0&&synths>0&&reading==null&&VisibleResult()==details,"caption restores the full formatted report and code");
        fake.Steps.Enqueue("这是一段停止语音后需要立即补全的汇报。");
        await Talk("测试同步停止",null,false);
        VoiceClick(null,null);
        check(reading==null&&VisibleResult()=="这是一段停止语音后需要立即补全的汇报。","turning speech off immediately restores pending text");
        opt.Current.Speak=false;fake.RejectTools=true;
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("读取","编号.txt")));
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("答复","编号为 "+id)));
        await Talk(question,null,false);
        check(db.Recent().Last().Reply.Contains(id)&&fake.Body.Contains(id)&&reports.Count==2,"structured fallback reads once without speech");
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("命令","Get-Date")));
        await Talk("系统的本地时间",null,false);
        check(db.Recent().Last().Reply.Contains("未启用"),"disabled command rejected in structured fallback");
        check(ReportSpeech(new("命令",""),"执行成功\nsecret-stdout").Contains("成功")&&!ReportSpeech(new("命令",""),"执行成功\nsecret-stdout").Contains("secret"),"raw command output never narrated");
        check(ReportSpeech(null,"已调用  ·  目录 → 读取\n\n"+details)==final&&ReportSpeech(null,NotGranted)==""&&ReportSpeech(null,NoShare)=="","no trace, code or declined operation in speech");
        check(ReportSpeech(null,"已完成（共 3 项）。\nC:\\hidden\\data.txt\nhttps://example.invalid/x")=="已完成（共 3 项）。","normal parentheses kept, paths and URLs omitted");
        check(ReportSpeech(null,"共 \x60"+"1234\x60 条。").Contains("1234"),"inline counts survive speech formatting");
        check(ReportSpeech(null,"共 \x60"+"12\x60 条，完成 \x60"+"10\x60 条。")=="共 12 条，完成 10 条。","separate inline counts retain surrounding prose");
        int requests=fake.Requests;
        await Talk("主动互动",null,true);
        check(requests==fake.Requests,"proactive companion turns paused while working");
        int count=db.Recent().Count;
        opt.Api.ShareHistory=true;
        NewTaskClick(null,null);
        check(db.Recent().Count==count&&AssistantContext(question)==""&&FullMode,"new task clears context, preserves transcript and permission");
        apiTestTransport=null;
    }
}
