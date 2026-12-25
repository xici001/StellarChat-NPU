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
    bool Review(string action,string title="确认这次操作"){
        if(exiting||preview)return false;
        if(!ChatSurface.IsVisible||ChatSurface.WindowState==WindowState.Minimized)return false;
        return MessageBox.Show(ChatSurface,action,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes&&!exiting;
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
            var next=requested?new WorkTasks(opt.Selected):null;
            fullGrant=false;
            opt.AssistantMode=requested;tasks=next;
            RefreshModePage();SetStatus();opt.Save();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"切换模式");}
    }
    void RefreshModePage(){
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
        updatingPolicy=true;
        WorkPolicy.ItemsSource=AccessLabels;WorkPolicy.SelectedIndex=(int)Permission;
        updatingPolicy=false;
        WorkButton.Content=opt.AssistantMode?"助手模式 ▾":"陪伴模式 ▾";
        WorkButton.ToolTip=opt.AssistantMode?"工作台 · "+AccessLabels[(int)Permission]:"切换模式 · 工作工具已暂停";
        WorkScope.Text=Permission switch{
            WorkPermission.Workspace=>"内置工具可直接处理工作区文件。向 API 发送内容或交给 Harness 前会询问。",
            WorkPermission.Full=>"仅本次生效。允许跨目录处理文件、发送资料和委托执行命令，请只处理可信内容。",
            _=>"每次调用工具前显示操作和范围。委托按整项任务确认，子步骤由 Harness 管理。"
        };
        bool has=!string.IsNullOrWhiteSpace(opt.WorkFolder),linked=!string.IsNullOrWhiteSpace(opt.HarnessExe);
        FolderPath.Text=has?opt.WorkFolder:"未选择。先选一个专用文件夹，再按需开启工具。";
        AllowFiles.IsChecked=has&&opt.WorkFiles;
        ForgetFolder.Visibility=has?Visibility.Visible:Visibility.Collapsed;
        HostPath.Text=linked?opt.HarnessExe+"\n仅「/委托」调用，使用 Harness 自己的账户和模型。":"已关闭。接入后可按指令联网、运行命令或修改资料。";
        ForgetHost.Visibility=linked?Visibility.Visible:Visibility.Collapsed;
        ChooseHost.Content=linked?"更换程序":"选择程序";
    }
    void SaveWorkOptions(){
        opt.Save();UpdateWorkMode();SetStatus();
    }
    void ChangePolicy(object s,SelectionChangedEventArgs e){
        if(!opt.AssistantMode||updatingPolicy||WorkPolicy.SelectedIndex<0||busy)return;
        var mode=(WorkPermission)WorkPolicy.SelectedIndex;
        if(mode==WorkPermission.Full&&!Review("本次运行中，已启用的工具可以访问工作区外的文件、把资料发给配置的服务，Harness 可联网、运行命令和删除文件，不再逐项询问。\n\n只对可信任务开启。关闭应用、换角色或更换工具后恢复每次询问。确认开启吗？","开启完全权限")){
            UpdateWorkMode();return;
        }
        fullGrant=mode==WorkPermission.Full;opt.WorkspaceAccess=mode==WorkPermission.Workspace;
        SaveWorkOptions();
    }
    bool PickFolder(){
        var picker=new OpenFolderDialog{Title="选择工作区 · 建议使用独立的本地文件夹"};
        if(picker.ShowDialog(this)!=true)return false;
        try{
            var space=new Workspace(picker.FolderName,WorkPermission.Ask);
            if(!space.Root.Equals(opt.WorkFolder,StringComparison.OrdinalIgnoreCase)){
                fullGrant=false;opt.WorkspaceAccess=false;opt.WorkFiles=false;opt.HarnessExe="";opt.WorkFolder=space.Root;
            }
            SaveWorkOptions();return true;
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"选择工作区");return false;}
    }
    void ChooseFolder(object s,RoutedEventArgs e)=>PickFolder();
    void ClearFolder(object s,RoutedEventArgs e){
        opt.WorkFolder=opt.HarnessExe="";opt.WorkspaceAccess=opt.WorkFiles=fullGrant=false;SaveWorkOptions();
    }
    bool EnsureFolder()=>!string.IsNullOrWhiteSpace(opt.WorkFolder)||PickFolder();
    void ToggleFiles(object s,RoutedEventArgs e){
        bool enable=AllowFiles.IsChecked==true;
        opt.WorkFiles=enable&&EnsureFolder();fullGrant=false;SaveWorkOptions();
    }
    void ChooseHarness(object s,RoutedEventArgs e){
        if(!EnsureFolder())return;
        var picker=new OpenFileDialog{Title="选择已安装的可信 DeepSeek Harness 桌面程序",Filter="DeepSeek Harness|DeepSeek Harness.exe"};
        if(picker.ShowDialog(this)!=true)return;
        try{
            HarnessBridge.Validate(picker.FileName);
            if(!Review("只选择你信任的官方安装。\n\n"+picker.FileName+"\n工作目录\n"+opt.WorkFolder+
                "\n\n发送 /委托 时，它可读取文件、运行命令、按自身设置联网或产生费用。关闭内置文件工具不会限制 Harness。接入吗？","连接 DeepSeek Harness"))return;
            opt.HarnessExe=picker.FileName;fullGrant=false;SaveWorkOptions();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"连接 Harness");}
    }
    void ClearHarness(object s,RoutedEventArgs e){opt.HarnessExe="";fullGrant=false;SaveWorkOptions();}
    void WorkExample(object s,RoutedEventArgs e){
        if(Input.Text.Length!=0&&!Review("输入框有未发出的文字，替换为示例指令吗？"))return;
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
            return $"记下啦，#{id}  {req.Arg}。完成后可以告诉我「完成待办 {id}」。";
        }
        var (title,due,cycle)=WorkSchedule.Parse(req.Arg,DateTime.Now);
        var item=new WorkTask(tasks.Add(new[]{title},due,cycle)[0],title,due,cycle,false,false);
        return $"好呀，我会在 {item.When} 提醒你。\n#{item.Id}  {item.Title}";
    }
    bool CheckDue(){
        if(!opt.AssistantMode||tasks==null)return false;
        try{
            var pending=tasks.Due(DateTime.Now);
            if(pending.Count==0)return false;
            string message=(string.IsNullOrWhiteSpace(opt.CallMe)?"":opt.CallMe+"，")+"到时间啦。之前说好要提醒你的事，还记得吗？\n"+
                string.Join("\n",pending.Take(10).Select(t=>$"#{t.Id}  {t.Title}"))+
                (pending.Count>10?$"\n还有 {pending.Count-10} 项，请看工作台。":"");
            long id=db.CommitWork("",message);Stamp(DateTime.Now);Bubble(message,false,DateTime.Now,false,id);
            if(WorkPage.IsVisible){ShowTasks();TaskHint(message);}
            ToBottom();Notify();last=DateTime.Now;return true;
        }catch(Exception err){Paths.Log("待办提醒 "+err.GetType().Name);return false;}
    }
}
