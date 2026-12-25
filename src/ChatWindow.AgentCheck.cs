using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    Action<WorkRequest,string> observeQuery;
    async Task VerifyAgent(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="sync-check")throw new InvalidOperationException();
        var args=Environment.GetCommandLineArgs();
        var turn=new Journal(vectors,Guid.NewGuid().ToString());
        var options=new Options();
        turn.Commit("记得项目编号是 GST-531242，下周五要交稿。","好呀。",false,false,"");
        for(int i=0;i<35;i++)turn.Commit("第"+i+"天的随笔"+new string('哈',90),"今天也开心。",false,false,"");
        bool Includes(List<Line> lines)=>lines.Any(l=>l.content is string text&&text.Contains("GST-531242"));
        var history=turn.Build(card,options,"项目编号是多少",null,false,out _);
        check(turn.CompressionInfo!=""&&Includes(history)&&turn.Recent(80).Count==36,"chat compression retains older facts and raw history");
        options.Api.Enabled=true;options.Api.ShareHistory=false;
        check(!Includes(turn.Build(card,options,"项目编号是多少",null,false,out _)),"compression respects disabled API history");
        turn.Wipe();options.Api.Enabled=false;
        check(!Includes(turn.Build(card,options,"项目编号是多少",null,false,out _)),"no cached summary after wipe");
        var digest=ContextBudget.TaskInput("查合同金额","读取",new(){"读取 合同.txt"},new(){new string('字',3000)+"。\n合同金额 87659 元。",new string('行',3500)});
        check(digest.Length<3000&&digest.Contains("87659"),"agent compresses long tool history");
        var probe=new DesktopFrame(0,0,800,600,new(){new(1,"Edit","",400,100)});
        check(DesktopTools.Locate("#1",probe)==(400,100)&&DesktopTools.Locate("500 500",probe)==(400,300),"desktop coordinates and element mapping");
        var frame=new DesktopFrame((int)Left*3,(int)Top*3,80000,80000,new());
        var controls=await Task.Run(()=>DesktopTools.Inspect(hwnd,frame,life.Token)).WaitAsync(TimeSpan.FromSeconds(8));
        check(controls.Any(c=>c.Type=="Button"),"read controls in isolated WPF test window");
        check(WorkRequest.Parse("帮我联网搜索天气")?.Verb=="联网"&&WorkRequest.Parse("你好看下“D:\\Demo”目录下有什么文件")?.Arg==@"D:\Demo"&&
            WorkRequest.Parse("查看文件夹 D:\\Demo")?.Arg==@"D:\Demo"&&WorkRequest.Parse("不要执行命令 dir")==null&&WorkRequest.Parse("点击确定没反应怎么办")==null,"natural language tool selection");
        int folderTest=Array.IndexOf(args,"--folder-test");
        if(folderTest>0&&args.Contains("--with-chat")&&!UsingApi){
            var dirToTest=args[folderTest+1];
            try{
                opt.WorkFolder=dirToTest;opt.WorkFiles=opt.AssistantMode=opt.WorkspaceAccess=true;tasks=new WorkTasks(opt.Selected);
                string raw=null;
                observeQuery=(call,data)=>{if(call.Verb=="目录"&&SameTarget(call.Arg,dirToTest))raw=data;};
                await Talk("看下本机的\""+dirToTest+"\"里面有什么",null,false);
                var answer=db.Recent().Last().Reply;
                check(raw!=null&&raw.Contains("个文件夹，")&&raw.Contains("个文件。"),"NPU issued a scoped list_directory call");
                check(answer!=raw&&!answer.StartsWith("工作台 ·")&&!answer.Contains("没有读取")&&answer.Length>4,"NPU answered with analysis instead of raw directory output");
            }finally{observeQuery=null;opt.WorkFolder="";opt.WorkFiles=opt.AssistantMode=opt.WorkspaceAccess=false;tasks=null;lastFolder="";}
        }
        SettingsClick(null,null);VoiceDevice.SelectedIndex=0;
        check(VoiceDevice.IsEnabled&&(Speech.HasPack?VoiceDevice.SelectedIndex==0&&VoiceSelection().Voice==Speech.PackId:VoiceDevice.SelectedIndex==1),"voice picker selects compatible voice or explains missing pack");
        VoiceDevice.SelectedIndex=2;
        check(Speech.HasPack&&Speech.HasGpu?VoiceDevice.SelectedIndex==2:VoiceDevice.SelectedIndex==1,"voice GPU picker");
        if(Speech.HasPack){
            Voices.SelectedItem=Voices.Items.OfType<VoiceChoice>().First(v=>v.Id!=Speech.PackId);
            check(VoiceDevice.SelectedIndex==1&&VoiceDevice.IsEnabled,"system voice reports actual CPU");
        }
        Dismiss(null,null);
        string dir=Paths.D("agent-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"例会记录.md"),"本周项目代号为蓝鹭，验收日期是五月八日。");
        check((await Task.Run(()=>LocalKnowledge.Find(dir,"项目代号",vectors,life.Token))).Contains("蓝鹭"),"knowledge retrieval with source");
        check((await LocalProcess.Shell(dir,"Write-Output 'local-4821'",life.Token)).Contains("local-4821"),"command output");
        if(args.Contains("--extension-test")){
            var extensions=Paths.R(@"examples\tools");
            var blocked=await AgentExtensions.Invoke(extensions,"插件","stats {}",_=>false,life.Token);
            check(blocked==NotGranted,"decline plugin before launch");
            var stat=await AgentExtensions.Invoke(extensions,"插件","stats {\"text\":\"小星\"}",_=>true,life.Token);
            check(stat.Contains("\"characters\":2"),"local JSON plugin");
            var list=await AgentExtensions.Invoke(extensions,"MCP","local-clock",_=>true,life.Token);
            check(list.Contains("now"),"MCP stdio handshake and tools list");
            var answer=await AgentExtensions.Invoke(extensions,"MCP","local-clock now {}",_=>true,life.Token);
            check(answer.Contains("Local time"),"MCP tools call");
            int portArg=Array.IndexOf(args,"--mcp-test-port");
            if(portArg>0&&ushort.TryParse(args[portArg+1],out ushort port)&&port>0){
                File.WriteAllText(Path.Combine(dir,"mcp.json"),JsonSerializer.Serialize(new{name="fixture",url="http://127.0.0.1:"+port+"/mcp"}));
                var httpTools=await AgentExtensions.Invoke(dir,"MCP","fixture",_=>true,life.Token);
                var httpResult=await AgentExtensions.Invoke(dir,"MCP","fixture echo {\"text\":\"hello-9472\"}",_=>true,life.Token);
                check(httpTools.Contains("echo")&&httpResult.Contains("hello-9472"),"MCP Streamable HTTP list and call");
            }
        }
        if(args.Contains("--network-test")){
            var page=await AgentWeb.Read("https://example.com/",life.Token);
            check(page.Contains("Example Domain"),"public page read");
            var search=await agentBrowser.Search("Microsoft WebView2",life.Token);
            check(search.Contains("https://")&&search.Contains(agentBrowser.Destination("1")),"web search with numbered links");
            try{
                var web=await agentBrowser.Browse(hwnd,"https://example.com/",life.Token);
                check(web.Contains("Example Domain"),"background browser rendered page");
                var same=await agentBrowser.Browse(hwnd,"内容",life.Token);
                check(same.Contains("Example Domain"),"background browser retains page");
            }finally{agentBrowser.Close();}
        }
    }
}
