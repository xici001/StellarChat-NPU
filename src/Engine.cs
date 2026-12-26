using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.Http.Json;
namespace Aemeath;
internal sealed record Line(string role,object content);
internal sealed class NoThinkingAnswer:Exception {}
internal sealed partial class Engine:IDisposable {
    internal static readonly string[] Sizes={"4B","2B","0.8B","9B"};
    internal static readonly string[] Devices={"NPU","GPU","CPU"};
    internal string Device {get;private set;}="NPU";
    internal static string Server(string device)=>Paths.R(device=="NPU"?@"runtime\flm.exe":$@"runtime-{device}\llama-server.exe");
    static string Gguf(string size,bool image)=>Paths.R($@"models\Qwen3.5-{size}-GGUF\"+(image?"mmproj-F16.gguf":$"Qwen3.5-{size}-Q4_K_M.gguf"));
    internal static bool Available(string size,string device)=>Devices.Contains(device)&&Sizes.Contains(size)&&File.Exists(Server(device))&&
        (device=="NPU"?Installed(size):File.Exists(Gguf(size,false))&&File.Exists(Gguf(size,true)));
    volatile bool gpuConfirmed;
    internal static readonly string[] Required={"config.json","model.q4nx","vision_weight.q4nx","tokenizer.json","tokenizer_config.json","chat_template.jinja"};
    internal static string Folder(string size)=>Paths.R(Path.Combine("models",$"Qwen3.5-{size}-NPU2"));
    internal static bool Installed(string size)=>Sizes.Contains(size)&&Required.All(f=>File.Exists(Path.Combine(Folder(size),f)));
    internal string Size {get;private set;}="4B";
    readonly bool forSpeech;
    string Model=>forSpeech?"qwen3-tts:1.7b-base":"qwen3.5:"+Size.ToLowerInvariant();
    internal void Select(string size,string device="NPU"){
        if(!Sizes.Contains(size)||!Devices.Contains(device))throw new ArgumentException("请选择支持的本地模型与设备。");
        if(Size==size&&Device==device)return;
        Stop();Size=size;Device=device;First=Tps=0;
    }
    readonly HttpClient client=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(95)};
    Process proc;
    readonly int testingPort;
    nint job;
    public int Port {get;private set;}
    public bool Loaded {get;private set;}
    public int Pid=>proc?.Id??0;
    public double Tps {get;private set;}
    public double First {get;private set;}
    public bool ReceivedReasoning {get;private set;}
    public bool ContinuedAnswer {get;private set;}
    public long LastMemory {get{if(proc==null||proc.HasExited)return 0;proc.Refresh();return proc.WorkingSet64;}}
    readonly SemaphoreSlim gate=new(1);
    bool disposed;
    public Engine(int test=0,bool speech=false){testingPort=test;forSpeech=speech;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern nint CreateJobObjectW(nint a,string name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint j,int info,nint ptr,uint len);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint j,nint p);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    // Terminate only the private FLM process when this client exits, including abnormal exits.
    void Own(Process p){
        nint h=CreateJobObjectW(0,null);if(h==0)return;
        var a=Marshal.AllocHGlobal(144);
        try{
            Marshal.Copy(new byte[144],0,a,144);Marshal.WriteInt32(a,16,0x2000);
            if(SetInformationJobObject(h,9,a,144)&&AssignProcessToJobObject(h,p.Handle))job=h;
            else CloseHandle(h);
        }finally{Marshal.FreeHGlobal(a);}
    }
    public void Stop(){
        Loaded=false;
        if(job!=0){CloseHandle(job);job=0;}
        if(proc!=null){
            try{if(!proc.HasExited&&!proc.WaitForExit(500)){proc.Kill();proc.WaitForExit(1500);}}catch{}
            proc.Dispose();proc=null;
        }
    }
    public void Dispose(){disposed=true;Stop();client.Dispose();}
    string Url(string path)=>"http://127.0.0.1:"+Port+path;
    void Start(){
        Stop();
        if(testingPort!=0){Port=testingPort;return;}
        if(!forSpeech&&!Available(Size,Device))throw new FileNotFoundException($"缺少本地依赖。请运行 Install.ps1 -Device {Device} -Model {Size}");
        using(var socket=new TcpListener(IPAddress.Loopback,0)){socket.Start();Port=((IPEndPoint)socket.LocalEndpoint).Port;}
        gpuConfirmed=false;
        var si=new ProcessStartInfo(Server(Device)){
            WorkingDirectory=Path.GetDirectoryName(Server(Device)),UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
        };
        string[] args=forSpeech?new[]{"serve",Model,"--backend","flm"}:
            Device=="NPU"?new[]{"serve",Model,"--backend","flm","--ctx-len","8192","--prefix-cache-mb","512","--prefix-slots","2","-r","2"}:
            new[]{"--model",Gguf(Size,false),"--mmproj",Gguf(Size,true),"--alias",Model,"--ctx-size","8192","--parallel","1",
                "--threads","4","--threads-batch","4","--no-webui","--jinja","-lv","4","--fit","off","--no-warmup","--device",Device=="GPU"?"Vulkan0":"none",
                "-ngl",Device=="GPU"?"99":"0"};
        foreach(string a in args)si.ArgumentList.Add(a);
        client.DefaultRequestHeaders.Authorization=null;
        if(Device!="NPU"){
            string key=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            si.ArgumentList.Add("--api-key");si.ArgumentList.Add(key);
            client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key);
        }
        if(Device=="CPU")si.ArgumentList.Add("--no-mmproj-offload");
        foreach(string a in new[]{"--host","127.0.0.1","--port",Port.ToString()})si.ArgumentList.Add(a);
        si.Environment["FLM_MODEL_PATH"]=Path.TrimEndingDirectorySeparator(Paths.Root);
        si.Environment["FLM_CONFIG_PATH"]=Paths.R(@"runtime\model_list.json");
        string tmp=Paths.D(@"logs\tmp");Directory.CreateDirectory(tmp);
        si.Environment["TEMP"]=si.Environment["TMP"]=tmp;
        proc=new Process{StartInfo=si};
        proc.OutputDataReceived+=(_,e)=>{};
        proc.ErrorDataReceived+=(_,e)=>{
            if(Loaded||e.Data==null)return;
            if(Device=="GPU"&&Regex.IsMatch(e.Data,@"offloaded\s+[1-9]\d*/\d+ layers to GPU",RegexOptions.IgnoreCase))gpuConfirmed=true;
            if(Regex.IsMatch(e.Data,"failed|error|missing|invalid|offloaded",RegexOptions.IgnoreCase))Paths.Log(Device+" "+Paths.Clip(e.Data,180));
        };
        proc.Start();Own(proc);proc.BeginOutputReadLine();proc.BeginErrorReadLine();
        Paths.Log($"启动 {Device} pid {proc.Id} · 127.0.0.1:{Port}");
    }
    async Task<bool> Probe(CancellationToken token){
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(token);cts.CancelAfter(1500);
        try{
            using var res=await client.GetAsync(Url(forSpeech?"/v1/models":Device=="NPU"?"/api/ps":"/health"),cts.Token);
            if(!res.IsSuccessStatusCode)return false;
            if(forSpeech)return true;
            using var json=JsonDocument.Parse(await res.Content.ReadAsStringAsync(cts.Token));
            if(Device!="NPU"){
                if(json.RootElement.GetProperty("status").GetString()!="ok")return false;
                if(Device=="GPU"&&!gpuConfirmed)throw new InvalidOperationException("未能验证 Vulkan 模型层已加载到显卡，请检查显卡驱动。");
                return true;
            }
            return json.RootElement.GetProperty("models").EnumerateArray().Any(m=>m.GetProperty("model").GetString()==Model && m.GetProperty("details").GetProperty("device").GetString()=="npu");
        }catch(Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException){return false;}
    }
    internal async Task<byte[]> SpeakNpu(string text,int volume,CancellationToken ct){
        if(!forSpeech)throw new InvalidOperationException();
        await Ready(ct);
        string dir=Paths.R(@"voices\ONNX_aimisiV2");
        var body=new {model=Model,input=text,language="chinese",response_format="pcm",seed=42,
            ref_audio=Convert.ToBase64String(File.ReadAllBytes(Path.Combine(dir,"reference.wav"))),
            ref_text=File.ReadAllText(Path.Combine(dir,"reference.txt")).Trim()};
        using var response=await client.PostAsJsonAsync(Url("/v1/audio/speech"),body,ct);
        response.EnsureSuccessStatusCode();
        var data=await response.Content.ReadAsByteArrayAsync(ct);
        if(data.Length<1000||data.Length>24_000_000||data.Length%2!=0)throw new InvalidDataException();
        using var stream=new MemoryStream(44+data.Length);
        using var writer=new BinaryWriter(stream);
        writer.Write("RIFF"u8);writer.Write(36+data.Length);writer.Write("WAVEfmt "u8);writer.Write(16);
        writer.Write((short)1);writer.Write((short)1);writer.Write(24000);writer.Write(48000);writer.Write((short)2);writer.Write((short)16);
        writer.Write("data"u8);writer.Write(data.Length);
        for(int i=0;i<data.Length;i+=2)writer.Write((short)(BitConverter.ToInt16(data,i)*Math.Clamp(volume,0,100)/100));
        return stream.ToArray();
    }
    public async Task Ready(CancellationToken token=default){
        await gate.WaitAsync(token);
        try{
            ObjectDisposedException.ThrowIf(disposed,this);
            if(Loaded && (testingPort!=0||proc is {HasExited:false}))return;
            if(testingPort!=0||proc==null||proc.HasExited) Start();
            var sw=Stopwatch.StartNew();
            while(sw.Elapsed.TotalSeconds<85){
                token.ThrowIfCancellationRequested();
                if(disposed)throw new OperationCanceledException();
                if(proc!=null&&proc.HasExited){Loaded=false;throw new InvalidOperationException($"{Device} 引擎未启动，退出码 {proc.ExitCode}。请查看日志后重试。");}
                if(await Probe(token)){Loaded=true;Paths.Log(Device+" 已核实 · "+Model);return;}
                await Task.Delay(350,token);
            }
            Stop();throw new TimeoutException(Device+" 加载超时，请关闭其他推理程序后重试。");
        }finally{gate.Release();}
    }
    // FLM puts its reasoning in a separate SSE field. Also suppress inline tags even if
    // split across packets, so no intermediate text can reach the UI, database or log.
    internal static string VisibleAnswer(string content){
        if(!content.Contains('<'))return content.Trim();
        int special=content.IndexOf("<|",StringComparison.Ordinal);
        if(special>=0)content=content[..special];
        content=Regex.Replace(content,@"(?is)<think>.*?(?:</think>|\z)","").Trim();
        int i=content.LastIndexOf('<');
        if(i>=0&&"<think>".StartsWith(content[i..],StringComparison.OrdinalIgnoreCase))content=content[..i];
        return content.Trim();
    }
    public async Task<string> Send(List<Line> messages, Action<string> stream, CancellationToken cancel, bool image=false,int limit=230,bool precise=false,bool think=false,bool assistant=false){
        await Ready(cancel);
        if(testingPort==0 && (proc==null||proc.HasExited))throw new InvalidOperationException("引擎已退出，请重新发送。");
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        linked.CancelAfter(TimeSpan.FromSeconds(think?120:95));
        var ct=linked.Token;
        ReceivedReasoning=ContinuedAnswer=false;Tps=0;First=0;
        if(think && messages.Count>0 && messages[0].role=="system"){
            messages=new List<Line>(messages);
            messages[0]=new Line("system",messages[0].content+(assistant?
                "\n简短核对目标、证据和工具参数，严格遵循要求的输出格式，不输出思考过程。":
                "\n优先解决对方刚问的问题。计算时先列式并核对单位，倾诉时先理解对方此刻的心情。简短思考，不复述设定。最终只发送自然的聊天回复。"));
        }
        var body=new {model=Model,messages,stream=true,stream_options=new{include_usage=true},think,chat_template_kwargs=new{enable_thinking=think},
            max_tokens=limit+(think?1664:0),temperature=think?1.0:precise?0.24:image?0.48:0.76,
            top_p=think?0.95:0.85,top_k=20,presence_penalty=think?1.5:precise?0.1:0.55};
        var wall=Stopwatch.StartNew();
        // Only the text endpoint accepts an assistant prefix. The image path always
        // stays on the multimodal endpoint, including when a manual skip is requested.
        var scratch=think&&!image&&messages.All(m=>m.content is string)?new StringBuilder():null;
        string answer;
        try{
            answer=await ReadReply(body,false,think,scratch,wall,stream,ct);
            if(answer.Length==0&&scratch is {Length:>0}){
                ct.ThrowIfCancellationRequested();
                ContinuedAnswer=true;
                var tail=new {model=Model,prompt=AnswerPrefix(messages,scratch),stream=true,stream_options=new{include_usage=true},
                    max_tokens=limit,temperature=precise?0.3:0.55,top_p=0.9,top_k=20,presence_penalty=0.45};
                scratch.Clear();
                answer=await ReadReply(tail,true,true,null,wall,stream,ct);
            }
        }finally{scratch?.Clear();}
        if(think&&answer.Length==0)throw new NoThinkingAnswer();
        if(answer.Length==0)throw new InvalidOperationException("没有收到完整回复，请重试。");
        Paths.Log($"本地推理 {(image?"截图":"文字")} · {(ContinuedAnswer?"思考后续答":think?"思考":"快速")} · 正文首字 {First:F2}s"+(Tps>0?$" · {Tps:F1} tokens/s":""));
        return answer;
    }
    // Match the installed Qwen3.5 chat_template.jinja for text-only turns. A bounded
    // thought can be completed on the same model, without adding a fabricated chat turn.
    static string AnswerPrefix(List<Line> messages,StringBuilder scratch){
        static string Safe(string s)=>s.Trim().Replace("<|","〈｜").Replace("|>","｜〉")
            .Replace("<think>","〈think〉",StringComparison.OrdinalIgnoreCase)
            .Replace("</think>","〈/think〉",StringComparison.OrdinalIgnoreCase);
        var prefix=new StringBuilder();
        foreach(var m in messages){
            if(m.role is not ("user" or "assistant" or "system")||m.content is not string s)throw new NoThinkingAnswer();
            prefix.Append("<|im_start|>").Append(m.role).Append('\n').Append(Safe(s)).Append("<|im_end|>\n");
        }
        prefix.Append("<|im_start|>assistant\n<think>\n").Append(Safe(scratch.ToString())).Append("\n</think>\n\n");
        return prefix.ToString();
    }
    async Task<string> ReadReply(object body,bool continuation,bool think,StringBuilder scratch,Stopwatch wall,Action<string> stream,CancellationToken ct){
        using var req=new HttpRequestMessage(HttpMethod.Post,Url(continuation?"/v1/completions":"/v1/chat/completions")){Content=JsonContent.Create(body)};
        using var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        if(think&&res.StatusCode==HttpStatusCode.BadRequest)throw new NoThinkingAnswer();
        if(!res.IsSuccessStatusCode)throw new InvalidOperationException($"推理请求失败（{(int)res.StatusCode}），请缩短文字或选取较小画面。");
        using var rd=new StreamReader(await res.Content.ReadAsStreamAsync(ct),Encoding.UTF8);
        var sb=new StringBuilder();bool ended=false;
        var thoughtTime=new Stopwatch();
        string answer="";
        while(await rd.ReadLineAsync(ct) is string line){
            if(!line.StartsWith("data:"))continue;
            string data=line[5..].Trim();if(data=="[DONE]"){ended=true;break;}
            if(data.Length==0)continue;
            using var doc=JsonDocument.Parse(data);var root=doc.RootElement;
            if(root.TryGetProperty("usage",out var u)&&u.ValueKind==JsonValueKind.Object){
                if(u.TryGetProperty("decoding_speed_tps",out var speed)&&speed.ValueKind==JsonValueKind.Number)Tps=speed.GetDouble();
            }
            if(!root.TryGetProperty("choices",out var ch)||ch.GetArrayLength()==0) continue;
            if(ch[0].TryGetProperty("finish_reason",out var end)&&end.ValueKind==JsonValueKind.String)ended=true;
            JsonElement c;
            if(continuation){
                if(!ch[0].TryGetProperty("text",out c)||c.ValueKind!=JsonValueKind.String)continue;
            }else{
                if(!ch[0].TryGetProperty("delta",out var delta)||delta.ValueKind!=JsonValueKind.Object)continue;
                if(delta.TryGetProperty("reasoning_content",out var reason)&&reason.ValueKind==JsonValueKind.String&&!reason.ValueEquals("")){
                    ReceivedReasoning=true;
                    if(scratch!=null&&answer.Length==0){
                        if(!thoughtTime.IsRunning)thoughtTime.Start();
                        scratch.Append(reason.GetString());
                    }
                }
                if(!delta.TryGetProperty("content",out c)||c.ValueKind!=JsonValueKind.String||c.ValueEquals("")){
                    if(scratch is {Length:>0}&&answer.Length==0&&thoughtTime.Elapsed.TotalSeconds>=20)return "";
                    continue;
                }
            }
            sb.Append(c.GetString());
            string next=VisibleAnswer(sb.ToString());
            if(next.Length==0||next==answer)continue;
            if(First==0)First=wall.Elapsed.TotalSeconds;
            answer=next;stream?.Invoke(answer);
        }
        ct.ThrowIfCancellationRequested();
        if(!ended)throw new InvalidOperationException("没有收到完整回复，请重试。");
        return answer;
    }
}
