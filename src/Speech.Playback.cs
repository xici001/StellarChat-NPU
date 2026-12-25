using NAudio.Wave;
namespace Aemeath;

internal sealed partial class Speech {
    internal sealed record Clip(byte[] Pcm,int Rate);
    internal bool TestingSilent {get;set;}
    internal bool TestPcmClock {get;set;}
    internal Action<string,int> Observe;
    internal void Prime(Profile p){
        if(p.Voice!=PackId||Loaded||p.SpeechDevice=="NPU"&&NpuAvailable)return;
        try{
            EnsureWorker(p.SpeechDevice=="GPU"?"GPU":"CPU");
            idle.Start();
        }catch(Exception){Unload();} // A failed warm-up still gets a normal synthesis attempt.
    }

    internal Task Play(string message,Profile p,Action<string> status){
        var line=new ReadAlong(_=>{});
        line.Feed(message,true);
        return Read(line,p,status);
    }

    // Use one synthesis request at a time. While the device is playing the
    // current clause, the worker can already render the next one.
    internal async Task Read(ReadAlong line,Profile p,Action<string> status){
        Stop(false);idle.Stop();
        using var own=new CancellationTokenSource();
        active=own;
        var ct=own.Token;
        Task playing=Task.CompletedTask;
        try{
            await foreach(var part in line.Parts.ReadAllAsync(ct)){
                ct.ThrowIfCancellationRequested();
                bool chinese=p.Voice==PackId||p.Voice.Contains("zh-",StringComparison.OrdinalIgnoreCase)
                    ||p.Voice.Contains("zh_",StringComparison.OrdinalIgnoreCase);
                SpeechText spoken=SpeechCues.Prepare(part.Text,chinese);
                if(!spoken.HasWords){
                    await playing;ct.ThrowIfCancellationRequested();
                    line.Display(part.Full);
                    continue;
                }
                if(playing.IsCompleted)status("正在准备语音…");
                Clip clip;
                synthesizing=own;
                Observe?.Invoke("synthesize",part.Before.Length);
                try{
                    clip=p.Voice==PackId?Decode(await Synthesize(spoken.Voice,p,ct)):await WindowsClip(spoken.Voice,p,ct);
                }finally{if(synthesizing==own)synthesizing=null;}
                ct.ThrowIfCancellationRequested();
                await playing;
                ct.ThrowIfCancellationRequested();
                status("正在朗读 · "+(p.Voice==PackId?ActiveDevice:"CPU"));
                async Task PlayPart(){
                    try{await PlayClip(clip,part,spoken,line,ct);}
                    catch(Exception error) when(!ct.IsCancellationRequested){
                        // Wake a consumer waiting for the next clause if the output device fails.
                        line.PlaybackFailed(error);throw;
                    }
                }
                playing=PlayPart();
            }
            await playing;
        }catch(Exception) when(ct.IsCancellationRequested){}
        catch{
            if(own==active)Stop();
            throw;
        }finally{
            if(!playing.IsCompletedSuccessfully)try{await playing;}catch(Exception) when(ct.IsCancellationRequested){}
            if(active==own){active=null;if(Loaded)idle.Start();status("");}
        }
    }

    static Clip Decode(byte[] wav){
        using var file=new WaveFileReader(new MemoryStream(wav,false));
        if(file.WaveFormat.Encoding!=WaveFormatEncoding.Pcm||file.WaveFormat.BitsPerSample!=16||
           file.WaveFormat.Channels!=1||file.Length<2||file.Length>32_000_000||file.Length%2!=0)
            throw new InvalidDataException("Expected mono 16-bit PCM.");
        byte[] data=new byte[checked((int)file.Length)];
        file.ReadExactly(data);
        return new Clip(data,file.WaveFormat.SampleRate);
    }

