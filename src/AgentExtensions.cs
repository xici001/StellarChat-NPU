using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Net.Http;

namespace Aemeath;

internal static class LocalProcess {
    internal static string PowerShell=>Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    internal static Task<string> Shell(string cwd,string command,CancellationToken token){
        var setup="[Console]::OutputEncoding=$OutputEncoding=[Text.UTF8Encoding]::new($false)\n$ProgressPreference='SilentlyContinue'\n$ErrorActionPreference='Stop'\n";
        return Run(PowerShell,new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command",setup+command},cwd,"",token);
    }
    static async Task<string> Read(StreamReader stream,CancellationToken token){
        char[] buffer=new char[4096];int len;var result=new StringBuilder();
        while((len=await stream.ReadAsync(buffer.AsMemory(),token))>0){
            if(result.Length<12001)result.Append(buffer,0,Math.Min(len,12001-result.Length));
        }
        return Paths.Clip(result.ToString(),12000);
    }
    internal static async Task<string> Run(string exe,IEnumerable<string> args,string cwd,string input,CancellationToken token){
        var encoding=new UTF8Encoding(false);
        var start=new ProcessStartInfo(exe){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=encoding,StandardErrorEncoding=encoding,StandardInputEncoding=encoding};
        foreach(var item in args)start.ArgumentList.Add(item);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        var ct=timeout.Token;ct.ThrowIfCancellationRequested();
        using var proc=Process.Start(start)??throw new InvalidOperationException("无法启动工具。");
        void Stop(){try{if(!proc.HasExited)proc.Kill(true);}catch{}}
        using var registration=ct.Register(Stop);
        try{
            var output=Read(proc.StandardOutput,ct);var errors=Read(proc.StandardError,ct);
            if(input.Length>0)await proc.StandardInput.WriteLineAsync(input.AsMemory(),ct);
            proc.StandardInput.Close();
            await proc.WaitForExitAsync(ct);
            string result=await output,err=await errors;
            return (proc.ExitCode==0?"执行成功":"工作台 · 退出码 "+proc.ExitCode)+"\n"+result+(err.Length>0?"\n"+err:"");
        }finally{Stop();}
    }
}

internal static class AgentExtensions {
    internal sealed record Definition(string Name,string Command,string[] Args,string Url,string Description,string Origin,Dictionary<string,string> Env);
    internal static Dictionary<string,Definition> Catalog(string folder,string kind){
        var entries=new Dictionary<string,Definition>(StringComparer.OrdinalIgnoreCase);
        bool mcp=kind=="MCP";
        var workspace=new Workspace(folder,WorkPermission.Workspace);
        foreach(var name in Directory.EnumerateFiles(workspace.Root,"*.json").Where(f=>f.EndsWith(mcp?".mcp.json":".plugin.json",StringComparison.OrdinalIgnoreCase)||
            mcp&&Path.GetFileName(f).Equals("mcp.json",StringComparison.OrdinalIgnoreCase)).Take(32)){
            if(new FileInfo(workspace.Resolve(name)).Length>128*1024)throw new InvalidOperationException("扩展配置过大。");
            using var data=JsonDocument.Parse(File.ReadAllText(name));
            void Register(string key,JsonElement d){
                string Str(string s)=>d.TryGetProperty(s,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():"";
                if(!Regex.IsMatch(key,@"^[\w.-]{1,60}$"))throw new InvalidOperationException("配置名称请使用中文、字母、数字、点、下划线或横线。");
                string cmd=Str("command"),url=Str("url");
                var args=d.TryGetProperty("args",out var a)?a.EnumerateArray().Select(t=>t.GetString()??"").ToArray():Array.Empty<string>();
                Dictionary<string,string> env=mcp&&d.TryGetProperty("env",out var e)?e.Deserialize<Dictionary<string,string>>():null;
                if(url!=""){
                    if(!mcp||!Uri.TryCreate(url,UriKind.Absolute,out var u)||u.UserInfo.Length!=0||u.Query.Length!=0||u.Scheme!="https"&&!(u.IsLoopback&&u.Scheme=="http"))
                        throw new InvalidOperationException("MCP 支持 HTTPS 或本机回环 HTTP 服务，地址中请勿包含密钥。");
                }else{
                    if(cmd.Equals("powershell.exe",StringComparison.OrdinalIgnoreCase))cmd=LocalProcess.PowerShell;
                    if(string.IsNullOrWhiteSpace(cmd))throw new InvalidOperationException("缺少扩展程序路径。");
                    if(cmd.Contains('/')||cmd.Contains('\\'))cmd=Path.GetFullPath(cmd,workspace.Root);
                    else{
                        var bin=Path.HasExtension(cmd)?cmd:cmd+".exe";
                        cmd=(Environment.GetEnvironmentVariable("PATH")??"").Split(';').Where(Path.IsPathFullyQualified).Select(p=>Path.Combine(p,bin)).FirstOrDefault(File.Exists);
                    }
                    if(cmd==null||!Regex.IsMatch(cmd,@"^[a-zA-Z]:\\.+\.exe$",RegexOptions.IgnoreCase)||!File.Exists(cmd))
                        throw new InvalidOperationException("扩展 "+key+" 需要有效的本机 EXE 路径。");
                }
                if(!entries.TryAdd(key,new(key,cmd,args,url,Str("description"),name,env)))throw new InvalidOperationException("存在重复扩展名 "+key);
            }
            var root=data.RootElement;
            if(mcp&&root.TryGetProperty("mcpServers",out var servers)){
                foreach(var server in servers.EnumerateObject())Register(server.Name,server.Value);
            }else Register(root.GetProperty("name").GetString(),root);
        }
        return entries;
    }
    internal static async Task<string> Invoke(string folder,string kind,string input,Func<string,bool> agree,CancellationToken ct){
        bool mcp=kind=="MCP";
        var catalog=Catalog(folder,kind);
        if(input.Trim()=="")return catalog.Count==0?"没有找到 "+kind+" 配置。":"已配置的 "+kind+"\n"+string.Join("\n",catalog.Values.Select(x=>x.Name+"  "+x.Description));
        var parts=Regex.Split(input.Trim(),@"\s+");
        if(!catalog.TryGetValue(parts[0],out var def))return "工作台 · 找不到该扩展，请先发送 /"+kind+" 查看名称。";
        string toolName=mcp&&parts.Length>1?parts[1]:"";
        string json=input.Trim()[parts[0].Length..].TrimStart()[toolName.Length..].Trim();
        if(json=="")json="{}";
        Dictionary<string,object> args;
        try{args=JsonSerializer.Deserialize<Dictionary<string,object>>(json)??throw new JsonException();}
        catch(JsonException){throw new InvalidOperationException("扩展参数应为一个 JSON 对象。");}
        string summary=def.Url!=""?def.Url:def.Command+"\n"+string.Join(" ",def.Args);
        if(!agree($"{kind}  ·  {def.Name}  {toolName}\n配置文件\n{def.Origin}\n\n{summary}\n\n参数\n{json}\n\n只运行你信任的扩展。它可使用当前用户权限操作电脑和联网，继续吗？"))return "已取消这次操作。";
        if(!mcp)return await LocalProcess.Run(def.Command,def.Args,folder,JsonSerializer.Serialize(args),ct);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(45));var token=limit.Token;
        IClientTransport transport=def.Url!=""
            ?new HttpClientTransport(new HttpClientTransportOptions{Endpoint=new Uri(def.Url),Name=def.Name,TransportMode=HttpTransportMode.StreamableHttp})
            :new StdioClientTransport(new StdioClientTransportOptions{Command=def.Command,Arguments=def.Args,WorkingDirectory=folder,Name=def.Name,EnvironmentVariables=def.Env});
        await using var client=await McpClient.CreateAsync(transport,cancellationToken:token);
        if(toolName==""){
            var list=await client.ListToolsAsync(cancellationToken:token);
            return def.Name+" 可用工具\n"+string.Join("\n",list.Take(30).Select(t=>t.Name+"  "+Paths.Clip(t.Description,120)+"  "+Paths.Clip(t.JsonSchema.GetRawText(),280)));
        }
        var result=await client.CallToolAsync(toolName,args,cancellationToken:token);
        var text=string.Join("\n",result.Content.OfType<TextContentBlock>().Select(t=>t.Text));
        if(text.Length==0)text=result.StructuredContent?.GetRawText()??"工具没有返回文本。";
        return (result.IsError==true?"工作台 · MCP 返回错误\n":"MCP · "+toolName+"\n")+Paths.Clip(text,10000);
    }
}
