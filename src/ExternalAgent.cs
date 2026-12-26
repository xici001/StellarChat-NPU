using System.Net.Http;
using System.Security.Cryptography;
namespace Aemeath;

internal enum HandoffMode { Off, Manual, Auto }
internal enum AgentKind { Chat, Json, Command, Acp }
internal sealed class AgentLinks {
    public List<AgentLink> Profiles {get;set;}=new();
    public string Selected {get;set;}="";
    public HandoffMode Mode {get;set;}
    internal AgentLink Active=>Mode is HandoffMode.Manual or HandoffMode.Auto?
        Profiles?.FirstOrDefault(x=>x!=null&&x.Id==Selected&&!string.IsNullOrEmpty(Selected)):null;
}
internal sealed class AgentLink {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="";
    public AgentKind Kind {get;set;}
    public ApiOptions Api {get;set;}=new();
    public string Program {get;set;}="";
    public string[] Arguments {get;set;}=Array.Empty<string>();
    public string Folder {get;set;}="";
    internal bool Local=>Kind is AgentKind.Command or AgentKind.Acp;
    internal string Fingerprint=>"external:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new{Id,Kind,Api.Address,Api.Model,Api.ProtectedKey,Program,Arguments,Folder}))));
    internal void Validate(){
        if(Name.Length is 0 or >32||Name.Any(char.IsControl))throw new InvalidOperationException("请填写连接名称。");
        if(!Enum.IsDefined(Kind))throw new InvalidOperationException("请选择接入方式。");
        if(!Local){
            if(!Api.Enabled||Kind==AgentKind.Chat&&string.IsNullOrWhiteSpace(Api.Model))throw new InvalidOperationException("请填写服务地址和模型 ID。");
            ApiOptions.Endpoint(Api.Address,Kind==AgentKind.Json);
            return;
        }
        if(!Path.IsPathFullyQualified(Program)||!Program.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(Program)||
           Regex.IsMatch(Path.GetFileName(Program),@"(?i)^(?:cmd|pwsh|powershell|wscript|cscript|mshta|python[\d.]*|node|bash|sh)\.exe$"))
            throw new InvalidOperationException("请选择可信的 Agent 客户端 .exe，不能直接使用脚本解释器。");
        if(Arguments==null||Arguments.Length>64||Arguments.Any(a=>a==null||a.Any(char.IsControl)))
            throw new InvalidOperationException("启动参数每行填写一个，最多 64 个。");
        if(!Path.IsPathFullyQualified(Folder)||!Directory.Exists(Folder))throw new InvalidOperationException("请选择可用的工作目录。");
    }
}

