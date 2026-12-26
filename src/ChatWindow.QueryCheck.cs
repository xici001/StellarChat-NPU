using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyLoopbackRead(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||apiTestTransport!=null)throw new InvalidOperationException();
        var args=Environment.GetCommandLineArgs();
        int server=Array.IndexOf(args,"--loopback-query-test");
        int folder=Array.IndexOf(args,"--folder-test");
        if(server<0||!ushort.TryParse(args[server+1],out var port)||port==0)throw new InvalidOperationException();
        var previous=opt.Api;
        var before=(opt.AssistantMode,opt.WorkFiles,opt.WorkspaceAccess,opt.WorkFolder);
        try{
            opt.AssistantMode=opt.WorkFiles=opt.WorkspaceAccess=true;
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[server+2],Enabled=true,Stream=true};
            var fixture=Paths.D("local-probe-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            File.WriteAllText(Path.Combine(fixture,"review.txt"),"本次会议确认的项目编号是 523471。");
            opt.WorkFolder=fixture;
            int consent=0;
            string observation=null;
            observeQuery=(call,data)=>observation=data;
            async Task<string> Ask(string question){
                observation=null;
                var intent=WorkRequest.Parse(question);
                if(intent==null||intent.Verb is not ("目录" or "读取"))throw new InvalidOperationException();
                var result=await RunQuery(intent,question,new TextBlock(),life.Token,(_,_)=>{consent++;return true;});
                check(observation!=null&&observation!=result&&result.Length>0,"loopback model requested tool and answered from result");
                return result;
            }
            var read=await Ask("读取文件 review.txt");
            check(read.Contains("523471"),"loopback model retained a number only available through read_file");
            if(folder>0){
                opt.WorkFolder="";opt.WorkFiles=opt.WorkspaceAccess=false;consent=0;
                string requested=Path.GetFullPath(args[folder+1]);
                var answer=await Ask("看下本机的\""+requested+"\"里面有什么");
                check(consent==3&&observation.Contains("仅列举目录第一层")&&observation.Contains(requested),"loopback list_directory scope and single-use permission checks");
                File.WriteAllText(Paths.D("folder-answer.txt"),answer);
            }
        }finally{
            observeQuery=null;opt.Api=previous;lastFolder="";
            (opt.AssistantMode,opt.WorkFiles,opt.WorkspaceAccess,opt.WorkFolder)=before;
        }
    }

    async Task VerifyReadTools(Action<bool,string> check,ApiFixture fake,string root){
        if(!preview||!UsingApi||apiTestTransport==null||Paths.Data==Paths.Root)throw new InvalidOperationException();
        const string filename="saffron-7161.txt";
        File.WriteAllText(Path.Combine(root,filename),"only for the read check");
        string request="看下本机的\""+root+"\"里面有什么";
        var hint=WorkRequest.Parse(request);
        string args=JsonSerializer.Serialize(new{path=root.Replace('\\','/')});
        int reads=0,permissions=0;
        bool Accept(string text,string title){permissions++;return true;}
        observeQuery=(step,result)=>reads++;
        try{
            int start=fake.Requests;
            await Talk(request,null,false);
            check(fake.Requests==start+1&&reads==0&&db.Recent().Last().Reply.Contains("没有读取")&&!fake.Plan.Contains(filename),
                "no call means no lookup and no claimed answer");
            fake.Calls.Enqueue(("list_directory",JsonSerializer.Serialize(new{path=Path.GetDirectoryName(root)})));
            await Talk("/目录 "+root,null,false);
            check(reads==0&&db.Recent().Last().Reply.Contains("不一致"),"wrong path rejected even in full access");
            fake.Calls.Enqueue(("read_file",JsonSerializer.Serialize(new{path=Path.Combine(root,filename)})));
            await Talk(request,null,false);
            check(reads==0&&db.Recent().Last().Reply.Contains("不一致"),"listing cannot become a file read");
            fake.Calls.Enqueue(("list_directory",args));
            var refused=await RunQuery(hint,request,new TextBlock(),life.Token,(_,_)=>false);
            check(reads==1&&refused==NoShare&&!fake.Body.Contains(filename),"declined observation not submitted or dumped");
            const string final="有两份文件，文件名里有 saffron-7161.txt。";
            fake.Calls.Enqueue(("list_directory",args));fake.Steps.Enqueue(final);
            int before=fake.Requests;
            var text=await RunQuery(hint,request,new TextBlock(),life.Token,Accept);
            using(var plan=JsonDocument.Parse(fake.Plan)){
                var first=plan.RootElement.GetProperty("messages");
                check(first[1].GetProperty("content").GetString()==request&&!fake.Plan.Contains(filename),"planner gets original question before any data");
            }
            using(var response=JsonDocument.Parse(fake.Body)){
                var lines=response.RootElement.GetProperty("messages");
                check(lines[0].GetProperty("content").GetString().Contains(AgentRole)&&!lines[0].GetProperty("content").GetString().Contains(card.Name)&&
                    lines[3].GetProperty("content").GetString().Contains(filename)&&text==final&&reads==2&&permissions==1&&fake.Requests==before+2,
                    "split native tool call, matched tool result and independent assistant answer");
            }
            opt.WorkFiles=false;opt.WorkFolder="";
            fake.Calls.Enqueue(("list_directory",args));fake.Steps.Enqueue(final);
            text=await RunAgent(new("工作",request),new TextBlock(),life.Token,Accept);
            check(permissions==3&&reads==3&&text==final&&!opt.WorkFiles,"single-use model read and explicit result sharing with files disabled");
            fake.Calls.Enqueue(("list_directory",args));
            text=await RunQuery(hint,request,new TextBlock(),life.Token,(_,_)=>false);
            check(reads==3&&text==NotGranted,"denied single-use call never reads");
            opt.WorkFiles=true;opt.WorkFolder=root;
            opt.Api.Stream=false;
            fake.Calls.Enqueue(("read_file","{\"path\":\"test.md\"}"));fake.Steps.Enqueue("编号是 material-9817。");
            text=await RunQuery(new("整理","test.md"),"/整理 test.md",new TextBlock(),life.Token,Accept);
            check(text.Contains("9817")&&fake.Body.Contains("material-9817")&&!fake.Body.Contains("work-fixture")&&reads==4,
                "non-streaming native API summary sends only requested source");
            opt.Api.Stream=true;
            fake.RejectTools=true;
            fake.Steps.Enqueue("我自己猜一个结果。");
            await Talk("/读取 test.md",null,false);
            check(reads==4&&!fake.Body.Contains("material-9817"),"unsupported tools cannot trigger automatic reading");
            fake.Steps.Enqueue("""{"Verb":"读取","Arg":"test.md"}""");fake.Steps.Enqueue("模型依据工具结果确认了编号 9817。");
            text=await RunQuery(new("读取","test.md"),"/读取 test.md",new TextBlock(),life.Token,Accept);
            using var fallbackBody=JsonDocument.Parse(fake.Body);
            check(text.Contains("9817")&&reads==5&&fallbackBody.RootElement.GetProperty("messages")[1].GetProperty("content").GetString().Contains("material-9817"),
                "compatible API still issues an explicit JSON tool request");
            fake.RejectTools=false;
            fake.Calls.Enqueue(("list_directory",args));fake.Steps.Enqueue(final);
            await Talk(request,null,false);
            check(reads==6&&ReportBody(db.Recent().Last().Reply)==final&&db.Recent().Last().Reply.StartsWith("已调用  ·  目录")&&fake.Body.Contains(filename),"full policy completes model call and analysis without prompts");
        }finally{
            opt.Api.Stream=true;fake.RejectTools=false;opt.WorkFiles=true;opt.WorkFolder=root;observeQuery=null;
        }
    }
}
