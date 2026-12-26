using System.Net;
using System.Net.Http;
using System.Windows.Threading;
namespace Aemeath;
internal partial class ChatWindow {
    sealed class HandoffFixture:HttpMessageHandler {
        internal readonly List<string> Tasks=new();
        internal bool Hold,Fail;
        internal TaskCompletionSource Waiting=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            if(request.RequestUri.AbsoluteUri!="https://agent.example.invalid/jobs"||request.Method!=HttpMethod.Post||
               request.Headers.Authorization?.Parameter!="agent-test-only")throw new Exception("wrong agent endpoint");
            using var doc=JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            var root=doc.RootElement;
            if(root.EnumerateObject().Count()!=2||!root.TryGetProperty("request_id",out _))throw new Exception("unexpected context");
            Tasks.Add(root.GetProperty("task").GetString());
            if(Hold){Waiting.TrySetResult();await Task.Delay(Timeout.Infinite,ct);}
            return new HttpResponseMessage(Fail?HttpStatusCode.BadGateway:HttpStatusCode.OK){
                Content=new StringContent("""{"result":"**外部结果** external-927"}""",Encoding.UTF8,"application/json")
            };
        }
    }
    async Task VerifyHandoff(Action<bool,string> check){
        if(!preview||Paths.Root==Paths.Data||!speech.TestingSilent)throw new InvalidOperationException();
        async Task Layout(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        opt.AssistantMode=false;opt.Current.Speak=false;opt.Remember=false;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,ShareHistory=true};
        var fake=new ApiFixture();using var chat=new HttpClient(fake);apiTestTransport=chat;
        var external=new HandoffFixture();using var agent=new HttpClient(external);linkTestTransport=agent;
        Width=540;Height=780;UpdateWorkMode();SetStatus();Reload();await Layout();
        check(opt.External.Active==null&&opt.External.Mode==HandoffMode.Off,"no provider active by default");
        foreach(string s in new[]{"我今天有点累","你能陪我聊一会吗","别执行，只解释一下","教我怎么写脚本",
                   "不要打开浏览器","假如我说帮我整理文件","帮我讲个故事","帮我写一首诗","解释一下打开文件的命令",
                   "他说，帮我创建一个文件","「帮我删除文件」","你还记得我的名字吗","帮我查看密码是 1001 的文件",
                   "先别做，帮我打开应用","继续","/聊天 帮我整理项目","PowerShell 是什么","打开浏览器有什么风险",
                   "小星，帮我讲个故事","只读就好，帮我改一下文件","请先确认再做，帮我打开记事本","帮我打开记事本，等我同意再执行","帮我打开文件安全吗","我有点难过，先别帮我改文件"})
            check(HandoffIntent(s).task=="","chat protected "+s);
        check(HandoffIntent("只在测试库里，帮我修改数据库").task=="","scope cannot be lost with a greeting");
        foreach(string s in new[]{"帮我查看工作区文件","请整理这个项目的文档","打开记事本","PowerShell 核对演示信息","编译 Demo.cs","ssh example.invalid 看看服务器上有哪些项目"})
            check(HandoffIntent(s)==(s,false),"direct request "+s);
        const string mixed="今天好累，帮我整理工作区的文件";
        check(HandoffIntent(mixed)==("帮我整理工作区的文件",false),"literal task span only");
        check(HandoffIntent("小星，帮我整理工作区的文件，我今天很难过").task=="帮我整理工作区的文件","personal closing sentence excluded");
        await Talk("/agent 示例任务",null,false);
        check(external.Tasks.Count==0&&Input.Text.Contains("示例任务")&&fake.Requests==0,"no connection cannot silently forward");
        Input.Clear();InvokeTest(SlimMode);await Layout();InvokeTest(LinkEdit);await Layout();
        check(LinkEditor.IsVisible&&LinkMode.SelectedIndex==1&&LinkHttp.IsVisible,"configuration opens in manual mode");
        LinkName.Text="工作伙伴";LinkType.SelectedIndex=1;LinkMode.SelectedIndex=2;
        LinkAddress.Text="https://agent.example.invalid/jobs";LinkKey.Password="agent-test-only";
        CheckLink(null,null);await Layout();
        check(LinkNote.Text.Contains("有效")&&external.Tasks.Count==0,"check settings without contacting agent");
        DrawTestWindow("agent-settings",1);
        SaveLink(null,null);await Layout();
        var saved=Options.Load().External.Active;
        check(saved?.Kind==AgentKind.Json&&saved.Api.HasKey&&saved.Name=="工作伙伴"&&
              !File.ReadAllText(Options.FileName).Contains("agent-test-only")&&LinkKey.Password==""&&LinkOff.IsVisible,
              "agent key protected separately and active profile persisted");
        InvokeTest(LinkEdit);await Layout();LinkAddress.Text="https://other.example.invalid/jobs";CheckLink(null,null);
        check(LinkNote.Text.Contains("地址已改变"),"prevent key reuse on a new host");
        LinkPicker.SelectedIndex=1;LinkType.SelectedIndex=2;await Layout();
        check(LinkLocal.IsVisible&&!LinkHttp.IsVisible&&LinkMode.SelectedIndex==1&&LinkName.Text=="","new local connection cannot inherit keys or automatic mode");
        LinkName.Text="本机示例";LinkProgram.Text=Path.Combine(Environment.SystemDirectory,"findstr.exe");LinkArgs.Text="/L\nlocal-marker";
        SaveLink(null,null);await Layout();
        check(opt.External.Profiles.Count==2&&opt.External.Active.Kind==AgentKind.Command&&opt.External.Mode==HandoffMode.Manual,"multiple profiles saved separately");
        var cli=opt.External.Active;
        Dismiss(null,null);
        await Talk("/agent local-marker & echo day | test",null,false);
        check(db.Recent().Last().Reply.Contains("local-marker & echo day | test")&&fake.Requests==0,"task sent as literal stdin without a shell");
        fake.Steps.Enqueue("今天聊聊。");
        await Talk("帮我检查工作区文件",null,false);
        check(fake.Requests==1&&db.Recent().Last().Reply.Contains("今天聊聊"),"manual profile does not forward automatically");
        InvokeTest(SlimMode);await Layout();InvokeTest(LinkEdit);await Layout();LinkPicker.SelectedIndex=0;LinkMode.SelectedIndex=2;SaveLink(null,null);
        await Layout();DrawTestWindow("agent-active",1);Dismiss(null,null);
        check(opt.External.Active?.Id==saved.Id&&opt.External.Mode==HandoffMode.Auto,"switch back to saved automatic agent");
        fake.Steps.Enqueue("我陪着你。");
        await Talk("今天好累，想跟你聊聊天。",null,false);
        check(fake.Requests==2&&external.Tasks.Count==0&&db.Recent().Last().Reply.Contains("我陪着你"),"companion response does not hit agent");
        await Talk("帮我删除工作区文件",null,false);
        check(external.Tasks.Count==0&&Input.Text.Contains("删除")&&Notice.Text.Contains("没有转交"),"automatic destructive request requires approval");
        Input.Clear();
        await Talk(mixed,null,false);
        check(external.Tasks.SequenceEqual(new[]{"帮我整理工作区的文件"})&&db.Recent().Last().Reply.Contains("external-927")&&
              !db.Recent(40,true).Any(t=>t.Reply.Contains("external-927"))&&db.Recent(40,assistant:true).Count==0,"separate history and no private lead-in");
        fake.Steps.Enqueue("这是说明。");await Talk("/聊天 帮我创建文件",null,false);
        check(external.Tasks.Count==1&&!fake.Body.Contains("external-927")&&db.Recent().Last().Reply.Contains("这是说明"),"chat override avoids delegation and task history");
        fake.Steps.Enqueue("CHAT");fake.Steps.Enqueue("普通答复。");await Talk("帮我想一个晚餐方案",null,false);
        check(external.Tasks.Count==1&&db.Recent().Last().Reply.Contains("普通答复"),"ambiguous conversation stays with companion");
        fake.Steps.Enqueue("TASK");await Talk("帮我核对库存清单",null,false);
        check(external.Tasks.Count==2&&external.Tasks.Last()=="帮我核对库存清单"&&!fake.Body.Contains("今天好累"),"intent vote sees current text only");
        fake.Steps.Enqueue("TASK send replacement");fake.Steps.Enqueue("先核对一下。");await Talk("帮我核对库存清单",null,false);
        check(external.Tasks.Count==2,"invalid classification fails closed");
        await Talk("/agent 图片测试",new byte[]{1},false);Input.Clear();
        check(external.Tasks.Count==2,"no screenshot sent to agent");
        external.Fail=true;int requests=fake.Requests;
        await Talk("/agent 单次测试",null,false);
        check(external.Tasks.Count==3&&fake.Requests==requests&&db.Recent().Last().Reply.Contains("502"),"failed request not replayed internally");
        external.Fail=false;external.Hold=true;
        var pending=Talk(mixed,null,false);
        await external.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(4));InvokeTest(Send);
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        var paused=db.Paused();
        check(ExternalPause(paused)&&ResumeTask(paused)=="帮我整理工作区的文件"&&!busy&&db.Recent().Last().Reply.Contains("继续"),"stop retains only task span for future handoff");
        external.Hold=false;
        await Talk("继续",null,false);
        check(external.Tasks.Count==4&&Notice.Text.Contains("没有再次转交")&&db.Paused()!=null,"cannot silently resubmit after stopping");
        Input.Clear();opt.External.Selected=cli.Id;
        await Talk("继续",null,false);
        check(external.Tasks.Count==4&&Notice.Text.Contains("已更换")&&db.Paused()!=null,"resume cannot cross destinations");
        Input.Clear();db.ClearConversation();DisableLink(null,null);
        check(opt.External.Active==null&&Options.Load().External.Profiles.Count==2,"disable preserves saved profiles");
        var compat=new AgentLink{Name="兼容",Kind=AgentKind.Chat,Api=opt.Api};
        fake.Steps.Enqueue("服务回复。");
        var got=await ExternalAgent.Run(compat,"唯一输入",life.Token,_=>false,chat);
        using(var body=JsonDocument.Parse(fake.Body))check(got=="服务回复。"&&body.RootElement.GetProperty("messages").GetArrayLength()==1&&
            !body.RootElement.TryGetProperty("tools",out _),"chat-compatible agent receives one task only");
        var frames=new[]{
            """{"id":1,"result":{"protocolVersion":1}}""",
            """{"id":2,"result":{"sessionId":"demo-session"}}""",
            """{"method":"session/update","params":{"sessionId":"demo-session","update":{"sessionUpdate":"agent_thought_chunk","content":{"type":"text","text":"hidden"}}}}""",
            """{"id":9,"method":"session/request_permission","params":{"sessionId":"demo-session","options":[{"kind":"allow_once","optionId":"yes"}],"toolCall":{"title":"sample"}}}""",
            """{"method":"session/update","params":{"sessionId":"demo-session","update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"done"}}}}""",
            """{"id":3,"result":{"stopReason":"end_turn"}}"""
        };
        using var read=new StringReader(string.Join("\n",frames));using var write=new StringWriter();
        int approvals=0;
        var output=await ExternalAgent.Acp(cli.Folder,"example",read,write,life.Token,_=>{approvals++;return false;});
        check(output=="done"&&approvals==1&&write.ToString().Contains("cancelled")&&write.ToString().Contains("session/prompt"),
            "ACP session matching, message-only output, explicit denial");
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"--local-model");
        if(index>0){
            if(!ushort.TryParse(args[index+1],out ushort port)||port==0)throw new InvalidOperationException();
            apiTestTransport=null;
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[index+2],Enabled=true};
            check(!await ClassifyHandoff("帮我想一个给朋友的生日祝福",life.Token),"local companion model keeps a writing request in chat");
            check(await ClassifyHandoff("帮我核对工作文件夹下的日报并汇总成汇总表.xlsx",life.Token),"local companion model recognizes an execution request");
        }
    }
}