// An external agent is a separate principal. It receives a task, never the
// companion's system message, journal, screenshots, API key or built-in tools.
internal static class ExternalAgent {
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=Timeout.InfiniteTimeSpan
    };
    internal static async Task<string> Run(AgentLink link,string task,CancellationToken token,Func<string,bool> confirm,HttpClient test=null){
        link.Validate();
        token.ThrowIfCancellationRequested();
        string result=link.Kind switch{
            AgentKind.Chat=>await ModelApi.Send(link.Api,new(){new("user",task)},null,token,test,timeoutSeconds:480),
            AgentKind.Json=>await Post(link,task,token,test??Client),
            _=>await Launch(link,task,token,confirm)
        };
        token.ThrowIfCancellationRequested();
        result=Engine.VisibleAnswer(result).Trim();
        if(result=="")throw new InvalidOperationException("Agent 未返回可显示的结果，执行状态待核实。");
        return result.Length<=32000?result:Paths.Clip(result,32000)+"\n\n（回复过长，已截取前半部分。）";
    }
    static async Task<string> Post(AgentLink link,string task,CancellationToken token,HttpClient http){
        using var req=new HttpRequestMessage(HttpMethod.Post,ApiOptions.Endpoint(link.Api.Address,true));
        req.Content=new StringContent(JsonSerializer.Serialize(new{task,request_id=Guid.NewGuid().ToString("N")}),Encoding.UTF8,"application/json");
        link.Api.Authorize(req);
        using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Agent 服务返回 HTTP "+(int)response.StatusCode+"，请检查地址和授权。");
        await response.Content.LoadIntoBufferAsync(1024*1024,token);
        string raw=await response.Content.ReadAsStringAsync(token);
        if(response.StatusCode==System.Net.HttpStatusCode.Accepted)
            return "Agent 已接收任务，尚未返回最终结果。请在对应服务中查看进度。";
        if(response.Content.Headers.ContentType?.MediaType=="text/plain")return raw;
        using var doc=JsonDocument.Parse(raw);
        var root=doc.RootElement;
        if(root.ValueKind==JsonValueKind.String)return root.GetString();
        if(root.ValueKind==JsonValueKind.Object){
            if(root.TryGetProperty("error",out var err)&&err.ValueKind is not (JsonValueKind.Null or JsonValueKind.False)||
               root.TryGetProperty("success",out var ok)&&ok.ValueKind==JsonValueKind.False)
                throw new InvalidOperationException("外部服务报告任务失败，请在 Agent 中核对。");
            foreach(var key in new[]{"result","output","reply","text","message"})
                if(root.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String)return value.GetString();
        }
        throw new InvalidOperationException("Agent 的 JSON 回复缺少文本结果字段。请核对所选协议。");
    }
    static async Task<string> Launch(AgentLink link,string task,CancellationToken token,Func<string,bool> confirm){
        var utf8=new UTF8Encoding(false);
        var start=new ProcessStartInfo(link.Program){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=link.Folder,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=utf8,StandardOutputEncoding=utf8,StandardErrorEncoding=utf8
        };
        // Arguments come only from the user's saved profile. No shell and no
        // substitution of conversation text into the process command line.
        foreach(var arg in link.Arguments)start.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var p=Process.Start(start)??throw new InvalidOperationException("无法启动 Agent。");
        using var life=CancellationTokenSource.CreateLinkedTokenSource(token);
        void Stop(){try{if(!p.HasExited)p.Kill(true);}catch{}}
        using var reg=token.Register(Stop);
        var errors=p.StandardError.BaseStream.CopyToAsync(Stream.Null,life.Token);
        try{
            string result;
            if(link.Kind==AgentKind.Acp){
                result=await Acp(link.Folder,task,p.StandardOutput,p.StandardInput,token,confirm);
                p.StandardInput.Close();
                // Servers may remain alive even after EOF. This client owns
                // this one process, not the user's existing desktop agent.
                await Task.WhenAny(p.WaitForExitAsync(token),Task.Delay(1500,token));
                return result;
            }
            var output=ReadOutput(p.StandardOutput,life.Token);
            await p.StandardInput.WriteLineAsync(task.AsMemory(),token);
            p.StandardInput.Close();
            await p.WaitForExitAsync(token);
            result=await output;
            if(p.ExitCode!=0)throw new InvalidOperationException("Agent 退出码 "+p.ExitCode+"，请在该程序中核对执行状态。");
            return result;
        }finally{
            Stop();life.Cancel();
            try{await errors;}catch(Exception e) when(e is IOException or OperationCanceledException or ObjectDisposedException){}
        }
    }
    static async Task<string> ReadOutput(TextReader stream,CancellationToken token){
        var buffer=new char[4096];var result=new StringBuilder();
        int n;
        while((n=await stream.ReadAsync(buffer.AsMemory(),token))>0)
            if(result.Length<32001)result.Append(buffer,0,Math.Min(n,32001-result.Length));
        return result.ToString();
    }
    // ACP v1, one session per task. Deliberately advertise no client filesystem,
    // terminal, or authentication services. Only display public message chunks.
    internal static async Task<string> Acp(string folder,string task,TextReader input,TextWriter output,CancellationToken ct,Func<string,bool> confirm){
        string session=null;
        var answer=new StringBuilder();
        async Task Write(object frame){
            await output.WriteLineAsync(JsonSerializer.Serialize(frame).AsMemory(),ct);
            await output.FlushAsync(ct);
        }
        async Task<JsonElement> Request(int id,string method,object args){
            await Write(new{jsonrpc="2.0",id,method,@params=args});
            while(true){
                ct.ThrowIfCancellationRequested();
                var line=await input.ReadLineAsync(ct);
                if(line==null||line.Length>1024*1024)throw new InvalidOperationException("ACP 连接中断或回复过长。");
                if(string.IsNullOrWhiteSpace(line))continue;
                using var json=JsonDocument.Parse(line);
                var msg=json.RootElement;
                bool hasId=msg.TryGetProperty("id",out var rid);
                if(!msg.TryGetProperty("method",out var m)){
                    if(!hasId||rid.ValueKind!=JsonValueKind.Number||!rid.TryGetInt32(out var n)||n!=id)continue;
                    if(msg.TryGetProperty("error",out _)||!msg.TryGetProperty("result",out var res))
                        throw new InvalidOperationException("ACP "+method+" 失败，请核对客户端版本和登录状态。");
                    return res.Clone();
                }
                bool same=session!=null&&msg.TryGetProperty("params",out var data)&&
                    data.TryGetProperty("sessionId",out var sid)&&sid.GetString()==session;
                if(!hasId){
                    if(!same||m.GetString()!="session/update")continue;
                    var update=msg.GetProperty("params").GetProperty("update");
                    if(update.GetProperty("sessionUpdate").GetString()=="agent_message_chunk"&&
                       update.GetProperty("content") is var content&&content.GetProperty("type").GetString()=="text"&&answer.Length<32001)
                        answer.Append(Paths.Clip(content.GetProperty("text").GetString(),32001-answer.Length));
                    continue;
                }
                if(same&&m.GetString()=="session/request_permission"){
                    var permission=msg.GetProperty("params");
                    var allow=permission.GetProperty("options").EnumerateArray().FirstOrDefault(o=>o.GetProperty("kind").GetString()=="allow_once");
                    string detail=permission.GetProperty("toolCall").ToString();
                    bool yes=allow.ValueKind==JsonValueKind.Object&&detail.Length<=5000&&confirm(detail);
                    object outcome=yes?new{outcome="selected",optionId=allow.GetProperty("optionId").GetString()}:new{outcome="cancelled"};
                    await Write(new{jsonrpc="2.0",id=rid,result=new{outcome}});
                }else await Write(new{jsonrpc="2.0",id=rid,error=new{code=-32601,message="Unsupported client method"}});
            }
        }
        var hello=await Request(1,"initialize",new{protocolVersion=1,clientCapabilities=new{},clientInfo=new{name="StellarChat",version="1.9.14"}});
        if(hello.GetProperty("protocolVersion").GetInt32()!=1)throw new InvalidOperationException("Agent 不支持 ACP v1。");
        var created=await Request(2,"session/new",new{cwd=folder,mcpServers=Array.Empty<object>()});
        session=created.GetProperty("sessionId").GetString();
        if(string.IsNullOrWhiteSpace(session))throw new InvalidOperationException("ACP 未建立会话。");
        var reply=await Request(3,"session/prompt",new{sessionId=session,prompt=new[]{new{type="text",text=task}}});
        if(reply.GetProperty("stopReason").GetString()!="end_turn")throw new InvalidOperationException("Agent 已停止，任务可能尚未完成。");
        return answer.ToString();
    }
}
