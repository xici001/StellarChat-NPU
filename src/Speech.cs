using NAudio.Wave;
using System.Windows.Threading;

namespace Aemeath;
internal sealed record VoiceChoice(string Id,string Label){
    public override string ToString()=>Label;
}

// All process ownership and playback decisions run on the WPF dispatcher. The
// dedicated child receives UTF-8 JSON over pipes and never writes a chat WAV file.
internal sealed partial class Speech:IDisposable {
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
    internal static bool HasGpu=>File.Exists(Paths.R(@"voices\directml\onnxruntime\__init__.py"));
    internal static string Route(string device)=>device switch{
        "NPU"=>NpuAvailable?"优先使用 Qwen3-TTS 参考音色。失败时用本地 CPU 音色。":"未检测到 FLM 的 NPU 语音模型，将使用本地 CPU 音色。",
        "GPU"=>HasGpu?"DirectML 加速部分语音模型，其他步骤仍用 CPU。":"尚未安装语音 DirectML 组件，请按语音说明安装。",
        _=>"CPU 本地合成，首次需加载。空闲 90 秒后释放。"
    };
    internal static bool HasPack=>new[]{@"voices\python\python.exe",@"voices\worker.py",
        @"voices\ONNX_aimisiV2\infer.py",@"voices\ONNX_aimisiV2\reference.wav",
        @"voices\ONNX_aimisiV2\manifest.json"}.All(f=>File.Exists(Paths.R(f)));
    readonly DispatcherTimer idle=new(){Interval=TimeSpan.FromSeconds(90)};
    Process worker;
    dynamic windows;
    IWavePlayer player;
    CancellationTokenSource synthesizing;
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
        si.ArgumentList.Add("--warm");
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
        var own=active;active=null;
        bool pending=own!=null&&synthesizing==own;
        try{player?.Stop();}catch(Exception){}
        own?.Cancel();
        // An unfinished pipe read must never become the next turn's reply.
        if(unload||pending)Unload();
        else if(Loaded){idle.Stop();idle.Start();}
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
    public void Dispose(){Stop();npu.Dispose();if(windows!=null){Marshal.FinalReleaseComObject(windows);windows=null;}}
}
