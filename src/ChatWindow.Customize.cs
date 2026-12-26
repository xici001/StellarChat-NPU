using System.Windows;
using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    readonly Speech speech=new();
    Card originalRole;
    bool previewing;
    string voiceState="";
    ReadAlong reading;
    bool CanRead=>!exiting&&(!preview||speech.TestingSilent)&&opt.Current.Speak&&
        ((IsVisible&&WindowState!=WindowState.Minimized)||orb is {IsVisible:true,Expanded:true});
    void ReleaseReading(){
        var previous=reading;reading=null;
        if(!exiting)previous?.Reveal();
    }
    internal void FoldReading(){
        if(reading!=null)StopSpeech(false);
    }
    async Task ReadReplyAloud(ReadAlong line,Profile profile){
        bool failed=false;
        try{
            await speech.Read(line,profile,state=>{
                if(!exiting&&line==reading){voiceState=state;SetStatus();}
            });
        }catch(Exception ex){
            failed=true;
            readFailed=true;
            Paths.Log("同步语音未完成 · "+ex.GetType().Name);
            if(preview)Paths.Log(ex.ToString());
        }finally{
            if(line==reading&&!exiting){
                ReleaseReading();voiceState="";SetStatus();
                if(failed)ShowNotice("语音暂时不可用，已切回文字。请检查音色和输出设备。");
            }
        }
    }
    string TargetDevice=>(ChatDevice.SelectedItem as string)??engine.Device;
    static readonly string[] VoiceDevices={"NPU","CPU","GPU"};
    bool loadingVoice;
    void LoadOptions(){
        ChatDevice.ItemsSource=Engine.Devices;
        ChatDevice.SelectedItem=engine.Device;
        Preload.IsChecked=opt.Preload;
        DeviceChanged(null,null);
        VoiceDevice.ItemsSource=new[]{"NPU 优先 · 不可用时使用 CPU","CPU · 本地合成","GPU · DirectML 加速"};
        Voices.ItemsSource=speech.Choices();
        Persona.Visibility=Visibility.Collapsed;EditPersona.Content="编辑人设与开场白";SettingError.Text="";
    }
    void DeviceChanged(object s,SelectionChangedEventArgs e){
        if(Models==null||ChatDevice.SelectedIndex<0)return;
        int old=Models.SelectedIndex;
        Models.Items.Clear();
        foreach(string size in Engine.Sizes)Models.Items.Add($"Qwen3.5-{size}"+(Engine.Available(size,TargetDevice)?"  ·  已安装":"  ·  未安装"));
        var first=Array.FindIndex(Engine.Sizes,size=>Engine.Available(size,TargetDevice));
        Models.SelectedIndex=TargetDevice==engine.Device?Array.IndexOf(Engine.Sizes,engine.Size):first>=0?first:Math.Max(0,old);
    }
    void ModelChanged(object s,SelectionChangedEventArgs e){
        if(Models.SelectedIndex<0||ModelHelp==null)return;
        string size=Engine.Sizes[Models.SelectedIndex];
        string what=TargetDevice switch{"NPU"=>"AMD NPU · FastFlowLM","GPU"=>"Vulkan · llama.cpp",_=>"CPU · llama.cpp"};
        ModelHelp.Text=Engine.Available(size,TargetDevice)?what+(size=="9B"?" · 配合语音可能超过 10 GB。":" · 同时只加载一个模型。"):
            $"请先运行 Install.ps1 -Device {TargetDevice} -Model {size}，再重新打开设置。";
    }
    void ErrorSetting(string text){SettingError.Text=text;SettingError.BringIntoView();}
    async Task SwitchModel(string size,string device){
        string previous=engine.Size,previousDevice=engine.Device;
        sending=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        SetBusy(true);ClearNotice(null,null);
        try{
            engine.Select(size,device);SetStatus();ShowNotice($"正在切换到 {device} · Qwen3.5-{size}…");
            await engine.Ready(sending.Token);
            if(!exiting){opt.ModelSize=size;opt.Backend=device;opt.Save();ClearNotice(null,null);}
        }catch(Exception){
            if(exiting)return;
            opt.ModelSize=previous;opt.Backend=previousDevice;engine.Select(previous,previousDevice);
            try{await engine.Ready(life.Token);ShowNotice("切换未完成，已恢复 Qwen3.5-"+previous+"。");}
            catch{if(!exiting)ShowNotice("模型加载失败，请检查文件或在设置中重启引擎。");}
        }finally{
            sending?.Dispose();sending=null;
            if(!exiting)SetBusy(false);
        }
    }
    void FillRole(Card c){
        RoleName.Text=c.Name;RoleBio.Text=c.Bio;RoleTraits.Text=c.Traits;
        RoleScene.Text=c.Context;RoleFirst.Text=c.First;RoleExamples.Text=c.Sample;
    }
    void CardChanged(object s,SelectionChangedEventArgs e){
        int i=Cards.SelectedIndex;if(i<0||i>=choices.Count)return;
        if(previewing)StopSpeech(false);
        string key=choices.Keys.ElementAt(i);
        try{originalRole=Card.Read(Card.Resolve(key));}
        catch{Cards.SelectedIndex=-1;ErrorSetting("角色卡读取失败，请重新导入。");return;}
        var p=opt.For(key);FillRole(p.Edited??originalRole);PreviewAvatars(key);
        UseSpeech.IsChecked=p.Speak;VoiceVolume.Value=p.Volume;VoiceSpeed.Value=p.Speed;
        loadingVoice=true;
        var list=Voices.Items.OfType<VoiceChoice>();
        Voices.SelectedItem=list.FirstOrDefault(v=>v.Id==p.Voice)??(p.Voice==""?list.FirstOrDefault(v=>v.Id!=Speech.PackId):null);
        VoiceDevice.SelectedIndex=(Voices.SelectedItem as VoiceChoice)?.Id==Speech.PackId?Math.Max(0,Array.IndexOf(VoiceDevices,p.SpeechDevice)):1;
        loadingVoice=false;
        VoiceChanged(null,null);SettingError.Text="";
    }
    void ResetPersona(object sender,RoutedEventArgs e){if(originalRole!=null)FillRole(originalRole);}
    void PersonaClick(object sender,RoutedEventArgs e){
        bool open=Persona.Visibility!=Visibility.Visible;
        Persona.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        EditPersona.Content=open?"收起人设":"编辑人设与开场白";
    }
    void VoiceChanged(object s,SelectionChangedEventArgs e){
        if(Voices==null||VoiceNote==null||loadingVoice)return;
        if(previewing)StopSpeech(false);
        PreviewVoice.IsEnabled=Voices.SelectedItem!=null;
        bool neural=Voices.SelectedItem is VoiceChoice v&&v.Id==Speech.PackId;
        bool chooseAccelerator=s==VoiceDevice&&VoiceDevice.SelectedIndex is 0 or 2;
        var pack=Voices.Items.OfType<VoiceChoice>().FirstOrDefault(v=>v.Id==Speech.PackId);
        string reason="";
        loadingVoice=true;
        try{
            if(chooseAccelerator&&pack==null)reason="系统音色使用 CPU。请先按 voices/README.md 安装本地合成包。";
            else if(chooseAccelerator&&VoiceDevice.SelectedIndex==2&&!Speech.HasGpu)reason="缺少 DirectML 组件，请用 Install-Voice.ps1 -DirectML 安装。";
            else if(chooseAccelerator&&!neural){Voices.SelectedItem=pack;neural=true;}
            if(!neural||reason!="")VoiceDevice.SelectedIndex=1;
        }finally{loadingVoice=false;}
        PreviewVoice.IsEnabled=Voices.SelectedItem!=null;
        VoiceNote.Text=reason!=""?reason:neural?Speech.Route(VoiceDevices[Math.Max(0,VoiceDevice.SelectedIndex)]):
            pack!=null?"选择 NPU 或 GPU 会自动切换到本地合成音色。":"系统音色使用 CPU。其他设备需要安装本地合成包。";
    }
    Profile VoiceSelection()=>new(){Speak=UseSpeech.IsChecked==true,Voice=(Voices.SelectedItem as VoiceChoice)?.Id??"",SpeechDevice=VoiceDevices[Math.Max(0,VoiceDevice.SelectedIndex)],
        Volume=(int)VoiceVolume.Value,Speed=VoiceSpeed.Value};
    void RefreshSpeech(){
        if(SpeakButton==null||card==null)return;
        bool enabled=opt.Current.Speak;
        void Paint(Button b){
            b.Content=enabled?"\uE767":"\uE74F";
            b.SetResourceReference(Button.ForegroundProperty,enabled?"Accent":"Ink");
            b.ToolTip=opt.AssistantMode?(enabled?"正在使用同步朗读 · 点击关闭并显示全文":"开启语音，最终汇报随声音显示"):enabled?((voiceState.Length==0?"同步朗读已开启":voiceState)+" · 点击关闭并显示全文"):"开启语音回复，文字随声音显示";
        }
        Paint(SpeakButton);if(orb!=null)Paint(orb.SpeakButton);
        if(PreviewVoice!=null)PreviewVoice.Content=previewing?"停止":"试听";
    }
    void StopSpeech(bool unload=true){
        bool wasReading=reading!=null;
        ReleaseReading();
        speech.Stop(unload);previewing=false;voiceState="";RefreshSpeech();
        if(wasReading&&!exiting)SetStatus();
    }
    internal void VoiceClick(object sender,RoutedEventArgs e){
        var p=opt.Current;
        if(!p.Speak&&!speech.Choices().Any(v=>v.Id==p.Voice)){
            if(busy){ShowNotice("请在设置里选择音色。");return;}
            RestoreWindow();SettingsClick(null,null);VoiceNote.Text="请选择音色并勾选自动朗读，再保存设置。";return;
        }
        p.Speak=!p.Speak;
        if(!p.Speak){CancelMicrophone();StopSpeech();}
        SaveStyle();RefreshSpeech();
    }
    void PreviewVoiceClick(object sender,RoutedEventArgs e){
        if(previewing){StopSpeech();VoiceChanged(null,null);return;}
        _=SpeakReply("你好呀，今天也辛苦啦。要不要和我一起去看星星？",VoiceSelection(),true);
    }
    async Task SpeakReply(string text,Profile p,bool demo=false){
        try{
            previewing=demo;
            await speech.Play(text,p,state=>{
                if(exiting)return;
                voiceState=state;
                if(demo){VoiceNote.Text=state==""?"试听结束，保存后生效。":state;if(state=="")previewing=false;}
                RefreshSpeech();
            });
        }catch(Exception ex){
            if(exiting)return;
            Paths.Log("语音未完成 · "+ex.GetType().Name);
            const string error="语音播放失败，请检查音色包和播放设备，或在设置中更换音色。";
            if(demo)VoiceNote.Text=error;else ShowNotice(error);
            previewing=false;voiceState="";RefreshSpeech();
        }
    }
}
