using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Aemeath;
internal partial class ChatWindow {
    WorkTasks tasks;
    bool fullGrant,updatingPolicy,finished;
    int shown;
    WorkPermission Permission=>fullGrant?WorkPermission.Full:opt.WorkspaceAccess?WorkPermission.Workspace:WorkPermission.Ask;
    static readonly string[] AccessLabels={"每次询问","工作区内修改","完全权限"};
    bool FullMode=>opt.AssistantMode&&fullGrant;
    bool Review(string action,string title="确认这次操作")=>
        !exiting&&opt.AssistantMode&&(fullGrant||AskUser(action,title));
    bool AskUser(string action,string title="确认这次操作"){
        if(exiting||preview)return false;
        if(!ChatSurface.IsVisible||ChatSurface.WindowState==WindowState.Minimized)return false;
        if(action.Length<420&&action.Count(c=>c=='\n')<12)
            return MessageBox.Show(ChatSurface,action,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes&&!exiting;
        // Keep the decision visible even when the inspected document has hundreds of lines.
        var panel=new DockPanel{Margin=new Thickness(18)};
        var dialog=new Window{Title=title,Owner=ChatSurface,ShowInTaskbar=false,Content=panel,FontFamily=FontFamily,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(520,SystemParameters.WorkArea.Width*0.92),
            Height=Math.Min(490,SystemParameters.WorkArea.Height*0.8),Background=Color(opt.LightTheme?"#FFF8FA":"#1B2035")};
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
        var no=new Button{Content="取消",IsCancel=true,MinWidth=84,Height=32};
        var yes=new Button{Content="允许",MinWidth=84,Height=32,Margin=new Thickness(10,0,0,0)};
        yes.Click+=(_,_)=>dialog.DialogResult=true;
        bar.Children.Add(no);bar.Children.Add(yes);DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
        panel.Children.Add(new TextBox{Text=action,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Background=Color(opt.LightTheme?"#FFFFFF":"#292F45"),Foreground=Color(opt.LightTheme?"#202536":"#FFFFFF"),Padding=new Thickness(12),BorderThickness=new Thickness(0),FontSize=14});
        dialog.Loaded+=(_,_)=>no.Focus();
        return dialog.ShowDialog()==true&&!exiting;
    }
    void OpenWork(){
        if(busy||exiting||Confirming||selecting||requestingDisplay||InManager)return;
        RestoreWindow();WorkClick(null,null);
    }
    void WorkClick(object s,RoutedEventArgs e){
        if(busy||exiting||Confirming||InManager)return;
        CancelProbe();ApiSecret.Clear();Panel(true);
        Settings.Visibility=Apply.Visibility=Visibility.Collapsed;
        WorkPage.Visibility=Visibility.Visible;
        RefreshModePage();
    }
    void SelectChatMode(object sender,RoutedEventArgs e){
        if(busy||exiting||!WorkPage.IsVisible)return;
        bool requested=sender==AssistantModeButton;
        if(requested==opt.AssistantMode)return;
        try{
            // Resolve the folder before exposing tools or switching the task context.
            string folder=requested?SelectWorkspace(true):null;
            var next=requested?new WorkTasks(opt.Selected):null;
            StopSpeech(false);
            if(requested&&watchUntil!=DateTime.MinValue)StopWatch();
            ResetAgent();
            opt.AssistantMode=requested;tasks=next;
            if(requested)SetWorkspace(folder);
            RefreshModePage();Reload();SetStatus();opt.Save();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"切换模式");}
    }
    void NewTaskClick(object s,RoutedEventArgs e){
        if(!opt.AssistantMode||busy||exiting||Confirming)return;
        try{
            db.EndTaskContext();pausedReads=default;lastFolder="";desktopTarget=null;
            lastTurnUsedTool=false;agentBrowser.Close();StopSpeech(false);
            Dismiss(null,null);ShowNotice("已开始新任务。之前的记录仍可查看，不再作为任务上下文。");
            Input.Focus();
        }catch(Exception){TaskHint("上个任务的上下文未能清除，请稍后重试。");}
    }
    void RefreshModePage(){
        CloseLinkEditor();
        DialogTitle.Text=opt.AssistantMode?"助手工作台":"相处模式";
        CompanionPanel.Visibility=opt.AssistantMode?Visibility.Collapsed:Visibility.Visible;
        AssistantPanel.Visibility=opt.AssistantMode?Visibility.Visible:Visibility.Collapsed;
        CompanionTitle.Text="和"+card.Name+"聊聊天";
        void Highlight(Button b,bool on){
            b.Background=on?Color("#A64070"):System.Windows.Media.Brushes.Transparent;
            if(on)b.Foreground=System.Windows.Media.Brushes.White;
            else b.SetResourceReference(ForegroundProperty,"Ink");
            b.FontWeight=on?System.Windows.FontWeights.SemiBold:System.Windows.FontWeights.Normal;
        }
        Highlight(CompanionModeButton,!opt.AssistantMode);Highlight(AssistantModeButton,opt.AssistantMode);
        finished=false;shown=4;WorkEntry.Clear();WorkTip.Visibility=Visibility.Collapsed;
        WorkList.Children.Clear();WorkTip.Text="";
        UpdateWorkMode();
        if(opt.AssistantMode){ShowTasks();WorkEntry.Focus();}
        Sheet.ScrollToTop();
    }
    void UpdateWorkMode(){
        RefreshLinkSummary();
        updatingPolicy=true;
        WorkPolicy.ItemsSource=QuickPolicy.ItemsSource=AccessLabels;
        WorkPolicy.SelectedIndex=QuickPolicy.SelectedIndex=(int)Permission;
        updatingPolicy=false;
        QuickPolicy.Visibility=opt.AssistantMode?Visibility.Visible:Visibility.Collapsed;
        QuickPolicy.SetResourceReference(ForegroundProperty,FullMode?"Accent":"Ink");
        Input.Margin=new Thickness(0,0,opt.AssistantMode?185:72,0);
        Hint.Margin=new Thickness(0,3,Input.Margin.Right,0);
        if(picture==null&&microphone==null)Hint.Text=ChatHint;
        Accompany.Visibility=opt.AssistantMode?Visibility.Collapsed:Visibility.Visible;
        ApiHistory.Content=opt.AssistantMode?"附带当前任务的近期问题和结果（含本地记录）":"附带近期对话和相关记忆（含本地历史）";
        UseSpeech.Content=opt.AssistantMode?"仅朗读最终汇报，文字随声音显示":"自动朗读回复，文字随声音显示";
        RefreshSpeech();
        WorkButton.Content=opt.AssistantMode?"助手模式 ▾":"陪伴模式 ▾";
        WorkButton.ToolTip=opt.External.Active!=null?LinkSummary.Text:
            opt.AssistantMode?"切换模式和打开工作台\n"+opt.WorkFolder:"切换模式 · 配置外部 Agent";
        WorkScope.Text=Permission switch{
            WorkPermission.Workspace=>"工作区内可直接读写。联网、命令、桌面和对外传输需确认。重启恢复每次询问。",
            WorkPermission.Full=>"本次运行免确认。会直接执行已启用的命令、鼠键和扩展，允许跨目录读写、联网及分享工具结果。若已开启按需看屏，本地模型也可免确认读取当前屏幕。重启恢复每次询问。",
            _=>"逐项展示准备使用的工具、操作和范围，允许后执行。"
        };
        WorkScope.SetResourceReference(TextBlock.ForegroundProperty,FullMode?"Accent":"Muted");
        bool has=!string.IsNullOrWhiteSpace(opt.WorkFolder);
        QuickPolicy.ToolTip="工具权限 · "+WorkScope.Text;
        FolderPath.Text=has?opt.WorkFolder:"请选择工作目录，或使用默认目录。";
        AllowFiles.IsChecked=has&&opt.WorkFiles;
        AllowCommands.IsChecked=commandGrant;
        AllowWeb.IsChecked=opt.AllowWebTools;
        UpdateDesktopPanel();
        ForgetFolder.ToolTip=DefaultWorkspace;
        ForgetFolder.IsEnabled=!StringComparer.OrdinalIgnoreCase.Equals(opt.WorkFolder,DefaultWorkspace);
        KnowledgePath.Text=string.IsNullOrEmpty(opt.KnowledgeFolder)?"选一个只读目录，可查文本、Office 和 PDF 资料。":opt.KnowledgeFolder;
        ForgetKnowledge.Visibility=string.IsNullOrEmpty(opt.KnowledgeFolder)?Visibility.Collapsed:Visibility.Visible;
        ExtensionsPath.Text=string.IsNullOrEmpty(opt.ExtensionFolder)?"未启用。选择可信的插件与 MCP 配置目录。":opt.ExtensionFolder;
        ForgetExtensions.Visibility=string.IsNullOrEmpty(opt.ExtensionFolder)?Visibility.Collapsed:Visibility.Visible;
    }
    void SaveWorkOptions(){
        opt.Save();UpdateWorkMode();SetStatus();
    }
    void PolicyWheel(object sender,MouseWheelEventArgs e){
        if(sender is ComboBox combo&&combo.IsDropDownOpen)return;
        // Scrolling the sheet should never change the chosen access level.
        e.Handled=true;
        if(sender==WorkPolicy)Sheet.ScrollToVerticalOffset(Sheet.VerticalOffset-e.Delta*0.65);
    }
    void ChangePolicy(object s,SelectionChangedEventArgs e){
        if(!opt.AssistantMode||updatingPolicy||s is not ComboBox picker||picker.SelectedIndex<0||busy)return;
        var mode=(WorkPermission)picker.SelectedIndex;
        fullGrant=mode==WorkPermission.Full;opt.WorkspaceAccess=mode==WorkPermission.Workspace;
        SaveWorkOptions();
    }
    // Paths.Data equals the installation folder normally, and the isolated
    // diagnostic profile in tests, even when --assets points at an installation.
    static string DefaultWorkspace=>Paths.D("workspace");
    static string ResolveWorkspace(string selected){
        if(string.IsNullOrWhiteSpace(selected)){
            selected=DefaultWorkspace;
            Directory.CreateDirectory(selected);
        }
        return new Workspace(selected,WorkPermission.Ask).Root;
    }
    string SelectWorkspace(bool entering){
        string choice=null;
        if(!preview){
            var picker=new OpenFolderDialog{
                Title=entering?"选择助手工作目录 · 取消则使用程序目录下的 workspace":"更换工作目录 · 取消则保留当前目录",
                InitialDirectory=Directory.Exists(opt.WorkFolder)?opt.WorkFolder:Paths.Data
            };
            if(picker.ShowDialog(this)==true)choice=picker.FolderName;
        }
        if(choice==null&&!entering)return null;
        return ResolveWorkspace(choice);
    }
    void SetWorkspace(string folder){
        if(!StringComparer.OrdinalIgnoreCase.Equals(opt.WorkFolder,folder)){
            ResetAgent();opt.WorkFolder=folder;opt.WorkFiles=true;
        }
    }
    void RestoreWorkspace(){
        if(!opt.AssistantMode)return;
        try{
            bool empty=string.IsNullOrWhiteSpace(opt.WorkFolder);
            if(!empty&&Directory.Exists(opt.WorkFolder)){
                opt.WorkFolder=ResolveWorkspace(opt.WorkFolder);return;
            }
            string folder=IsVisible&&!preview?SelectWorkspace(true):ResolveWorkspace(null);
            SetWorkspace(folder);opt.Save();
            if(!empty)ShowNotice("原工作目录不可用，当前工作目录为 "+folder);
        }catch(Exception ex){
            opt.WorkFolder="";opt.WorkFiles=false;
            ShowNotice("工作目录不可用，请在左上角工作台重新选择。"+ex.Message);
        }
        UpdateWorkMode();
    }
    bool PickFolder(bool useDefault=false){
        if(!opt.AssistantMode||busy||exiting)return false;
        try{
            var folder=useDefault?ResolveWorkspace(null):SelectWorkspace(false);
            if(folder==null)return false;
            SetWorkspace(folder);SaveWorkOptions();return true;
        }catch(Exception ex){if(!preview)MessageBox.Show(this,ex.Message,"选择工作目录");return false;}
    }
    void ChooseFolder(object s,RoutedEventArgs e)=>PickFolder();
    void ClearFolder(object s,RoutedEventArgs e)=>PickFolder(true);
    bool EnsureFolder()=>!string.IsNullOrWhiteSpace(opt.WorkFolder)||PickFolder(true);
    void ToggleFiles(object s,RoutedEventArgs e){
        bool enable=AllowFiles.IsChecked==true;
        opt.WorkFiles=enable&&EnsureFolder();SaveWorkOptions();
    }
    void WorkExample(object s,RoutedEventArgs e){
        if(Input.Text.Length!=0&&!AskUser("输入框有未发出的文字，替换为示例指令吗？"))return;
        Dismiss(null,null);Input.Text=(string)((Button)s).Tag;Input.CaretIndex=Input.Text.Length;Input.Focus();
    }
    void TaskHint(string msg){WorkTip.Text=msg;WorkTip.Visibility=Visibility.Visible;}
    void ToggleFinished(object s,RoutedEventArgs e){finished=!finished;shown=4;ShowTasks();}
    void ExpandTasks(object s,RoutedEventArgs e){shown+=20;ShowTasks();}
    void ShowTasks(){
        if(!opt.AssistantMode||tasks==null)return;
        var items=tasks.List(finished);
        WorkSummary.Text=(finished?"已完成":"待办")+"  ·  "+items.Count+(items.Count==200?"+":"");
        Finished.Content=finished?"看待办":"已完成";
        WorkList.Children.Clear();
        MoreTasks.Visibility=items.Count>shown?Visibility.Visible:Visibility.Collapsed;
        foreach(var item in items.Take(shown)){
            var row=new StackPanel{Margin=new Thickness(0,10,0,1)};
            row.Children.Add(new TextBlock{Text=$"#{item.Id}   {item.Title}",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Medium});
            row.Children.Add(new TextBlock{Text=item.When,Style=(Style)FindResource("Desc")});
            var buttons=new WrapPanel{Margin=new Thickness(0,5,0,0)};
            void Add(string label,string verb){
                var btn=new Button{Content=label,Style=(Style)FindResource("Chip"),Padding=new Thickness(8,4,8,4)};
                btn.SetResourceReference(BackgroundProperty,"Paper");
                btn.Click+=(_,_)=>{
                    if(verb=="删除"&&!Review($"从清单中删除「{item.Title}」及其提醒吗？","删除待办"))return;
                    tasks.Change(item.Id,verb,verb=="稍后"?DateTime.Now.AddMinutes(10):null);
                    ShowTasks();
                };
                buttons.Children.Add(btn);
            }
            if(finished)Add("恢复","恢复");
            else {Add(item.Cycle==Repeat.Once?"完成":"结束重复","完成");if(item.Cycle==Repeat.Once)Add("10 分钟后提醒","稍后");}
            Add("删除","删除");row.Children.Add(buttons);WorkList.Children.Add(row);
        }
    }
    void WorkKey(object s,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;AddWork(s,e);}}
    void AddWork(object s,RoutedEventArgs e){
        if(!opt.AssistantMode||tasks==null)return;
        string text=WorkEntry.Text.Trim();
        if(text==""){TaskHint("先写下事项。");return;}
        try{
            var request=WorkRequest.Parse(text)??new WorkRequest("待办",text);
            if(request.Verb is not ("提醒" or "待办")||request.Arg==""){TaskHint("这里添加待办或提醒，其他指令请在聊天框发送。");return;}
            TaskHint(CreateTask(request));finished=false;WorkEntry.Clear();ShowTasks();
        }catch(Exception ex){TaskHint(ex.Message);}
    }
    string CreateTask(WorkRequest req){
        if(req.Verb=="待办"){
            long id=tasks.Add(new[]{req.Arg})[0];
            return $"已添加待办 #{id}  {req.Arg}。完成后可以告诉我「完成待办 {id}」。";
        }
        var (title,due,cycle)=WorkSchedule.Parse(req.Arg,DateTime.Now);
        var item=new WorkTask(tasks.Add(new[]{title},due,cycle)[0],title,due,cycle,false,false);
        return $"已设置提醒，将在 {item.When} 提醒你。\n#{item.Id}  {item.Title}";
    }
    bool CheckDue(){
        if(!opt.AssistantMode||tasks==null)return false;
        try{
            var pending=tasks.Due(DateTime.Now);
            if(pending.Count==0)return false;
            string message="到期提醒\n"+
                string.Join("\n",pending.Take(10).Select(t=>$"#{t.Id}  {t.Title}"))+
                (pending.Count>10?$"\n还有 {pending.Count-10} 项，请看工作台。":"");
            long id=db.CommitWork("",message);Stamp(DateTime.Now);Bubble(message,false,DateTime.Now,false,id);
            if(WorkPage.IsVisible){ShowTasks();TaskHint(message);}
            ToBottom();Notify();last=DateTime.Now;return true;
        }catch(Exception err){Paths.Log("待办提醒 "+err.GetType().Name);return false;}
    }
}
