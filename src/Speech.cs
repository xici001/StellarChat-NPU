using System.Media;
using System.Windows.Threading;

namespace Aemeath;
internal sealed record VoiceChoice(string Id,string Label){
    public override string ToString()=>Label;
}

// All process ownership and playback decisions run on the WPF dispatcher. The
// dedicated child receives UTF-8 JSON over pipes and never writes a chat WAV file.
internal sealed class Speech:IDisposable {
    internal const string PackId="local:aimisi-v2";
    readonly Engine npu=new(speech:true);
    bool fallback;
    internal string ActiveDevice {get;private set;}="";
    internal static bool NpuAvailable {
        get{
            try{
                return File.Exists(Engine.Server("NPU"))&&
                    File.Exists(Paths.R(@"models\Qwen3-TTS-12Hz-1.7B-Base-NPU2\model.q4nx"))&&
                    File.ReadAllText(Paths.R(@"runtime\model_list.json")).Contains("qwen3-tts",StringComparison.OrdinalIgnoreCase);
            }catch(IOException){return false;}
        }
    }
    internal static string Route(string device)=>device switch{
        "NPU"=>NpuAvailable?"优先使用 Qwen3-TTS 参考音色。失败时用本地 CPU 音色。":"未检测到 FLM 的 NPU 语音模型，将使用本地 CPU 音色。",
        "GPU"=>File.Exists(Paths.R(@"voices\directml\onnxruntime\__init__.py"))?"DirectML 加速部分语音模型，其他步骤仍用 CPU。":"尚未安装语音 DirectML 组件，请按语音说明安装。",
        _=>"CPU 本地合成，首次需加载。空闲 90 秒后释放。"
    };
    internal static bool HasPack=>new[]{@"voices\python\python.exe",@"voices\worker.py",
        @"voices\ONNX_aimisiV2\infer.py",@"voices\ONNX_aimisiV2\reference.wav",
        @"voices\ONNX_aimisiV2\manifest.json"}.All(f=>File.Exists(Paths.R(f)));
    readonly DispatcherTimer idle=new(){Interval=TimeSpan.FromSeconds(90)};
    Process worker;
    dynamic windows;
    SoundPlayer player;
    CancellationTokenSource active;
    internal bool Playing=>active!=null;
    internal bool Loaded=>worker is {HasExited:false}||npu.Loaded;
    internal long WorkingSet{get{if(worker is not {HasExited:false})return npu.LastMemory;worker.Refresh();return worker.WorkingSet64;}}
    public Speech(){idle.Tick+=(_,_)=>Unload();}
    public List<VoiceChoice> Choices(){
        var list=new List<VoiceChoice>();
        if(HasPack)list.Add(new(PackId,"爱弥斯 · 中文（本地合成）"));
        try{
            windows??=Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice",true));
            dynamic voices=windows.GetVoices();
            for(int i=0;i<voices.Count;i++){
                dynamic item=voices.Item(i);
                list.Add(new((string)item.Id,"Windows · "+(string)item.GetDescription()));
            }
        }catch(COMException){}catch(TypeLoadException){}
        return list;
    }
    void EnsureWorker(string device){
        idle.Stop();
        if(Loaded&&ActiveDevice==device)return;
        if(Loaded)Unload();
        if(!HasPack)throw new InvalidOperationException("未找到爱弥斯本地音色包。");
        worker?.Dispose();
        var si=new ProcessStartInfo(Paths.R(@"voices\python\python.exe")){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Paths.R("voices"),
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        foreach(string arg in new[]{"-I","-B","-X","utf8",Paths.R(@"voices\worker.py")})si.ArgumentList.Add(arg);
        if(device=="GPU")si.ArgumentList.Add("--gpu");
        string tmp=Paths.D(@"logs\voice-tmp");Directory.CreateDirectory(tmp);
        si.Environment["TEMP"]=si.Environment["TMP"]=tmp;
        worker=Process.Start(si);
        ActiveDevice=device;
        worker.ErrorDataReceived+=(_,_)=>{};worker.BeginErrorReadLine();
        try{worker.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}
    }
    void Unload(){
        idle.Stop();
        npu.Stop();ActiveDevice="";fallback=false;
        if(worker==null)return;
        try{if(!worker.HasExited)worker.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        worker.Dispose();worker=null;
    }
    internal void Stop(bool unload=true){
        active?.Cancel();
        if(player!=null)player.Stop();
        if(windows!=null)try{windows.Speak("",3);}catch(COMException){}
        if(unload||active!=null&&player==null)Unload();
        active=null;
    }
    internal async Task<byte[]> Synthesize(string text,Profile p,CancellationToken ct){
        idle.Stop();
        if(p.SpeechDevice=="NPU"&&!fallback){
            if(NpuAvailable){
                if(Loaded&&ActiveDevice!="NPU")Unload();
                using var attempt=CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(TimeSpan.FromSeconds(45));
                try{
                    var audio=await npu.SpeakNpu(text,p.Volume,attempt.Token);
                    ActiveDevice="NPU";return audio;
                }catch(Exception) when(!ct.IsCancellationRequested){npu.Stop();}
            }
            fallback=true;
            Paths.Log("语音 NPU 不可用，使用 CPU · 保留所选音色");
        }
        ct.ThrowIfCancellationRequested();
        EnsureWorker(p.SpeechDevice=="GPU"?"GPU":"CPU");
        var child=worker;
        using var time=CancellationTokenSource.CreateLinkedTokenSource(ct);
        time.CancelAfter(TimeSpan.FromSeconds(100));
        var message=JsonSerializer.Serialize(new{text,volume=Math.Clamp(p.Volume,0,100)/100.0,speed=p.Speed});
        await child.StandardInput.WriteLineAsync(message.AsMemory(),time.Token);
        await child.StandardInput.FlushAsync(time.Token);
        var line=await child.StandardOutput.ReadLineAsync(time.Token);
        ct.ThrowIfCancellationRequested();
        if(line==null)throw new IOException("语音进程已退出。");
        using var result=JsonDocument.Parse(line);
        if(!result.RootElement.TryGetProperty("wav",out var data))throw new InvalidDataException("未能合成这句话。");
        var bytes=data.GetBytesFromBase64();
        if(bytes.Length<44 || bytes.Length>32_000_000 || !bytes.AsSpan(0,4).SequenceEqual("RIFF"u8))throw new InvalidDataException();
        return bytes;
    }
    internal async Task Play(string message,Profile p,Action<string> status){
        Stop(false);
        using var own=new CancellationTokenSource();
        active=own;var ct=own.Token;
        try{
            if(p.Voice==PackId){
                status(Loaded?"正在合成语音…":"正在加载音色…");
                foreach(var segment in Regex.Matches(message,@"(?s).{1,105}(?:[。？！\n]|$)|.{1,105}").Select(x=>x.Value)){
                    ct.ThrowIfCancellationRequested();
                    if(!Regex.IsMatch(segment,@"[0-9a-zA-Z\u3400-\u9fff]"))continue;
                    var bytes=await Synthesize(segment,p,ct);
                    ct.ThrowIfCancellationRequested();
                    using var memory=new MemoryStream(bytes);
                    using var sound=new SoundPlayer(memory);
                    player=sound;status("正在朗读 · "+ActiveDevice);
                    try{await Task.Run(()=>{ct.ThrowIfCancellationRequested();sound.PlaySync();},ct);}
                    finally{if(player==sound)player=null;}
                }
            }else{
                if(!Choices().Any(v=>v.Id==p.Voice))throw new InvalidOperationException("请在设置中选择已安装的音色。");
                dynamic voices=windows.GetVoices();
                for(int i=0;i<voices.Count;i++){
                    dynamic item=voices.Item(i);
                    if((string)item.Id!=p.Voice)continue;
                    windows.Voice=item;
                    windows.Volume=Math.Clamp(p.Volume,0,100);
                    windows.Rate=Math.Clamp((int)Math.Round((p.Speed-1)*10),-3,3);
                    status("正在朗读");
                    windows.Speak(message,19); // async, purge, literal text (no XML)
                    while(!(bool)windows.WaitUntilDone(0))await Task.Delay(80,ct);
                    return;
                }
                throw new InvalidOperationException("找不到所选音色。");
            }
        }catch(Exception) when(ct.IsCancellationRequested){}
        catch{if(worker!=null)Unload();throw;}
        finally{
            if(active==own){active=null;if(Loaded)idle.Start();status("");}
        }
    }
    public void Dispose(){Stop();npu.Dispose();if(windows!=null){Marshal.FinalReleaseComObject(windows);windows=null;}}
}
