using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Windows.Input;
using System.Windows.Threading;
namespace Aemeath;
internal partial class ChatWindow {
    void Panel(bool settings){
        LinkKey.Clear();
        CancelMicrophone();
        if(InManager)LeaveManager();
        Main.IsEnabled=false;
        WorkPage.Visibility=Visibility.Collapsed;
        Settings.Visibility=Apply.Visibility=settings?Visibility.Visible:Visibility.Collapsed;
        Memories.Visibility=settings?Visibility.Collapsed:Visibility.Visible;
        DialogTitle.Text=settings?"相处设置":"我们的小事";
        Overlay.Visibility=Visibility.Visible;Sheet.ScrollToTop();
    }
    void Dismiss(object s,RoutedEventArgs e){
        if(Confirming){CancelDeletion(null,null);return;}
        if(InManager){LeaveManager();return;}
        if(previewing)StopSpeech(false);
        pendingAvatars.Clear();CancelProbe();ApiSecret.Clear();LinkKey.Clear();
        Overlay.Visibility=Visibility.Collapsed;Main.IsEnabled=true;Input.Focus();
    }
    void ListCards(string selected){
        choices.Clear();Cards.Items.Clear();
        foreach(var f in (new[]{Card.Resolve(Card.DefaultFile)}).Concat(Directory.EnumerateFiles(Paths.D("characters"),"card-*.json"))){
            try{
                var id=System.IO.Path.GetFileName(f);
                var cardName=opt.For(id).Edited?.Name??Card.Read(f).Name;
                choices.Add(id,cardName);
                Cards.Items.Add(cardName+(id==Card.DefaultFile?" · 内置":" · "+id.Substring(5,4)));
                if(id==selected)Cards.SelectedIndex=Cards.Items.Count-1;
            }catch{}
        }
    }
    void SettingsClick(object s,RoutedEventArgs e){
        if(busy||Confirming||InManager)return;
        CancelMicrophone();
        InputMode.ItemsSource=new[]{"仅转写 · 确认后发送","单句对话 · 停顿后自动发送","连续对话 · 朗读完继续听"};
        InputMode.SelectedIndex=Math.Clamp(opt.InputMode,0,2);
        InputNote.Text=Microphone.Installed?
            "点麦克风开始。停顿约 1.2 秒结束一句，点方块或按 Esc 取消。开启朗读后可听到回复。连续对话建议戴耳机。":
            "可选功能。请先运行 Install-Microphone.cmd 安装本地中文识别。安装后点麦克风才会录音。";
        LoadOptions();
        pendingAvatars.Clear();ListCards(opt.Selected);
        Nick.Text=opt.CallMe;Preferences.Text=opt.Custom;ReplyStyle.SelectedItem=opt.Style;
        UseMemory.IsChecked=opt.Remember;Proactive.IsChecked=opt.Reach;FromHour.SelectedIndex=opt.QuietFrom;ToHour.SelectedIndex=opt.QuietTo;
        Accompany.Content=watchUntil>DateTime.Now?"停止看屏陪伴":"开启 30 分钟看屏陪伴";
        LoadProvider();
        var current=Process.GetCurrentProcess();
        double usage=(engine.LastMemory+current.WorkingSet64)/1073741824d;
        string stats=engine.First>0?$"正文首字约 {engine.First:F2} 秒"+(engine.Tps>0?$"   ·   {engine.Tps:F1} tokens/s":""):"对话后显示最近一次推理速度";
        usage+=speech.WorkingSet/1073741824d;
        string currentModel=UsingApi?"API · "+opt.Api.Model:$"Qwen3.5-{engine.Size}  ·  {engine.Device}  ·  "+(engine.Loaded?"已加载":"待机")+"\n"+stats;
        Info.Text=currentModel+$"\n应用合计工作集约 {usage:F2} GiB（含共享页）\n"+(vectors.Error?"本地关键词检索":"本地 SQLite")+(speech.Loaded?"  ·  语音 "+speech.ActiveDevice:"");
        if(db.CompressionInfo!="")Info.Text+="\n"+db.CompressionInfo;
        Panel(true);
    }
    async void ApplyClick(object s,RoutedEventArgs e){
        if(Cards.SelectedIndex<0||busy||Models.SelectedIndex<0)return;
        string size=Engine.Sizes[Models.SelectedIndex];
        string device=TargetDevice;
        bool api=Provider.SelectedIndex==1,wasApi=UsingApi;
        if(!api&&!Engine.Available(size,device)&&(wasApi||size!=engine.Size||device!=engine.Device)){ErrorSetting("请先安装所选设备的引擎与模型。");return;}
        ApiOptions nextApi=opt.Api;
        if(api){
            try{nextApi=ReadApi();}
            catch(InvalidOperationException error){ApiResult.Text=error.Message;ApiResult.BringIntoView();return;}
        }
        var role=new Card(RoleName.Text.Trim(),RoleBio.Text.Trim(),RoleTraits.Text.Trim(),RoleScene.Text.Trim(),RoleFirst.Text.Trim(),RoleExamples.Text.Trim());
        if(role.Name==""||role.Bio+role.Traits==""){ErrorSetting("请填写角色名字，并至少保留一项身份或性格。");return;}
        if(UseSpeech.IsChecked==true&&Voices.SelectedItem==null){ErrorSetting("请先选择可用的音色。");return;}
        var next=VoiceSelection();
        string old=opt.Selected;
        string key=choices.Keys.ElementAt(Cards.SelectedIndex);
        next.Edited=role==originalRole?null:role;
        bool changedFaces=pendingAvatars.Count>0;
        try{SaveAvatars();}catch{ErrorSetting("头像保存失败，请检查 config 目录的写入权限。");return;}
        bool refresh=old!=key||next.Edited!=opt.Current.Edited;
        bool switchModel=!api&&(size!=engine.Size||engine.Device!=device);
        bool changeRoute=wasApi!=api||api&&(opt.Api.Address!=nextApi.Address||opt.Api.AllowImage!=nextApi.AllowImage);
        if(changeRoute){ResetAgent();UpdateWorkMode();ReleaseTool(false);StopWatch();lastLook=default;DetachClick(null,null);}
        if(api)engine.Stop();
        opt.Api=nextApi;opt.Api.Enabled=api;
        StopSpeech(switchModel||!next.Speak||next.Voice!=opt.Current.Voice||next.SpeechDevice!=opt.Current.SpeechDevice||old!=key);
        opt.Preload=Preload.IsChecked==true;
        opt.InputMode=Math.Clamp(InputMode.SelectedIndex,0,2);
        opt.Selected=key;opt.Profiles[key]=next;
        opt.Style=ReplyStyle.SelectedItem as string??"自然";
        opt.CallMe=Nick.Text.Trim();opt.Custom=Preferences.Text.Trim();
        opt.Remember=UseMemory.IsChecked==true;opt.Reach=Proactive.IsChecked==true;
        opt.QuietFrom=FromHour.SelectedIndex;opt.QuietTo=ToHour.SelectedIndex;
        SavePos();opt.Save();
        if(refresh){
            ReleaseTool(false);lastLook=default;StopWatch();
            if(old!=opt.Selected){Input.Clear();DetachClick(null,null);}
            SetCard();
        }else if(changedFaces){LoadFaces(OriginalFace(key));Reload();}
        Dismiss(null,null);
        SetStatus();
        if(api)return;
        if(switchModel&&!engine.Loaded&&!opt.Preload&&!preview){
            engine.Select(size,device);opt.ModelSize=size;opt.Backend=device;opt.Save();SetStatus();
        }else if(switchModel||(opt.Preload&&!engine.Loaded&&!preview))await SwitchModel(size,device);
    }
    void ImportClick(object s,RoutedEventArgs e){
        var file=new OpenFileDialog{Filter="角色卡 (*.json;*.png)|*.json;*.png",Title="导入本地角色卡",CheckFileExists=true};
        if(file.ShowDialog(this)!=true)return;
        try{
            string id=Card.Import(file.FileName);
            ListCards(id);
            MessageBox.Show(this,"已导入。保存设置后将切换对话。只读取人物描述与示例，不执行角色卡内脚本。","导入完成");
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"无法导入角色卡");}
    }
    void BackupClick(object s,RoutedEventArgs e){
        var file=new SaveFileDialog{Title="导出所有角色的对话与记忆",InitialDirectory=Paths.D("memory"),Filter="SQLite 数据库|*.sqlite3",FileName="星间来信-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".sqlite3",OverwritePrompt=true};
        if(file.ShowDialog(this)!=true)return;
        if(File.Exists(file.FileName)){MessageBox.Show(this,"请选择一个新的文件名，已有的备份会保留。");return;}
        try{db.Backup(file.FileName);MessageBox.Show(this,"备份已保存，请妥善保管。\n"+file.FileName,"本地备份");}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"未能保存备份");}
    }
    async void RestartClick(object s,RoutedEventArgs e){
        if(busy)return;
        Dismiss(null,null);ClearNotice(null,null);SetBusy(true);sending=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        try{engine.Stop();await engine.Ready(sending.Token);}
        catch(Exception ex){if(!exiting)ShowNotice(ex.Message);}
        finally{sending.Dispose();sending=null;if(!exiting)SetBusy(false);}
    }
    void MemoryClick(object s,RoutedEventArgs e){
        if(busy||Confirming||InManager)return;
        Panel(false);CancelEditClick(null,null);Search.Text="";ListNotes();
    }
    void SearchChanged(object s,TextChangedEventArgs e){if(NoteList!=null&&db!=null)ListNotes();}
    void CancelEditClick(object s,RoutedEventArgs e){
        editing=0;NewNote.Clear();EditLabel.Text="让她记住一件事";SaveNote.Content="记住";
        CancelEdit.Visibility=Visibility.Collapsed;
    }
    void NoteClick(object s,RoutedEventArgs e){
        if(string.IsNullOrWhiteSpace(NewNote.Text))return;
        db.Edit(NewNote.Text,editing);CancelEditClick(null,null);Search.Clear();ListNotes();
    }
    void ListNotes(){
        NoteList.Children.Clear();
        foreach(var note in db.Notes(Search.Text.Trim())){
            var item=new StackPanel();
            var title=new DockPanel();
            var del=new Button{Content="忘记",Foreground=Skin("Danger"),Padding=new Thickness(8,3,8,3),FontSize=12};
            var edit=new Button{Content="编辑",Padding=new Thickness(8,3,8,3),FontSize=12};
            DockPanel.SetDock(del,Dock.Right);DockPanel.SetDock(edit,Dock.Right);
            title.Children.Add(del);title.Children.Add(edit);
            title.Children.Add(new TextBlock{Text=(note.Pinned?"★  重要    ":"聊天    ")+note.At.ToString("MM/dd HH:mm"),FontSize=11.5,Foreground=Skin("Muted"),VerticalAlignment=VerticalAlignment.Center});
            item.Children.Add(title);
            item.Children.Add(new TextBlock{Text=note.Text,TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,5,2,1)});
            NoteList.Children.Add(new Border{CornerRadius=new CornerRadius(10),Background=Skin("Note"),Margin=new Thickness(0,0,0,7),Padding=new Thickness(11,8,8,10),Child=item});
            edit.Click+=(_,_)=>{editing=note.Id;NewNote.Text=note.Text;EditLabel.Text="修正记忆";SaveNote.Content="保存修改";CancelEdit.Visibility=Visibility.Visible;Sheet.ScrollToTop();NewNote.Focus();};
            del.Click+=(_,_)=>{
                if(MessageBox.Show(this,"从后续对话的记忆中移除这条内容吗？","忘记",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
                    db.Forget(note.Id);if(note.Id==editing)CancelEditClick(null,null);ListNotes();
                }
            };
        }
        if(NoteList.Children.Count==0)NoteList.Children.Add(new TextBlock{Text=Search.Text==""?"还没有记下小事，可以先写一条。":"没找到相关记忆。",Margin=new Thickness(1,18,0,0),Foreground=Skin("Muted")});
    }
    internal void Preview(){
        Width=452;Height=696;Main.Measure(new Size(452,696));Main.Arrange(new Rect(0,0,452,696));
        void Render(string name,double width=452,double height=696){
            var grid=(Grid)Content;
            grid.Measure(new Size(width,height));grid.Arrange(new Rect(0,0,width,height));grid.UpdateLayout();
            var pic=new RenderTargetBitmap((int)width,(int)height,96,96,PixelFormats.Pbgra32);
            pic.Render(grid);var f=new PngBitmapEncoder();f.Frames.Add(BitmapFrame.Create(pic));
            using var output=File.Create(Paths.D(name+".png"));f.Save(output);
        }
        Render("first");Bubble("今天改了六遍方案，最后又换回原来的。",true,DateTime.Now);
        Bubble("六遍诶……那句「还是第一版好」听着真的好委屈。先让我抱一会儿。",false,DateTime.Now);
        Render("chat");SettingsClick(null,null);Render("settings",452,810);
        Provider.SelectedIndex=1;ApiAddress.Text="https://api.example.com/v1";ApiModel.Text="example-chat";Render("api");
        Provider.SelectedIndex=0;MemoryClick(null,null);Render("memory");
        Dismiss(null,null);opt.AssistantMode=true;tasks=new WorkTasks(opt.Selected);WorkClick(null,null);
        Grant(FakeWindow(1,"notepad",@"C:\Demo\notepad.exe","工作便签"));
        Grant(FakeWindow(2,"mspaint",@"C:\Demo\mspaint.exe","未命名"));
        // Lay out the scrolling sheet at the capture height before taking the snapshot.
        GlassRoot.Measure(new Size(452,1330));GlassRoot.Arrange(new Rect(0,0,452,1330));GlassRoot.UpdateLayout();
        Sheet.InvalidateScrollInfo();Sheet.InvalidateMeasure();Render("work",452,1330);
        opt.AssistantMode=false;tasks=null;RefreshModePage();Render("companion",452,510);
        Dismiss(null,null);Render("compact",380,510);
        engine.Dispose();vectors.Dispose();sysIcon.Dispose();
    }
}
