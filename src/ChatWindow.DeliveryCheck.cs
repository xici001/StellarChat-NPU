using System.Net.Http;
namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyDelivery(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        var fake=new ApiFixture();using var transport=new HttpClient(fake);apiTestTransport=transport;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,ShareHistory=true,Stream=true};
        opt.AssistantMode=opt.WorkFiles=fullGrant=true;commandsDisabled=false;
        opt.Current.Speak=false;tasks=new WorkTasks(opt.Selected);
        string project=Paths.D("示例工程"),output=Paths.D("空白交付目录");
        Directory.CreateDirectory(project);Directory.CreateDirectory(output);opt.WorkFolder=output;
        UpdateWorkMode();SetStatus();Reload();
        File.WriteAllText(Path.Combine(project,"README.md"),"演示编号 4999，模块 sample_module。只显示编号，无需联网。");
        string original="\""+project+"\"分析这个项目";
        string goal="那你再\""+output+"\"目录下帮我写一个能显示演示项目4999端口编号的exe程序";
        string Prompt(int i=1){
            using var data=JsonDocument.Parse(fake.Body);
            return data.RootElement.GetProperty("messages")[i].GetProperty("content").GetString();
        }
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.PauseAt=2;
        var running=Talk(original,null,false);
        await fake.Paused.Task.WaitAsync(TimeSpan.FromSeconds(6));
        check(!fake.Body.Contains("write_file")&&!fake.Body.Contains("powershell"),"initial project analysis offers read tools only");
        InvokeTest(Send);await running.WaitAsync(TimeSpan.FromSeconds(4));
        check(db.Paused()?.Steps.Single().Verb=="目录","paused after authorized project listing");
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Calls.Enqueue(("read_file","{\"path\":\"README.md\"}"));
        fake.Steps.Enqueue(new string('甲',800)+"\n| sample_module/ | 4999 | 演示编号 |\n"+new string('乙',880));
        await Talk("继续",null,false);
        var report=db.Recent().Last();
        check(report.Reply.Contains("复用目录 → 读取")&&fake.Body.Contains("README.md")&&db.Paused()==null,"continuation reuses approved listing without a second directory access");
        check(OriginalQuestion(report)==original&&AssistantContext(goal).Contains("sample_module/"),"continued turn resolves source question and selects relevant row from long report");
        string lookup=ContextBudget.TaskSummary("| first | 14999 |\n| second | 4999 | 演示 |\n"+new string('甲',970),goal,220);
        check(lookup.StartsWith("| second |")&&lookup.Length<=220,"port matching respects number boundaries and context limit");
        opt.Api.ShareHistory=false;
        check(AssistantContext(goal)=="","disabled sharing does not send project details");
        opt.Api.ShareHistory=true;
        check(AssistantRequest(goal)==new WorkRequest("助手",goal)&&WorkRequest.FileTask(goal),"destination directory does not force read-only listing");
        const string source="public class Demo { public static void Main() { System.Console.WriteLine(4999); } }";
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Calls.Enqueue(("write_file",JsonSerializer.Serialize(new{path="Demo.cs",content=source})));
        string compiler=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        bool build=File.Exists(compiler);
        string command=build?"& '"+compiler+"' /nologo /out:Demo.exe Demo.cs; if ($LASTEXITCODE -ne 0) {throw 'build failed'}; (Get-Item Demo.exe).Length":"(Get-Item Demo.cs).Length";
        fake.Calls.Enqueue(("powershell",JsonSerializer.Serialize(new{command})));
        fake.Steps.Enqueue("已完成示例文件核对。");
        await Talk(goal,null,false);
        string answer=db.Recent().Last().Reply;
        check(fake.Body.Contains("write_file")&&fake.Body.Contains("powershell")&&Prompt().Contains("示例工程")&&
            Prompt().Contains("sample_module/")&&Prompt().Contains(goal),"follow-up contains original project reference, matching module and enabled write/build tools");
        check(answer.Contains("目录 → 写入 → 命令")&&File.ReadAllText(Path.Combine(output,"Demo.cs"))==source&&
            !File.Exists(Path.Combine(project,"Demo.cs"))&&opt.WorkFolder==output,"actual source saved to selected destination, original project unchanged");
        if(build)check(System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(output,"Demo.exe")).Name=="Demo","compiled offline demo is a valid .NET EXE, not launched");
        var ws=new Workspace(output,WorkPermission.Workspace);
        string backup=ws.ReplaceOnce("Demo.cs","4999","1234");
        check(File.ReadAllText(backup)==source&&ws.Read("Demo.cs").Contains("1234")&&Directory.GetFiles(output,"*.cs").Length==1,"source edit creates a non-compiling backup");
        static bool Rejected(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
        check(Rejected(()=>ws.Write("Demo.cs","overwrite"))&&Rejected(()=>ws.Write("text.exe","x"))&&
              Rejected(()=>ws.Write("action.cmd","x"))&&Rejected(()=>ws.Write(@"..\escape.cs","x")),"binary, shell script, overwrite and traversal restrictions preserved");
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Steps.Enqueue("我只有只读工具，没有写入或执行命令的能力。");
        fake.Steps.Enqueue("当前可用写入与命令工具。");
        await Talk(goal,null,false);
        check(Prompt(0).Contains("核对本轮实际工具")&&db.Recent().Last().Reply.Contains("当前可用写入"),"recheck contradictory read-only claim once");
        commandsDisabled=true;opt.WorkFiles=false;
        fake.Steps.Enqueue("文件和命令工具没有开启。");
        await Talk(goal,null,false);
        check(!fake.Body.Contains("write_file")&&!fake.Body.Contains("powershell")&&Prompt(0).Contains("文件工具已关闭"),"disabled tools remain unavailable");
        commandsDisabled=false;opt.WorkFiles=true;
        fake.RejectTools=true;fake.Steps.Enqueue("""{"Verb":"写入","Arg":"Fallback.cs","Content":"class Fallback {}"}""");
        fake.Steps.Enqueue("""{"Verb":"答复","Arg":"已写入。"}""");
        await Talk(goal,null,false);
        check(File.Exists(Path.Combine(output,"Fallback.cs"))&&Prompt().Contains("命令工具已启用"),"structured planner receives file task with actual capabilities");
        db.RemoveMessages(new[]{new MessageKey(report.Id-1,true)});
        check(OriginalQuestion(report)=="继续","deleted origin cannot be restored from continued answer");
        apiTestTransport=null;
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"--local-model");
        if(index>0){
            if(!ushort.TryParse(args[index+1],out ushort port)||port==0)throw new InvalidOperationException();
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[index+2],Enabled=true,Stream=true};
            // The loopback model receives only a synthetic goal and a simulated
            // directory result. Inspect its plan without running any proposal.
            string test=@"那你再""D:\Demo""目录下帮我写一个显示本地演示编号的 exe 程序。用 C#，先新建 Demo.cs。";
            opt.WorkFolder=@"D:\Demo";
            var previous=new List<ModelTools.Exchange>{new("demo_list","list_directory","{\"path\":\".\"}","空目录，0 个文件夹，0 个文件。")};
            var plan=new List<string>();bool proposed=false;
            for(int i=0;i<4&&!proposed;i++){
                var probe=new ModelTools(AgentTools(false,false),true){Previous=previous};
                await ModelApi.Send(opt.Api,new(){
                    new("system",AgentSystem+"\n使用接口的函数调用。\n"+AvailableTools(false)+FileTaskGuide(test)),
                    new("user","上一轮的项目说明中本地演示编号为 7359。\n当前任务\n"+test)
                },null,life.Token,tools:probe,thinking:false);
                if(!probe.HasCall){plan.Add("答复");break;}
                foreach(var action in probe.FinishBatch()){
                    var r=action.Request;plan.Add(r.Verb);
                    if(r.Verb is "写入" or "命令"&&r.Arg.Contains("7359")&&r.Arg.Contains("Demo.cs",StringComparison.OrdinalIgnoreCase))
                        proposed=true;
                    string sample=r.Verb switch{
                        "目录"=>"空目录，0 个文件夹，0 个文件。",
                        "命令"=>"此为模拟环境，已确认 C# 编译器 csc 可用。请优先使用写入工具生成 Demo.cs。",
                        _=>"模拟目录内暂无任何文件。"
                    };
                    previous.Add(action.Call with {Result=sample});
                }
            }
            check(proposed,"local model proposed source with project identifier, no generated action executed. Plan "+string.Join(" > ",plan));
        }
    }
}
