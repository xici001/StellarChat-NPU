using NAudio.Wave;
namespace Aemeath;

// PCM16 at 16 kHz. Only the current, explicitly requested utterance is kept.
internal sealed class Utterance {
    const int Rate=16000;
    readonly MemoryStream buffer=new();
    int voiced,quiet;
    internal bool Enough=>voiced>=Rate/5;
    internal bool Append(byte[] pcm,int bytes){
        if(bytes<2)return false;
        int samples=bytes/2;
        double squares=0;
        for(int i=0;i<samples;i++){
            double x=BitConverter.ToInt16(pcm,i*2);
            squares+=x*x;
        }
        bool speech=Math.Sqrt(squares/samples)>320;
        if(speech){voiced+=samples;quiet=0;}else quiet+=samples;
        buffer.Write(pcm,0,bytes);
        return buffer.Length>=Rate*2*28 || (Enough?quiet>=Rate*1.2:buffer.Length>=Rate*2*9);
    }
    internal byte[] Finish(){
        if(!Enough)return Array.Empty<byte>();
        using var result=new MemoryStream();
        buffer.Position=0;
        using(var pcm=new RawSourceWaveStream(buffer,new WaveFormat(Rate,16,1)))
            WaveFileWriter.WriteWavFileToStream(result,pcm);
        return result.ToArray();
    }
}

internal static class Microphone {
    const string Model="ggml-small-q5_1.bin";
    static string Cli=>Paths.R(@"speech-input\engine\Release\whisper-cli.exe");
    internal static bool Installed=>File.Exists(Cli)&&File.Exists(Paths.R(@"speech-input\"+Model));

    internal static async Task<byte[]> Listen(CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var recording=new Utterance();
        var finished=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var input=new WaveInEvent{DeviceNumber=-1,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=50,NumberOfBuffers=3};
        input.DataAvailable+=(_,e)=>{
            if(finished.Task.IsCompleted||ct.IsCancellationRequested)return;
            try{
                if(recording.Append(e.Buffer,e.BytesRecorded))finished.TrySetResult(recording.Finish());
            }catch(Exception ex){finished.TrySetException(ex);}
        };
        input.RecordingStopped+=(_,e)=>finished.TrySetException(e.Exception??new IOException("麦克风已断开。"));
        input.StartRecording();
        try{return await finished.Task.WaitAsync(TimeSpan.FromSeconds(32),ct);}
        finally{input.StopRecording();}
    }

    internal static async Task<string> Transcribe(byte[] wav,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(wav.Length<100)return "";
        var start=new ProcessStartInfo(Cli){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Paths.R("speech-input")
        };
        // A relative model path also works on machines with a non-ASCII install path.
        foreach(string arg in new[]{"-m",Model,"-nt","-np","-ng","-l","zh","-t","4","--prompt","以下是普通话简体中文。","-otxt","-of","-","-f","-"})
            start.ArgumentList.Add(arg);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(80));
        using var process=Process.Start(start);
        var token=timeout.Token;
        try{
            var output=process.StandardOutput.ReadToEndAsync(token);
            var errors=process.StandardError.ReadToEndAsync(token);
            await process.StandardInput.BaseStream.WriteAsync(wav,token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            await errors;
            string line=(await output).Trim();
            if(process.ExitCode!=0)throw new IOException("语音识别未完成。");
            line=Regex.Replace(line,@"\s+"," ").Trim();
            if(line.Length==0||Regex.IsMatch(line,@"^\[.*\]$|^\(.*\)$|^（.*）$")||!line.Any(char.IsLetterOrDigit))return "";
            return Paths.Clip(line,1150);
        }finally{
            try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}
        }
    }
}
