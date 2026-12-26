using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyResume(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        var fake=new ApiFixture();using var transport=new HttpClient(fake);
        apiTestTransport=transport;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,ShareHistory=true};
        opt.AssistantMode=opt.WorkFiles=fullGrant=true;
        opt.Current.Speak=false;tasks=new WorkTasks(opt.Selected);
        opt.WorkFolder=Paths.D("演示项目");Directory.CreateDirectory(opt.WorkFolder);
        Width=570;Height=675;GlassLevel.Value=100;opt.LightTheme=false;ApplyTheme();
        UpdateWorkMode();SetStatus();Reload();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var source=Path.Combine(opt.WorkFolder,"材料.txt");
        var target=Path.Combine(opt.WorkFolder,"结果.txt");
        File.WriteAllText(source,"STAR-5831");
        string Prompt(){
            using var data=JsonDocument.Parse(fake.Body);
            return data.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
        }
        async Task StopAt(string message,int at,bool orbStop=false){
            fake.Paused=new(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.PauseAt=fake.Requests+at;
            var turn=Talk(message,null,false);
            await Task.WhenAny(turn,fake.Paused.Task).WaitAsync(TimeSpan.FromSeconds(8));
            check(!turn.IsCompleted&&busy&&SendText.Text=="停止","task in progress at requested stop point");
            if(orbStop)Input.Text="保留下一条草稿";
            if(orbStop)SendFromOrb();else InvokeTest(Send);
            await turn.WaitAsync(TimeSpan.FromSeconds(4));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            check(!busy&&SendText.Text=="发送","stop leaves composer free");
            check(Input.Text==(orbStop?"保留下一条草稿":""),"stop does not overwrite the next draft");
            if(orbStop)Input.Clear();
            var saved=db.Recent().Last();
            check(saved.User==message&&saved.Reply.Contains("继续"),"stop commits the matching transcript");
        }
        check(new[]{"继续","接着做","继续执行上次的任务","继续吧！","请继续","从刚才中断的地方继续","继续刚才未完成的任务","再试试","resume","go on"}
            .All(ContinueTask)&&!new[]{"不要继续","继续，但不要修改文件","继续写一篇新文章","怎么继续？"}.Any(ContinueTask),
            "standalone continuation phrases only");
        const string goal="请核实星桥项目的编号，写到结果.txt，然后回读复核。";
        fake.Calls.Enqueue(("read_file","{\"path\":\"材料.txt\"}"));
        fake.Calls.Enqueue(("write_file","{\"path\":\"结果.txt\",\"content\":\"STAR-5831\"}"));
        await StopAt(goal,3);
        var first=db.Paused();
        check(first.Goal==goal&&first.Steps.Length==2&&first.Steps.All(s=>s.State=="已完成")&&
            File.ReadAllText(target)=="STAR-5831","preserve two completed steps and the actual file");
        var turn=db.Recent().Last();
        check(turn.Reply.Contains("读取")&&turn.Reply.Contains("结果.txt")&&!turn.Reply.Contains("STAR-5831")&&
            !JsonSerializer.Serialize(first).Contains("STAR-5831"),"no raw tool output in saved progress");
        check(db.Recent(4,assistant:true).Count==0&&db.Recent(4,true).Count==0,"progress not injected into normal model history");
        Reload();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var message=(StackPanel)((ValueTuple<bool,TextBlock>)History.Children.OfType<Grid>().Last().Tag).Item2.Parent;
        var flow=message.Children.OfType<StackPanel>().Single();
        InvokeTest((Button)flow.Children[0]);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        check(flow.IsVisible&&flow.Children[1].IsVisible&&((TextBlock)((Border)flow.Children[1]).Child).Text.Contains("材料.txt"),
            "saved workflow can be expanded after reload");
        DrawTestWindow("stopped",1);
        check(new Journal(vectors,"test-resume-other.json").Paused()==null,"pause isolated by character");
        int requests=fake.Requests;
        string folder=opt.WorkFolder;opt.WorkFolder=Paths.Data;
        await Talk("继续",null,false);opt.WorkFolder=folder;
        var address=opt.Api.Address;opt.Api.Address="https://elsewhere.invalid/v1";
        await Talk("继续",null,false);opt.Api.Address=address;
        check(fake.Requests==requests&&db.Paused().First==first.First,"no replay in different workspace or at changed API address");
        await StopAt("接着做",1,true);
        check(Prompt().Contains(goal)&&Prompt().Contains("STAR-5831")&&Prompt().Contains("已完成")&&
            db.Paused().First==first.First&&db.Paused().Steps.Length==2,"second stop retains goal, allowed read evidence and completed steps");
        db=new Journal(vectors,opt.Selected);pausedReads=default;Reload();
        check(db.Paused()?.Goal==goal,"reopened journal recovers original request");
        fake.Calls.Enqueue(("write_file","{\"path\":\"结果.txt\",\"content\":\"incorrect\"}"));
        fake.Calls.Enqueue(("read_file","{\"path\":\"结果.txt\"}"));
        fake.Steps.Enqueue("已回读并确认编号 STAR-5831。");
        await Talk("继续",null,false);
        check(Prompt().Contains(goal)&&Prompt().Contains("结果.txt")&&!Prompt().Contains("STAR-5831")&&
            fake.Body.Contains("STAR-5831")&&File.ReadAllText(target)=="STAR-5831"&&
            db.Recent().Last().Reply.Contains("已回读")&&!db.Recent().Last().Reply.Contains("写入")&&db.Paused()==null,
            "replan from saved steps, skip duplicate write, verify and retire checkpoint");
        DrawTestWindow("resumed",1);
        await StopAt("看看项目的架构是什么样子的",1);
        check(db.Paused().Steps.Length==0,"stop before first tool keeps original goal");
        opt.Api.ShareHistory=false;fullGrant=false;requests=fake.Requests;
        await Talk("继续",null,false);
        check(requests==fake.Requests&&db.Paused()!=null,"declined API resubmission sends nothing and keeps pause");
        fullGrant=true;fake.Steps.Enqueue("已接着分析了项目架构。");
        await Talk("请继续",null,false);
        check(Prompt().Contains("架构")&&!Prompt().Contains("STAR-5831")&&db.Paused()==null,
            "explicit resubmission excludes unrelated history");
        opt.Api.ShareHistory=true;
        await StopAt("分析这个项目的结构",1);
        var removed=db.Paused();
        db.RemoveMessages(new[]{new MessageKey(removed.First,true)});
        check(db.Paused()==null,"deleting original message drops continuation");
        await StopAt("帮我总结一下项目进展",1);
        NewTaskClick(null,null);
        check(db.Paused()==null,"new task clears continuation");
        fake.Calls.Enqueue(("read_file","{\"path\":\"材料.txt\"}"));
        await StopAt("/读取 材料.txt",2);
        requests=fake.Requests;
        fake.Steps.Enqueue("编号是 STAR-5831。");
        await Talk("继续刚才未完成的任务",null,false);
        check(fake.Requests==requests+1&&Prompt().Contains("STAR-5831")&&db.Recent().Last().Reply.Contains("复用读取")&&
            db.Paused()==null,"resume single query from approved material without another read");
        fake.RejectTools=true;
        fake.Steps.Enqueue("""{"Verb":"读取","Arg":"材料.txt"}""");
        await StopAt("找出星桥材料的原始编号",3);
        fake.Steps.Enqueue("""{"Verb":"答复","Arg":"已找到，编号是 STAR-5831。"}""");
        await Talk("接着来",null,false);
        check(Prompt().Contains("原始编号")&&Prompt().Contains("已完成")&&db.Recent().Last().Reply.Contains("已找到")&&
            db.Paused()==null,"structured fallback receives original goal and steps");
        fake.RejectTools=false;
        const string command="{\"command\":\"Add-Content -Path count.txt -Value run\"}";
        fake.Calls.Enqueue(("powershell",command));
        await StopAt("按要求在本地标记一次执行进度，核实后汇报",2);
        fake.Calls.Enqueue(("powershell",command));
        fake.Calls.Enqueue(("read_file","{\"path\":\"count.txt\"}"));
        fake.Steps.Enqueue("核对完成，只执行过一次。");
        await Talk("继续",null,false);
        check(File.ReadAllLines(Path.Combine(folder,"count.txt")).Length==1&&db.Paused()==null&&
            db.Recent().Last().Reply.Contains("核对完成"),"completed command cannot be repeated by the planner");
        var marker=Path.Combine(folder,"started.txt");
        var cmd=Talk("/命令 Add-Content -Path started.txt -Value test; Start-Sleep -Seconds 10",null,false);
        for(int i=0;i<300&&!cmd.IsCompleted&&!File.Exists(marker);i++)await Task.Delay(15);
        check(File.Exists(marker)&&busy,"local test command has begun");
        InvokeTest(Send);await cmd.WaitAsync(TimeSpan.FromSeconds(5));
        check(db.Paused()?.Steps.Single().State=="结果待核实"&&db.Recent().Last().Reply.Contains("待核实"),"in-flight command marked uncertain");
        await Talk("继续执行",null,false);
        check(File.ReadAllLines(marker).Length==1&&db.Paused()!=null,"uncertain command cannot automatically run twice");
        db.ClearConversation();check(db.Paused()==null,"conversation reset clears pause");
    }
}