    async Task<Clip> WindowsClip(string text,Profile p,CancellationToken ct){
        if(!Choices().Any(v=>v.Id==p.Voice))throw new InvalidOperationException("音色未安装。");
        dynamic render=Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice",true));
        dynamic memory=Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpMemoryStream",true));
        try{
            dynamic list=render.GetVoices();
            for(int i=0;i<list.Count;i++){
                dynamic item=list.Item(i);
                if((string)item.Id!=p.Voice)continue;
                memory.Format.Type=22;
                render.Voice=item;render.AudioOutputStream=memory;
                render.Volume=Math.Clamp(p.Volume,0,100);
                render.Rate=Math.Clamp((int)Math.Round((p.Speed-1)*10),-3,3);
                ct.ThrowIfCancellationRequested();
                render.Speak(text,19); // async, purge, literal text
                var sw=Stopwatch.StartNew();
                do{
                    if(sw.Elapsed.TotalSeconds>12)throw new TimeoutException();
                    await Task.Delay(20,ct);
                }while(!(bool)render.WaitUntilDone(0));
                byte[] pcm=(byte[])memory.GetData();
                if(pcm.Length<2||pcm.Length%2!=0)throw new InvalidDataException("SAPI PCM");
                return new Clip(pcm,22050);
            }
            throw new InvalidOperationException("找不到所选音色。");
        }finally{
            if(ct.IsCancellationRequested)try{render.Speak("",3);}catch(COMException){}
            Marshal.FinalReleaseComObject(render);Marshal.FinalReleaseComObject(memory);
        }
    }

    static IWavePlayer OpenOutput(WaveStream source){
        var output=new WaveOutEvent{DesiredLatency=90,NumberOfBuffers=3};
        try{output.Init(source);return output;}
        catch(NAudio.MmException){
            output.Dispose();source.Position=0;
            var shared=new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared,true,90);
            try{shared.Init(source);return shared;}
            catch{shared.Dispose();throw;}
        }catch{output.Dispose();throw;}
    }
    async Task PlayClip(Clip clip,SpokenPart part,SpeechText spoken,ReadAlong line,CancellationToken ct){
        short[] samples=new short[clip.Pcm.Length/2];
        Buffer.BlockCopy(clip.Pcm,0,samples,0,clip.Pcm.Length);
        var timing=new CaptionTiming(part.Text,spoken,samples,clip.Rate);
        if(TestingSilent)Array.Clear(clip.Pcm);
        using var source=new RawSourceWaveStream(new MemoryStream(clip.Pcm,false),new WaveFormat(clip.Rate,16,1));
        bool clockOnly=TestingSilent&&TestPcmClock;
        using var device=clockOnly?null:OpenOutput(source);
        player=device;
        try{
            ct.ThrowIfCancellationRequested();
            var elapsed=Stopwatch.StartNew();
            device?.Play();
            Observe?.Invoke("play",part.Before.Length);
            long pos=0;
            while(clockOnly?elapsed.Elapsed.TotalSeconds*clip.Rate<samples.Length:device.PlaybackState==PlaybackState.Playing){
                ct.ThrowIfCancellationRequested();
                // Convert the actual playback cursor to samples in the synthesized clip.
                long played=device switch{
                    WaveOutEvent wave=>wave.GetPosition()/2,
                    WasapiOut shared=>shared.GetPosition()*clip.Rate/shared.OutputWaveFormat.AverageBytesPerSecond,
                    _=>(long)(elapsed.Elapsed.TotalSeconds*clip.Rate)
                };
                pos=Math.Max(pos,played);
                if(elapsed.ElapsedMilliseconds>300&&played==0)
                    pos=Math.Max(pos,(long)(elapsed.Elapsed.TotalSeconds*clip.Rate));
                int end=timing.Advance((int)Math.Min(pos,samples.Length));
                if(end!=0)line.Display(part.Before+part.Text[..end]);
                if(elapsed.Elapsed.TotalSeconds>samples.Length/(double)clip.Rate+4)throw new TimeoutException();
                await Task.Delay(22,ct);
            }
            ct.ThrowIfCancellationRequested();
            line.Display(part.Full);
            Observe?.Invoke("done",part.Full.Length);
        }finally{
            if(player==device)player=null;
            if(device!=null&&device.PlaybackState!=PlaybackState.Stopped)device.Stop();
        }
    }
}
