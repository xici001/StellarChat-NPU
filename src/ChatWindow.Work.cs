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
            var next=requested?new WorkTasks(opt.Selected):null;
            ResetAgent();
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
            WorkPermission.Workspace=>"工作区内可直接读写。联网、命令、桌面和对外传输需确认。重启恢复每次询问。",
            WorkPermission.Full=>"本次运行免确认。会直接执行已启用的命令、鼠键和扩展，允许跨目录读写、联网及分享工具结果。若已开启按需看屏，本地模型也可免确认读取当前屏幕。重启恢复每次询问。",
            _=>"逐项展示准备使用的工具、操作和范围，允许后执行。"
        };
        WorkScope.SetResourceReference(TextBlock.ForegroundProperty,FullMode?"Accent":"Muted");
        bool has=!string.IsNullOrWhiteSpace(opt.WorkFolder);
        FolderPath.Text=has?opt.WorkFolder:"给出完整路径后，可单次授权模型调用读取工具。";
        AllowFiles.IsChecked=has&&opt.WorkFiles;
        AllowCommands.IsChecked=commandGrant;
        AllowWeb.IsChecked=opt.AllowWebTools;
        UpdateDesktopPanel();
        ForgetFolder.Visibility=has?Visibility.Visible:Visibility.Collapsed;
        KnowledgePath.Text=string.IsNullOrEmpty(opt.KnowledgeFolder)?"选一个只读目录，可查文本、Office 和 PDF 资料。":opt.KnowledgeFolder;
        ForgetKnowledge.Visibility=string.IsNullOrEmpty(opt.KnowledgeFolder)?Visibility.Collapsed:Visibility.Visible;
        ExtensionsPath.Text=string.IsNullOrEmpty(opt.ExtensionFolder)?"未启用。选择可信的插件与 MCP 配置目录。":opt.ExtensionFolder;
        ForgetExtensions.Visibility=string.IsNullOrEmpty(opt.ExtensionFolder)?Visibility.Collapsed:Visibility.Visible;
    }
    void SaveWorkOptions(){
        opt.Save();UpdateWorkMode();SetStatus();
    }
    void PolicyWheel(object sender,MouseWheelEventArgs e){
        if(WorkPolicy.IsDropDownOpen)return;
        // Scrolling the sheet should never change the chosen access level.
        e.Handled=true;
        Sheet.ScrollToVerticalOffset(Sheet.VerticalOffset-e.Delta*0.65);
    }
    void ChangePolicy(object s,SelectionChangedEventArgs e){
        if(!opt.AssistantMode||updatingPolicy||WorkPolicy.SelectedIndex<0||busy)return;
        var mode=(WorkPermission)WorkPolicy.SelectedIndex;
        fullGrant=mode==WorkPermission.Full;opt.WorkspaceAccess=mode==WorkPermission.Workspace;
        SaveWorkOptions();
    }
    bool PickFolder(){
        var picker=new OpenFolderDialog{Title="选择工作区 · 建议使用独立的本地文件夹"};
        if(picker.ShowDialog(this)!=true)return false;
        try{
            var space=new Workspace(picker.FolderName,WorkPermission.Ask);
            if(!space.Root.Equals(opt.WorkFolder,StringComparison.OrdinalIgnoreCase)){
                ResetAgent();opt.WorkFiles=false;opt.WorkFolder=space.Root;
            }
            SaveWorkOptions();return true;
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"选择工作区");return false;}
    }
    void ChooseFolder(object s,RoutedEventArgs e)=>PickFolder();
    void ClearFolder(object s,RoutedEventArgs e){
        ResetAgent();opt.WorkFolder="";opt.WorkFiles=false;SaveWorkOptions();
    }
    bool EnsureFolder()=>!string.IsNullOrWhiteSpace(opt.WorkFolder)||PickFolder();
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
