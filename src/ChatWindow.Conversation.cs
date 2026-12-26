using System.Windows;
using System.Net.Http;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace Aemeath;
internal partial class ChatWindow {
    DateTime watchUntil=DateTime.MinValue,nextWatch=DateTime.MaxValue;
    System.Drawing.Rectangle region;
    nint target;
    DateTime separator;
    void ToBottom()=>Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>Scroll.ScrollToEnd());
    void Reload(){
        FoldReading();
        History.Children.Clear();orb?.ClearTranscript();oldButton=null;separator=default;
        var recent=db.Recent();
        earliest=recent.FirstOrDefault()?.Id??0;
        if(recent.Count>=40)AddMore();
        if(recent.Count<40)Greeting();
        foreach(var t in recent)Draw(t);
        ToBottom();
    }
    void Greeting(){
        if(opt.AssistantMode){AddTime("助手模式");return;}
        AddTime("初次见面");
        Bubble(card.Format(card.First.Length>0?card.First:"来啦，今天过得怎么样？",opt.CallMe),false,DateTime.Now);
    }
    void AddMore(){
        var btn=new Button{Content="查看更早的消息",FontSize=12,HorizontalAlignment=HorizontalAlignment.Center};
        btn.SetResourceReference(EffectProperty,"TextHalo");btn.SetResourceReference(Button.ForegroundProperty,"Ink");btn.SetResourceReference(Button.BackgroundProperty,"ClockBacking");
        oldButton=new Border{Child=btn};History.Children.Add(oldButton);
        btn.Click+=(_,_)=>{
            var earlier=db.Recent(40,false,earliest);
            double extent=Scroll.ExtentHeight,offset=Scroll.VerticalOffset;
            History.Children.Remove(oldButton);
            var rest=History.Children.Cast<UIElement>().ToList();History.Children.Clear();
            separator=default;
            if(earlier.Count>0)earliest=earlier[0].Id;
            if(earlier.Count==40)AddMore();else Greeting();
            foreach(var t in earlier)Draw(t);foreach(var l in rest)History.Children.Add(l);
            History.UpdateLayout();Scroll.ScrollToVerticalOffset(offset+Scroll.ExtentHeight-extent);
        };
    }
    void Draw(Turn tr){
        if(tr.At-separator>TimeSpan.FromMinutes(12))Stamp(tr.At);
        if(tr.User!="")Bubble(tr.User,true,tr.At,tr.Image,tr.Id);
        if(tr.Reply!="")Bubble(tr.Reply,false,tr.At,false,tr.Id,tr.Work||tr.Reply.StartsWith("已调用  ·  "));
    }
    void AddTime(string label){
        var stamp=new TextBlock{Text=label,FontSize=11};
        stamp.SetResourceReference(TextBlock.ForegroundProperty,"Clock");
        var pill=new Border{Child=stamp,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,9,0,11),Padding=new Thickness(10,3,10,3),CornerRadius=new CornerRadius(13)};
        pill.SetResourceReference(EffectProperty,"TextHalo");pill.SetResourceReference(Border.BackgroundProperty,"ClockBacking");History.Children.Add(pill);
    }
    void Stamp(DateTime t){
        if(t-separator<TimeSpan.FromMinutes(12))return;
        separator=t;
        AddTime((t.Date==DateTime.Today?"今天 ":t.ToString("MM月dd日 "))+t.ToString("HH:mm"));
    }
    TextBlock Bubble(string text,bool me,DateTime at,bool image=false,long turn=0,bool formatted=false){
        var row=new Grid{Margin=new Thickness(0,2,0,13),HorizontalAlignment=me?HorizontalAlignment.Right:HorizontalAlignment.Left};
        {
            var bg=new Border{Width=38,Height=38,HorizontalAlignment=me?HorizontalAlignment.Right:HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Background=Color("#FFDFE9"),BorderThickness=new Thickness(1),BorderBrush=Brushes.White,CornerRadius=new CornerRadius(19)};
            var face=new Ellipse{Fill=new ImageBrush(Face(me)){Stretch=Stretch.UniformToFill}};
            RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
            bg.Child=face;
            row.Children.Add(bg);
        }
        var br=new Border{CornerRadius=me?new CornerRadius(15,4,15,15):new CornerRadius(4,15,15,15),
            Margin=me?new Thickness(24,0,48,0):new Thickness(48,0,24,0),Padding=new Thickness(14,9,14,10),
            BorderThickness=new Thickness(1),MaxWidth=520,ToolTip=at.ToString("yyyy-MM-dd HH:mm")};
        br.SetResourceReference(EffectProperty,"TextHalo");
        br.SetResourceReference(Border.BackgroundProperty,me?"BubbleMe":"Bubble");
        br.SetResourceReference(Border.BorderBrushProperty,me?"BubbleMeLine":"BubbleLine");
        var col=new StackPanel();col.SetResourceReference(EffectProperty,"TextHalo");
        if(image)col.Children.Add(new TextBlock{Text="▧  本轮分享过画面",Margin=new Thickness(0,0,0,4),FontSize=11,Foreground=Color("#FFE5F7")});
        var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14.5,LineHeight=24,Tag=turn};
        t.SetResourceReference(TextBlock.ForegroundProperty,me?"OwnInk":"Ink");
        if(!me){t.Text=SplitSteps(t,text);col.Children.Add(WorkflowBlock(t));}
        col.Children.Add(t);
        if(!me&&formatted){
            ReportView.SetReport(t,turn==0?"":t.Text);
            col.Children.Add(new ReportView(t,t));
        }
        var menu=new ContextMenu();
        var copy=new MenuItem{Header="复制这条消息"};copy.Click+=(_,_)=>{try{Clipboard.SetText(t.Text);}catch{ShowNotice("剪贴板正忙，请稍后重试。");}};
        var remember=new MenuItem{Header="写进记忆…"};
        remember.Click+=(_,_)=>{if(!busy){MemoryClick(null,null);NewNote.Text=Paths.Clip(t.Text,280);NewNote.Focus();}};
        menu.Items.Add(copy);menu.Items.Add(remember);
        if(!me){
            var read=new MenuItem{Header="朗读这条消息"};
            read.Click+=(_,_)=>{if(!busy)_=SpeakReply(formatted?ReportSpeech(null,t.Text):t.Text,opt.Current);};
            menu.Items.Add(read);
        }
        var del=new MenuItem{Header="删除这条消息"};
        menu.Opened+=(_,_)=>{
            del.Visibility=t.Tag is long id&&id>0?Visibility.Visible:Visibility.Collapsed;
            del.IsEnabled=remember.IsEnabled=!busy&&!Confirming;
        };
        del.Click+=(_,_)=>{if(t.Tag is long id&&id>0)AskToDelete(new[]{new MessageKey(id,me)},false);};
        menu.Items.Add(del);br.ContextMenu=menu;
        br.Child=col;row.Children.Add(br);row.Tag=(me,t);History.Children.Add(row);orb?.AppendLine(me,t);return t;
    }
    void InputChanged(object s,TextChangedEventArgs e){
        if(Input.Text.Length>0)CancelMicrophone();
        if(Hint!=null)Hint.Visibility=string.IsNullOrEmpty(Input.Text)?Visibility.Visible:Visibility.Collapsed;
        last=DateTime.Now;
    }
    void InputKey(object s,KeyEventArgs e){
        if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None&&!e.IsRepeat){e.Handled=true;if(!busy)SendClick(null,null);}
    }
    void SetBusy(bool b){
        busy=b;SendText.Text=b?"停止":"发送";SendIcon.Text=b?"\uE71A":"\uE724";
        WorkButton.IsEnabled=SlimMode.IsEnabled=QuickPolicy.IsEnabled=Eye.IsEnabled=MemBtn.IsEnabled=SettingsBtn.IsEnabled=!b;SetStatus();
    }
    async void SendClick(object s,RoutedEventArgs e){
        CancelMicrophone();
        if(busy){sending?.Cancel();FoldReading();return;}
        string msg=Input.Text.Trim();
        if(ScreenTool.Revokes(msg)){
            StopWatch();DisableScreenTool();DetachClick(null,null);Input.Clear();
            ShowNotice("已关闭自动看屏和定时陪伴。");return;
        }
        if(msg==""&&picture==null){if(orb==null)Input.Focus();else orb.FocusEditor();return;}
        if(picture!=null&&WorkRequest.Explicit(msg)&&WorkRequest.Parse(msg)!=null){ShowNotice("工作指令不能附带画面。请先移除截图，再发送。");return;}
        if(UsingApi&&picture!=null&&!ConfirmApiImage())return;
        if(msg=="")msg="看看这张画面，你注意到了什么？";
        var bytes=picture;
        Input.Clear();DetachClick(null,null);if(orb==null)Input.Focus();else orb.FocusEditor();
        await Talk(msg,bytes,false);
    }
    string Clean(string text){
        text=Regex.Replace(text.Trim(),@"(?s)<think>.*?</think>","").Trim();
        text=Regex.Replace(text,@"^\s*(?:【?"+Regex.Escape(card.Name)+@"】?|assistant|AI)\s*[：:]\s*","",RegexOptions.IgnoreCase);
        return Regex.Split(text,@"\n(?:对方|用户|\{\{user\}\}|User)\s*[：:]")[0].Trim();
    }
    async Task Talk(string msg,byte[] shot,bool auto){
        if(busy||exiting||(UsingApi||opt.AssistantMode)&&auto)return;
        if(!micReply)CancelMicrophone();
        if(!auto)StopSpeech(false);
        bool chatOnly=!auto&&ChatOnly.IsMatch(msg);
        if(chatOnly){
            msg=ChatOnly.Replace(msg,"",1).Trim();
            if(msg==""&&shot==null){ShowNotice("请在 /聊天 后写下想说的话。");return;}
        }
        bool manual=!auto&&!chatOnly&&ManualAgent.IsMatch(msg);
        bool automatic=!auto&&!chatOnly&&shot==null&&opt.External?.Active!=null&&
            opt.External.Mode==HandoffMode.Auto&&!WorkRequest.Explicit(msg);
        PausedWork paused=null;
        if(!auto&&!chatOnly&&shot==null&&ContinueTask(msg)&&(opt.AssistantMode||opt.External?.Active!=null)){
            try{paused=db.Paused();}
            catch{ShowNotice("暂时无法读取上次的进度，请核对任务记录后再试。");return;}
            if(!opt.AssistantMode&&!ExternalPause(paused))paused=null;
        }
        Handoff transfer=null;
        if(manual||automatic&&paused==null||ExternalPause(paused)){
            var decision=await ResolveHandoff(msg,shot!=null,manual,automatic,paused);
            if(decision.stop||exiting)return;
            transfer=decision.handoff;
        }
        if(transfer==null&&!chatOnly&&!opt.AssistantMode&&!auto&&WorkRequest.Explicit(msg)&&WorkRequest.Parse(msg)!=null){
            ShowNotice("陪伴模式已暂停工作工具。这条指令没有发送。点「陪伴模式」可切换到助手模式。");
            if(Input.Text.Length==0)Input.Text=msg;
            return;
        }
        bool agent=transfer!=null||opt.AssistantMode&&!auto&&!chatOnly&&(!automatic||paused!=null);
        if(paused!=null&&transfer==null&&!CanContinue(paused))return;
        string goal=paused?.Goal??msg;
        var job=transfer!=null?new WorkRequest(ExternalVerb,transfer.Task):agent&&shot==null?AssistantRequest(goal):null;
        workRun=job==null?null:new WorkRun(paused);
        if(paused!=null&&CanReuseReads&&pausedReads.Db==db&&pausedReads.Id==paused.Last){
            workRun.Evidence.AddRange(pausedReads.Items);
            workRun.QueryEvidence=pausedReads.Query;
        }
        bool sync=!agent&&!auto&&CanRead;
        if(sync)speech.Prime(opt.Current);
        if(History.Children.Count>175)Reload();
        ClearNotice(null,null);
        sending=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        var ct=sending.Token;last=DateTime.Now;
        if(!agent&&Regex.IsMatch(msg,"别打扰|不要打扰|安静一下|别发消息|晚安|睡觉了")){opt.Snooze=last.AddHours(8);opt.Save();}
        declinedThinking=false;
        SetBusy(true);Stamp(last);
        TextBlock userBlock=null;
        if(!auto)userBlock=Bubble(msg,true,last,shot!=null);
        else if(shot!=null)AddTime("看屏陪伴 · 已分享所选区域");
        var targetBlock=Bubble("···",false,last,formatted:agent);targetBlock.SetResourceReference(TextBlock.ForegroundProperty,"Accent");ToBottom();
        bool escape=!preview&&job!=null&&(transfer!=null||job.Desktop||job.WindowView||job.Verb is "电脑" or "工作" or "助手")&&RegisterHotKey(hwnd,505,0x4000,0x1B);
        try{
            if(!chatOnly&&transfer==null&&paused==null&&(job==null||job.Verb=="助手"&&WorkRequest.Parse(msg)==null)&&ScreenTool.AllowedForTurn(ScreenEnabled,auto,shot!=null,msg)){
                shot=await ReadForQuestion(msg,targetBlock,ct);
                if(shot!=null&&userBlock?.Parent is StackPanel stack){
                    var tag=new TextBlock{Text="▧  按需看屏 · 已取一帧",FontSize=11,Margin=new Thickness(0,0,0,4)};
                    tag.SetResourceReference(TextBlock.ForegroundProperty,"OwnInk");
                    stack.Children.Insert(0,tag);
                }
            }
            ct.ThrowIfCancellationRequested();
            string direct=transfer!=null?await RunHandoff(transfer,targetBlock,ct):
                job==null||shot!=null?null:await RunTurn(job,goal,targetBlock,ct);
            ct.ThrowIfCancellationRequested();
            var screenText=shot==null?null:await Task.Run(()=>Grab.Text(shot),ct);
            ct.ThrowIfCancellationRequested();
            var mood="";
            var messages=agent?(shot==null?null:AssistantImage(msg,shot,screenText)):
                await Task.Run(()=>db.Build(card,opt,msg,shot,auto,out mood,screenText),ct);
            ct.ThrowIfCancellationRequested();
            targetBlock.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
            var benchmark=Stopwatch.StartNew();
            bool precise=shot!=null?Regex.IsMatch(msg,"多少|文字|读|数字|识别|什么字|几点|教室"):Regex.IsMatch(msg,"还记得|记住|记一下|叫什么|跟你说过");
            void Render(string text){
                if(exiting)return;
                bool follow=Scroll.ScrollableHeight-Scroll.VerticalOffset<68;
                targetBlock.Text=text;orb?.Tail(false);
                if(follow&&benchmark.ElapsedMilliseconds>50){ToBottom();benchmark.Restart();}
            }
            ReadAlong line=null;
            void UpdateReply(string text,bool final){
                if(text.Length==0||exiting)return;
                if(sync&&CanRead&&line==null){
                    line=reading=new ReadAlong(Render);
                    Render("正在准备语音…");
                    _=ReadReplyAloud(line,opt.Current);
                }
                if(line!=null&&line==reading){
                    if(CanRead&&line.Feed(text,final))return;
                    FoldReading();
                }
                Render(text);
            }
            var clockResult=transfer==null&&!auto&&shot==null&&(job==null||job.Verb is "助手" or "问答")?WorkSchedule.ClockAnswer(goal):null;
            string ans=direct??await Reply(messages,part=>{if(clockResult==null&&(!agent||!CanRead))UpdateReply(agent?AgentAnswer(part):Clean(part),false);},ct,shot!=null,
                agent?1700:auto?110:opt.Style=="简短"?140:330,precise||clockResult!=null,!auto&&ThinkEnabled,targetBlock);
            ct.ThrowIfCancellationRequested();
            if(!agent)ans=Clean(ans);
            else if(shot!=null)ans=AgentAnswer(ans);
            ans=WorkSchedule.CheckedAnswer(ans,clockResult);
            if(ans=="")throw new InvalidOperationException("本轮没有生成文字。");
            string report=agent?SplitSteps(targetBlock,ans):ans;
            if(agent)ReportView.SetReport(targetBlock,report);
            if(!agent)UpdateReply(ans,true);
            else Render(CanRead?"正在准备语音…":report);
            if(!exiting){
                bool contextual=agent&&shot==null&&job!=null&&(job.Verb is "助手" or "工作" or "问答"||job.Query)&&
                    ReportBody(ans) is not (NotGranted or NoShare)&&(!ans.StartsWith("工作台 ·")||ans==WindowNotFound);
                bool finish=paused!=null&&workRun?.HandoffFailed!=true&&report is not (NotGranted or NoShare)&&!report.StartsWith("工作台 ·")&&!report.StartsWith("内置文件工具已关闭");
                // A later denial must not lose operations already performed since resuming.
                var retry=paused!=null&&!finish&&workRun.Steps.Count>0?paused with {Steps=workRun.AllSteps()}:null;
                bool image=shot!=null||job?.WindowView==true&&ans.StartsWith("已调用  ·  ");
                long id=await Task.Run(()=>agent?db.CommitWork(msg,ans,contextual,image,retry,finish?paused.Last:0):
                    db.Commit(auto?"":msg,ans,shot!=null,opt.Remember,mood));
                if(finish||retry!=null)pausedReads=default;
                lastTurnUsedTool=toolTurn;
                targetBlock.Tag=id;if(userBlock!=null)userBlock.Tag=id;
                if(auto){opt.LastHello=DateTime.Now;opt.Save();}
                if(agent&&(!CanRead||ct.IsCancellationRequested||!AnnounceReport(job,report,Render)))Render(report);
                if(!agent&&!auto&&opt.Remember&&Regex.IsMatch(msg,"记住|记一下|记好|别忘"))MemBtn.ToolTip="可以在这里确认或修正记忆";
                if(!exiting)Notify();
            }
        }catch(LookUnavailable ex){
            if(!exiting){Reload();if(Input.Text.Length==0)Input.Text=msg;ShowNotice(ex.Message);}
        }catch(Exception interrupted) when(interrupted is OperationCanceledException||agent&&ct.IsCancellationRequested){
            if(!exiting&&agent)
                SavePause(msg,!ct.IsCancellationRequested,userBlock,targetBlock,shot!=null||toolTurn||readingScreen,transfer);
            else if(!exiting){
                Reload();if(!auto&&Input.Text.Length==0)Input.Text=msg;
                ShowNotice(ct.IsCancellationRequested?"已停止，未保存本轮对话。":"本轮超时，请重试。");
            }
        }catch(Exception ex){
            if(!exiting){
                Paths.Log("发送失败 "+ex.GetType().Name+(job==null?" "+Paths.Clip(ex.Message,130):""));
                Reload();if(!auto&&Input.Text.Length==0)Input.Text=msg;
                ShowNotice(ex is HttpRequestException?"本地引擎连接中断，请在设置中重启引擎。":ex.Message);
            }
        }finally{
            if(escape)UnregisterHotKey(hwnd,505);
            if(toolTurn&&shot!=null)Array.Clear(shot);
            workRun=null;toolTurn=readingScreen=false;
            sending?.Dispose();sending=null;last=DateTime.Now;
            if(!exiting){SetBusy(false);if(Scroll.ScrollableHeight-Scroll.VerticalOffset<100)ToBottom();}
        }
    }
    async void EyeClick(object s,RoutedEventArgs e){
        if(watchUntil>DateTime.Now){StopWatch();return;}
        await SelectPicture(false);
    }
    void DetachClick(object s,RoutedEventArgs e){
        picture=null;Thumb.Source=null;Attachment.Visibility=Visibility.Collapsed;orb?.SetPhoto(null);
        Hint.Text=ChatHint;
    }
    async Task SelectPicture(bool watch){
        if(UsingApi&&(watch||!opt.Api.AllowImage)){ShowNotice("API 模式下请先在设置中允许手动发图。");return;}
        CancelMicrophone();
        if(busy||exiting||selecting||Confirming||InManager||requestingDisplay)return;
        selecting=true;Overlay.Visibility=Visibility.Collapsed;Main.IsEnabled=true;
        try{
            Hide();orb?.Hide();await Task.Delay(280);DwmFlush();
            var sel=Grab.Choose(watch);
            if(sel.bytes==null)return;
            if(watch){
                await Task.Delay(170);
                if(!Grab.Owns(sel.win,sel.rect)){ShowNotice("请只框选同一个前台窗口里的内容，未开启自动看屏。");return;}
                target=sel.win;region=sel.rect;watchUntil=DateTime.Now.AddMinutes(30);nextWatch=DateTime.Now.AddMinutes(8);
                Eye.Content="停止看屏";SetStatus();ShowNotice("已开启 30 分钟陪伴。目标窗口在前台时，每 8 分钟查看一次所选区域。");
            }else{
                picture=sel.bytes;using var mem=new MemoryStream(picture);Thumb.Source=ImageFor(mem,160);Attachment.Visibility=Visibility.Visible;orb?.SetPhoto(Thumb.Source);
                Hint.Text=opt.AssistantMode?"说明需要分析的画面内容…":"问问她这张画面，或直接发送…";
            }
        }catch(Exception ex){ShowNotice("画面选取失败。"+ex.Message);}
        finally{
            selecting=false;
            if(!exiting){
                if(orb!=null){orb.Show();if(picture!=null)orb.SetExpanded(true,true);}
                else RestoreWindow();
            }
        }
    }
    void StopWatch(){
        watchUntil=DateTime.MinValue;nextWatch=DateTime.MaxValue;target=0;
        Eye.Content="看屏幕";Accompany.Content="开启 30 分钟看屏陪伴";
        SetStatus();ClearNotice(null,null);
    }
    async void AccompanyClick(object s,RoutedEventArgs e){
        if(watchUntil>DateTime.Now){StopWatch();return;}
        if(MessageBox.Show(this,"接下来 30 分钟，每隔 8 分钟尝试读取你框选的区域。仅在同一窗口位于前台时生效。画面在本机分析，回复文字会保存。请避开密码、聊天或其他隐私信息。随时可在聊天窗口或托盘停止。\n\n要选择区域吗？","限时看屏陪伴",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)==MessageBoxResult.OK)
            await SelectPicture(true);
    }
    async Task Tick(){
        if(opt.AssistantMode&&!exiting&&!busy&&!selecting&&!Confirming&&!requestingDisplay&&microphone==null&&CheckDue())return;
        if(opt.AssistantMode||UsingApi||exiting||microphone!=null)return;var now=DateTime.Now;
        if(watchUntil!=DateTime.MinValue&&now>=watchUntil)StopWatch();
        if(busy||speech.Playing||selecting||Confirming||InManager||requestingDisplay||Overlay.IsVisible||picture!=null||Input.Text.Length>0||!engine.Loaded)return;
        if(watchUntil>now&&now>=nextWatch){
            nextWatch=now.AddMinutes(8);
            if(Grab.GetForegroundWindow()!=target||!Grab.Owns(target,region))return;
            try{
                var bytes=Grab.Read(region);
                if(Grab.GetForegroundWindow()==target&&Grab.Owns(target,region))await Talk("就这张图里一个能确定的细节，像陪我看屏幕一样发一句自然的感想。不推测个人信息。",bytes,true);
            }catch{StopWatch();}
            return;
        }
        if(!opt.Reach||opt.Quiet(now.Hour)||now<opt.Snooze||(now-opt.LastHello).TotalHours<3||(now-last).TotalMinutes<90)return;
        var recent=db.Recent(1).LastOrDefault();
        if(recent==null||recent.User==""||recent.Image||now-recent.At>TimeSpan.FromDays(10))return;
        opt.LastHello=now;opt.Save();
        await Talk("（时间过去了一阵，现在轮到你主动发一条私人短消息。只输出消息本身。）",null,true);
    }
}
