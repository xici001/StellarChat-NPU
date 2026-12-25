using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;
namespace Aemeath;

internal partial class ChatWindow {
    CancellationTokenSource microphone;
    bool micReply,readFailed;
    string micHint="";
    bool ChatShown=>!exiting&&((IsVisible&&WindowState!=WindowState.Minimized)||orb is {IsVisible:true,Expanded:true});
    internal bool CancelMicrophone(){
        if(microphone==null)return false;
        microphone.Cancel();return true;
    }
    void MicVisual(string hint){
        micHint=hint;
        bool on=microphone!=null;
        void Paint(Button b){
            b.IsEnabled=on||!busy;
            b.Content=on?"\uE71A":"\uE720";
            b.SetResourceReference(Button.ForegroundProperty,on?"Danger":"Ink");
            b.ToolTip=on?"停止语音对话 · Esc":opt.InputMode switch {
                0=>"说话转写到输入框，确认后发送",
                2=>"开始连续语音对话，停顿后自动发送",
                _=>"说一句话，停顿后自动发送"
            };
            System.Windows.Automation.AutomationProperties.SetName(b,on?"停止语音对话":"麦克风输入");
        }
        Paint(MicrophoneButton);
        if(orb!=null)Paint(orb.MicrophoneButton);
        if(picture==null){
            Hint.Text=hint.Length==0?"想对"+card.Name+"说点什么…":hint;
            if(orb!=null)orb.Prompt.Text=hint.Length==0?"说点什么…":hint;
        }
    }
    internal async void MicrophoneClick(object sender,RoutedEventArgs e){
        if(!preview)await RunVoiceSession(Microphone.Listen);
    }
    async Task RunVoiceSession(Func<CancellationToken,Task<byte[]>> listen){
        if(CancelMicrophone()||busy||exiting||selecting||Confirming||requestingDisplay||Overlay.IsVisible||!ChatShown)return;
        if(!Microphone.Installed){ShowNotice("请先运行程序目录中的 Install-Microphone.cmd，安装本地中文识别。");return;}
        if(picture!=null||Input.Text.Length!=0){ShowNotice("请先处理输入框中的草稿或附图，再打开麦克风。");return;}
        if(watchUntil>DateTime.Now){ShowNotice("请先停止定时看屏陪伴，再开始语音对话。");return;}
        int mode=Math.Clamp(opt.InputMode,0,2);
        if(mode==2&&(!opt.Current.Speak||string.IsNullOrEmpty(opt.Current.Voice))){
            ShowNotice("连续对话需要先在设置中选好音色并开启朗读。");return;
        }
        using var own=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        microphone=own;
        var ct=own.Token;
        try{
            ClearNotice(null,null);
            StopSpeech(false);
            do{
                ct.ThrowIfCancellationRequested();
                if(!ChatShown||Input.Text.Length>0||picture!=null||Overlay.IsVisible||busy||selecting)break;
                MicVisual(mode==0?"正在听 · 仅转写":mode==2?"连续听写 · 停顿发送":"正在听 · 停顿发送");
                var wav=await listen(ct);
                string transcript;
                try{
                    ct.ThrowIfCancellationRequested();
                    MicVisual("本地识别中…");
                    transcript=await Microphone.Transcribe(wav,ct);
                }finally{Array.Clear(wav);}
                ct.ThrowIfCancellationRequested();
                if(!ChatShown||Input.Text.Length>0||picture!=null||Overlay.IsVisible||selecting||busy)break;
                if(transcript.Length==0){ShowNotice("没听清，这次没有发送。点麦克风可以再试一次。");break;}
                MicVisual("");
                if(mode==0||ScreenTool.Revokes(transcript)){
                    Input.Text=transcript;Input.CaretIndex=transcript.Length;
                    if(orb!=null)orb.FocusEditor();else Input.Focus();
                    if(mode!=0)SendClick(null,null);
                    break;
                }
                micReply=true;readFailed=false;
                try{await Talk(transcript,null,false);}finally{micReply=false;}
                if(mode!=2||!opt.Current.Speak||!ChatShown||reading==null||readFailed)break;
                MicVisual("对话中 · 点方块结束");
                while(reading!=null)await Task.Delay(80,ct);
                if(!opt.Current.Speak||readFailed||!ChatShown)break;
                // Do not capture the app's own reply, including a short speaker tail.
                await Task.Delay(400,ct);
            }while(!ct.IsCancellationRequested);
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        catch(Exception ex){
            if(!exiting&&!ct.IsCancellationRequested){
                Paths.Log("麦克风对话未完成 · "+ex.GetType().Name);
                ShowNotice("语音输入未完成。请检查麦克风、Windows 访问权限和本地识别组件。");
            }
        }finally{
            if(microphone==own){
                microphone=null;
                if(!exiting){MicVisual("");SetStatus();}
            }
        }
    }

    // Test the input pipeline from a supplied WAV, never from a real microphone.
    async Task VerifyMicrophonePipeline(Action<bool,string> check){
        var silence=new Utterance();
        for(int n=0;n<185;n++)silence.Append(new byte[1600],1600);
        check(silence.Finish().Length==0,"silence ignored");
        var path=Paths.R(@"speech-input\test.wav");
        if(!File.Exists(path))return;
        using var stream=new WaveFileReader(path);
        var take=new Utterance();
        byte[] frame=new byte[1600];
        int count;
        while((count=stream.Read(frame,0,frame.Length))>0&&!take.Append(frame,count)){}
        bool ended=false;
        for(int i=0;i<26&&!ended;i++)ended=take.Append(new byte[1600],1600);
        check(ended&&take.Enough,"voice endpoint");
        byte[] wav=take.Finish();
        var text=await Microphone.Transcribe(wav,life.Token);
        check(text.Contains("星星")&&text.Contains("今天"),"offline Chinese speech recognized");
        using var cancel=new CancellationTokenSource();
        cancel.CancelAfter(40);
        try{await Microphone.Transcribe(wav,cancel.Token);check(false,"abort ASR");}
        catch(OperationCanceledException){check(true,"cancel ASR");}
        int before=db.Recent().Count;
        opt.InputMode=0;
        await RunVoiceSession(_=>Task.FromResult(wav.ToArray()));
        check(Input.Text==text&&db.Recent().Count==before,"transcribe only, no automatic submission");
        Input.Clear();
        opt.Current.Speak=true;opt.InputMode=2;
        int listens=0;bool overlapped=false;
        ToOrb();
        await RunVoiceSession(_=>{
            listens++;overlapped|=speech.Playing||reading!=null;
            return Task.FromResult(listens==1?wav.ToArray():Array.Empty<byte>());
        });
        check(db.Recent().Count==before+1&&db.Recent().Last().User==text,"transcript to local conversation");
        check(listens==2&&!overlapped&&!readFailed&&microphone==null,"continuous mode waits for voice to finish, stops on silence");
        ClearNotice(null,null);
        var pending=RunVoiceSession(async token=>{
            await Task.Delay(2000,token);return Array.Empty<byte>();
        });
        check(CancelMicrophone(),"manual cancellation");
        await pending;
        check(microphone==null&&db.Recent().Count==before+1,"cancelled capture did not send");
    }
}
