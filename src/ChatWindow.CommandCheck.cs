using System.Net.Http;
using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyCommandReport(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        var fake=new ApiFixture();using var transport=new HttpClient(fake);apiTestTransport=transport;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,ShareHistory=false};
        opt.AssistantMode=opt.WorkFiles=fullGrant=true;commandsDisabled=false;
        opt.Current.Speak=false;tasks=new WorkTasks(opt.Selected);
        var dir=opt.WorkFolder=Paths.D("命令测试");Directory.CreateDirectory(dir);
        UpdateWorkMode();SetStatus();Reload();
        void QueueCommand(string command)=>fake.Calls.Enqueue(("powershell",JsonSerializer.Serialize(new{command})));
        const string goal="PowerShell 汇总示例记录";
        File.WriteAllText(Path.Combine(dir,"fixture.txt"),"bash: -c: line 1: syntax error near unexpected token ( private-error-481");
        const string fail="[Console]::Error.WriteLine((Get-Content -Raw fixture.txt)); exit 1";
        string CommandProblem(string text)=>CommandFailure.Parse(text)?.Description;
        const string sample="示例 (甲|乙) \"abc\"";
        var echo=await LocalProcess.Shell(dir,"Write-Output '"+sample+"'",life.Token);
        check(echo.StartsWith("执行成功")&&echo.Contains(sample),"PowerShell receives quotes, parentheses, pipe and Unicode");
        check(CommandProblem(echo)==null&&CommandProblem(NotGranted)==null,"success and denials are not command errors");
        check(CommandProblem("工作台 · 退出码 1\r\nbash: -c: line 1: syntax error near unexpected token (").Contains("语法错误"),"shell parser failure recognized");
        check(CommandProblem("工作台 · 退出码 255\nPermission denied").Contains("访问被拒绝")&&
              CommandProblem("工作台 · 退出码 2\nother error").Contains("退出码 2"),"access failure distinct from generic non-zero exit");
        check(CommandProblem("工作台 · 工具响应超时，已停止。").Contains("待核实"),"timeout never implies that no changes occurred");
        foreach(string err in new[]{"Permission denied\nbash: syntax error","Authentication failed","timed out","unclassified"})
            check(CommandFailure.Parse("工作台 · 退出码 1\n"+err).Advice==null,"no automated retry on denial, timeout or unknown effects");
        foreach(string err in new[]{"ParserError","ParameterBindingException","command not found","No such file or directory"})
            check(CommandFailure.Parse("工作台 · 退出码 1\n"+err).Advice!=null,"recoverable diagnostic "+err);
        var diagnostic=CommandFailure.Parse("工作台 · 退出码 1\nprivate.cs(12,5): error CS1002: private message");
        check(diagnostic.Feedback.Contains("CS1002")&&diagnostic.Feedback.Contains("12")&&!diagnostic.Feedback.Contains("private"),
            "compiler line number and diagnostic code without source or message");
        const string filter="bash -c 'echo one | sed -E s/(one)/two/'";
        check(FragileShellFilter(filter)&&!FragileShellFilter("Write-Output 'a | sed s/(x)/'")&&
              !FragileShellFilter("bash --version"),"recognize only nested filter proposals");
        QueueCommand("Write-Output 'sample-a-974'");
        QueueCommand("Write-Output 'sample-b-576'");
        QueueCommand(fail);
        fake.Steps.Enqueue("已核实两条示例记录，最后一步未核实。");
        await Talk(goal,null,false);
        var answer=db.Recent().Last().Reply;
        var report=ReportBody(answer);
        check(answer.Contains("命令 → 命令 → 命令（失败）")&&report.Contains("第 3 步")&&report.Contains("语法错误")&&
              report.Contains("已核实两条")&&!answer.Contains("private-error-481"),"two completed steps and one failed step retained with partial summary");
        using(var data=JsonDocument.Parse(fake.Body)){
            check(data.RootElement.TryGetProperty("tools",out _)&&fake.Requests==4&&fake.Body.Contains("sample-a-974")&&
                  fake.Body.Contains("sample-b-576")&&!fake.Body.Contains("private-error-481")&&fake.Body.Contains("shell_syntax")&&
                  !fake.Body.Contains("write_file"),"planning retains evidence and the matched sanitized error, not raw stderr");
        }
        var view=new TextBlock();
        check(SplitSteps(view,answer)==report&&((string)view.GetValue(StepsProperty)).Contains("03    命令    Shell"),"failed step visible on history reload");
        int count=fake.Requests;
        QueueCommand(fail);
        QueueCommand("Write-Output 'fixed-first-792'");
        fake.Steps.Enqueue("第一步已改正，完成。");
        await Talk(goal,null,false);
        var first=db.Recent().Last().Reply;
        check(fake.Requests==count+3&&first.Contains("失败")&&first.Contains("调整后")&&fake.Body.Contains("fixed-first-792")&&
              !fake.Body.Contains("private-error-481")&&ReportBody(first)=="第一步已改正，完成。","first error -> fresh tool result -> final answer");
        count=fake.Requests;
        QueueCommand("Write-Output 'before-321'");
        QueueCommand(fail);
        QueueCommand("Write-Output 'after-812'");
        QueueCommand("Write-Output 'verified-783'");
        fake.Steps.Enqueue("核对完成。");
        await Talk(goal,null,false);
        var result=db.Recent().Last().Reply;
        check(fake.Requests==count+5&&fake.Body.Contains("before-321")&&fake.Body.Contains("shell_syntax")&&
              fake.Body.Contains("after-812")&&fake.Body.Contains("verified-783")&&result.Contains("命令（失败） → 命令（调整后） → 命令")&&
              ReportBody(result)=="核对完成。","middle failure corrected and verification executed within same turn");
        count=fake.Requests;
        QueueCommand("Write-Output (");
        QueueCommand("Write-Output 'parser-fixed-496'");
        fake.Steps.Enqueue("本机语法已改正。");
        await Talk(goal,null,false);
        check(fake.Requests==count+3&&fake.Body.Contains("powershell_syntax")&&fake.Body.Contains("parser-fixed-496"),
              "actual Windows PowerShell parser error corrected using a different command");
        count=fake.Requests;
        QueueCommand(fail);QueueCommand(fail);QueueCommand("Write-Output 'changed-495'");
        fake.Steps.Enqueue("已更换方法。");
        await Talk(goal,null,false);
        var retry=db.Recent().Last().Reply;
        check(fake.Requests==count+4&&fake.Body.Contains("changed-495")&&retry.Contains("命令（失败） → 命令（调整后）")&&
              !retry.Contains("失败） → 命令（失败"),"duplicate rejected without dispatch and planner can change course");
        count=fake.Requests;
        for(int i=0;i<4;i++)QueueCommand(fail);
        await Talk(goal,null,false);
        check(fake.Requests==count+4&&db.Recent().Last().Reply.Contains("连续三次拦截"),"repetition circuit breaker");
        count=fake.Requests;
        for(int i=0;i<3;i++)QueueCommand(fail+" # variation "+i);
        await Talk(goal,null,false);
        check(fake.Requests==count+3&&db.Recent().Last().Reply.Contains("连续三次命令失败"),"bounded failure count with changed inputs");
        count=fake.Requests;
        QueueCommand("Write-Output 'evidence-397'");
        fake.Calls.Enqueue(("powershell","{\"command\":123}"));
        fake.Calls.Enqueue(("powershell","{\"command\":123}"));
        fake.Steps.Enqueue("核实到示例编号 397。");
        await Talk(goal,null,false);
        check(fake.Requests==count+4&&fake.Body.Contains("evidence-397")&&!fake.Body.Contains("\"tools\"")&&
            db.Recent().Last().Reply.Contains("核实到示例编号 397"),"malformed plan after success still returns verified evidence without replay");
        count=fake.Requests;
        QueueCommand("[Console]::Error.WriteLine('Permission denied'); exit 1");
        await Talk(goal,null,false);
        check(fake.Requests==count+1&&db.Recent().Last().Reply.Contains("访问被拒绝"),"no replan after permission denial");
        count=fake.Requests;
        QueueCommand(fail);
        bool sanitized=false;
        var refused=await RunAgent(new("助手",goal),new TextBlock(),life.Token,(s,_)=>{
            sanitized=s.Contains("shell_syntax")&&!s.Contains("private-error-481");return false;
        });
        check(fake.Requests==count+1&&sanitized&&ReportBody(refused)==NoShare,"no model call after declining diagnostic sharing");
        count=fake.Requests;
        QueueCommand(fail);QueueCommand("Set-Content unexpected.txt test");
        await Talk(goal,null,false);
        check(fake.Requests==count+2&&!File.Exists(Path.Combine(dir,"unexpected.txt"))&&ReportBody(db.Recent().Last().Reply)==NotGranted,
              "an attempted change after a failed query still requires review");
        count=fake.Requests;
        QueueCommand("Write-Output 'record-879'");
        QueueCommand(filter);
        fake.Steps.Enqueue("示例记录已足够。");
        await Talk(goal,null,false);
        check(fake.Requests==count+3&&fake.Body.Contains("record-879")&&!fake.Body.Contains("sed -E")&&
              ReportBody(db.Recent().Last().Reply)=="示例记录已足够。","generated formatting pipeline skipped before execution");
        count=fake.Requests;
        QueueCommand("Write-Output 'example-572'");
        QueueCommand(filter);QueueCommand(filter);
        fake.Steps.Enqueue("已核实示例编号 572。");
        await Talk(goal,null,false);
        var repeated=db.Recent().Last().Reply;
        check(fake.Requests==count+4&&repeated.Contains("已跳过")&&repeated.Contains("572")&&
              !repeated.Contains("命令 →")&&!fake.Body.Contains("sed -E"),"repeated unexecuted proposal ends with available evidence");
        count=fake.Requests;
        QueueCommand("Write-Output 'private-record-666'");
        var blocked=await RunAgent(new("助手",goal),new TextBlock(),life.Token,(_,_)=>false);
        check(ReportBody(blocked)==NoShare&&fake.Requests==count+1&&!fake.Body.Contains("private-record-666"),"sharing refusal still stops the planner");
        count=fake.Requests;
        var direct=await RunWork(new("命令",fail),new TextBlock(),life.Token);
        check(direct.StartsWith("工作台 · 退出码 1")&&direct.Contains("private-error-481")&&fake.Requests==count,
              "manual command mode preserves diagnostic output locally");
        fake.RejectTools=true;
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("命令",fail)));
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("命令","Write-Output 'fallback-953'")));
        fake.Steps.Enqueue(JsonSerializer.Serialize(new WorkRequest("答复","普通 JSON 也已恢复。")));
        await Talk(goal,null,false);
        check(fake.Body.Contains("shell_syntax")&&fake.Body.Contains("fallback-953")&&!fake.Body.Contains("private-error-481")&&
              ReportBody(db.Recent().Last().Reply)=="普通 JSON 也已恢复。","fallback planner receives diagnosis and adjusted tool result");
        fake.RejectTools=false;fake.PauseAt=fake.Requests+2;
        QueueCommand(fail);
        var run=Talk(goal,null,false);
        await Task.WhenAny(run,fake.Paused.Task).WaitAsync(TimeSpan.FromSeconds(8));
        check(!run.IsCompleted&&busy,"user can interrupt replanning");
        InvokeTest(Send);
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        var pause=db.Paused();
        check(!busy&&pause?.Steps.Length==1&&pause.Steps[0].State.Contains("语法错误")&&!JsonSerializer.Serialize(pause).Contains("private-error-481"),
              "pause records a safe failure summary without output");
        fake.PauseAt=0;
        QueueCommand("Write-Output 'resumed-791'");
        fake.Steps.Enqueue("续做完成。");
        await Talk("继续",null,false);
        check(fake.Body.Contains("resumed-791")&&db.Paused()==null&&ReportBody(db.Recent().Last().Reply)=="续做完成。","continue after interrupting recovery");
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"--local-model");
        if(index>0){
            if(!ushort.TryParse(args[index+1],out ushort port)||port==0)throw new InvalidOperationException();
            apiTestTransport=null;
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[index+2],Enabled=true,Stream=true};
            // Only the synthetic exchange below goes to the loopback model.
            // No model-generated action is dispatched.
            var loop=new CommandLoop();
            const string bad="Write-Output ($PSVersionTable.PSVersion.Major";
            var failure=CommandFailure.Parse("工作台 · 退出码 1\nParserError");
            loop.Failed(bad,failure,1);
            var history=new List<ModelTools.Exchange>{new("sample1","powershell",JsonSerializer.Serialize(new{command=bad}),failure.Feedback)};
            const string task="请用 PowerShell 查询当前 PowerShell 主版本号，依据工具实际返回的数字作答。";
            var tools=new ModelTools(AgentTools(false,false,true).Where(t=>t.Verb=="命令").ToArray(),true){Previous=history};
            await ModelApi.Send(opt.Api,new(){new("system",AgentSystem+"\n"+loop.Instructions),new("user",task)},null,life.Token,tools:tools,thinking:false);
            var step=tools.HasCall?tools.FinishBatch().Single():null;
            check(step?.Request.Verb=="命令"&&step.Request.Arg!=bad&&step.Request.Arg.Contains("PSVersion",StringComparison.OrdinalIgnoreCase),
                "loopback model proposes a changed command after an error, no generated action executed");
            history.Add(step.Call with {Result="执行成功\n37"});
            var confirm=new ModelTools(AgentTools(false,false,true),true){Previous=history};
            var answerText=await ModelApi.Send(opt.Api,new(){new("system",AgentSystem),new("user",task)},null,life.Token,tools:confirm,thinking:false);
            check(!confirm.HasCall&&AgentAnswer(answerText).Contains("37"),"loopback model stops and reports the simulated result");
        }
    }
}
