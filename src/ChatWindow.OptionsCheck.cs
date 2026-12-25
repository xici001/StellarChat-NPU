using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Media;
namespace Aemeath;
internal partial class ChatWindow {
    internal async Task VerifyOptions(){
        if(!preview||Paths.Data==Paths.Root||Path.GetFileName(Paths.Data)!="options-check")throw new InvalidOperationException();
        var file=Paths.D("options-test.txt");
        File.WriteAllText(file,"");
        void Log(string s)=>File.AppendAllText(file,DateTime.Now.ToString("T")+" "+s+"\n");
        void Check(bool b,string s){if(!b)throw new Exception(s);Log("OK "+s);}
        async Task Refresh(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        async Task Ready(){
            var sw=Stopwatch.StartNew();while(busy&&sw.Elapsed.TotalSeconds<110)await Task.Delay(40);
            Check(!busy&&engine.Loaded&&engine.Device==opt.Backend&&engine.Size==opt.ModelSize,"device="+engine.Device+" · "+engine.Size);
        }
        try{
            opt.Reach=false;db.Wipe();Reload();ShowActivated=false;ShowInTaskbar=false;
            Width=456;Height=700;Left=-18000;Top=-18000;GlassLevel.Value=44;
            new WindowInteropHelper(this).EnsureHandle();Show();await Refresh();
            DrawTestWindow("welcome",1);
            SettingsClick(null,null);await Refresh();
            Check(Cards.SelectedIndex==0&&Models.SelectedIndex>=0,"defaults and settings");
            Log("voice count "+Voices.Items.Count);
            DrawTestWindow("settings",1);
            bool hasPack=Speech.HasPack&&opt.Selected=="Aemeath.json";
            if(hasPack)Check(!opt.Current.Speak&&((VoiceChoice)Voices.SelectedItem).Id==Speech.PackId,"character voice selected, muted");
            string before=card.Name;
            PersonaClick(null,null);await Refresh();
            RoleName.Text="测试角色";RoleTraits.Text="短句、温柔，喜欢天文。";RoleFirst.Text="一起去看星星吧。";
            VoiceVolume.Value=68;VoiceSpeed.Value=1.05;UseSpeech.IsChecked=false;
            ApplyClick(null,null);await Refresh();
            Check(card.Name=="测试角色"&&Options.Load().Current.Edited.First==card.First&&!opt.Current.Speak,"role override and muted state");
            SettingsClick(null,null);ResetPersona(null,null);ApplyClick(null,null);await Refresh();
            Check(card.Name==before&&opt.Current.Edited==null,"original card restored");
            var copy=Card.Import(Card.Resolve(Card.DefaultFile));
            SettingsClick(null,null);ListCards(copy);ApplyClick(null,null);
            Check(opt.Selected==copy&&!opt.Current.Speak,"imported card has independent voice");
            SettingsClick(null,null);Cards.SelectedIndex=0;ApplyClick(null,null);await Refresh();
            Check(opt.Current.Volume==68&&Math.Abs(opt.Current.Speed-1.05)<0.01,"per-role volume and speed retained");
            await Start();clock.Stop();await Ready();
            if(hasPack){
                VoiceClick(null,null);ToOrb();await Refresh();
                Check(opt.Current.Speak&&orb.SpeakButton.Content.Equals(SpeakButton.Content),"voice switch sync");
                DrawTestWindow("orb",1,orb.Root);
                var p=new Profile{Volume=78,Speed=1,Voice=Speech.PackId,SpeechDevice="NPU"};
                var t=Stopwatch.StartNew();
                var clip=await speech.Synthesize("漂泊者，今天也辛苦啦。要不要和我一起去看星星？",p,life.Token);
                using(var ms=new MemoryStream(clip))using(var player=new SoundPlayer(ms)){player.Load();Check(player.IsLoadCompleted&&clip.Length>64000,"playable PCM · "+t.Elapsed.TotalSeconds.ToString("F1")+"s");}
                File.WriteAllBytes(Paths.D("voice.wav"),clip);
                Log($"speech {speech.ActiveDevice} · combined working sets {(Process.GetCurrentProcess().WorkingSet64+engine.LastMemory+speech.WorkingSet)/1073741824.0:F2} GiB");
                VoiceClick(null,null);Check(!speech.Loaded&&!opt.Current.Speak,"mute releases voice");
                RestoreWindow();await Refresh();
            }
            if(Engine.Installed("2B")&&Engine.Installed("4B")){
                string previous=engine.Size;string target=previous=="4B"?"2B":"4B";
                SettingsClick(null,null);Models.SelectedIndex=Array.IndexOf(Engine.Sizes,target);ApplyClick(null,null);await Ready();
                Check(engine.Size==target&&Options.Load().ModelSize==target,"model switched");
                await Talk("你好呀，今天心情怎么样？",null,false);
                Check(db.Recent().Count==1&&db.Recent()[0].Reply.Length>0,"NPU chat after switch");
                SettingsClick(null,null);Models.SelectedIndex=Array.IndexOf(Engine.Sizes,previous);ApplyClick(null,null);await Ready();
                Check(engine.Size==previous&&db.Recent().Count==1,"switched back without losing history");
            }
            if(Engine.Available("2B","GPU")&&Engine.Available("2B","CPU")){
                foreach(string device in new[]{"GPU","CPU"}){
                    SettingsClick(null,null);ChatDevice.SelectedItem=device;
                    Models.SelectedIndex=Array.IndexOf(Engine.Sizes,"2B");
                    ApplyClick(null,null);await Ready();
                    Check(engine.Device==device&&Options.Load().Backend==device,"backend saved "+device);
                    int count=db.Recent().Count;
                    await Talk("请用一句中文问候我。",null,false);
                    Check(db.Recent().Count==count+1&&db.Recent().Last().Reply.Length>0,"text chat "+device);
                    await Talk("看看图片，告诉我这是什么。",Test.Sample(),false);
                    Check(db.Recent().Count==count+2&&db.Recent().Last().Reply.Length>0,"image chat "+device);
                }
            }
            Log("PASS");
        }catch(Exception ex){Log(ex.ToString());}
        finally{ExitApp();}
    }
}
