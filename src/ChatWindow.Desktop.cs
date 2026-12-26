using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Aemeath;
internal partial class ChatWindow {
    const string BindHelp="工作台 · 请在「桌面操作」中允许目标软件，或用「/选择软件 记事本」申请授权。";
    const string WindowNotFound="工作台 · 未找到对应的普通窗口。请打开并还原软件，或在「桌面操作」选择它。";
    readonly Dictionary<string,string> allowedApps=new(StringComparer.OrdinalIgnoreCase);
    bool allowAppRequests=true;
    bool CanRequestApp=>opt.AssistantMode&&!FullMode&&allowAppRequests;
    bool Granted(DesktopTarget t)=>t!=null&&!string.IsNullOrEmpty(t.Executable)&&allowedApps.ContainsKey(t.Executable);
    void UpdateDesktopPanel(){
        RequestApp.IsChecked=allowAppRequests;
        RequestApp.IsEnabled=!FullMode;
        GrantedList.Children.Clear();
        foreach(var (file,name) in allowedApps){
            var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
            var revoke=new Button{Content="撤销",Style=(Style)FindResource("Chip"),Padding=new Thickness(9,4,9,4),Margin=new Thickness(6,0,0,0)};
            revoke.Click+=(_,_)=>RevokeApplication(file);
            DockPanel.SetDock(revoke,Dock.Right);row.Children.Add(revoke);
            Button ActionButton(string title,string tip){
                var b=new Button{Content=title,ToolTip=tip,Style=(Style)FindResource("Chip"),Padding=new Thickness(8,4,8,4),Margin=new Thickness(5,0,0,0)};
                DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);return b;
            }
            var alias=ActionButton("别名","为这个程序设置方便称呼的名字");
            alias.Click+=(_,_)=>{
                AliasEditor.Tag=file;AliasEditor.Visibility=Visibility.Visible;
                AliasText.Text=name;AliasText.Focus();AliasText.SelectAll();
            };
            var start=ActionButton("启动","打开或切换到此软件，不点击游戏按钮");
            start.Click+=async (_,_)=>{
                if(busy||openingApp||!opt.AssistantMode||!allowedApps.ContainsKey(file))return;
                PickerHint.Text="正在启动 "+name+"…";
                try{PickerHint.Text=await RunLaunch(new("打开应用",name),null,PickerHint,life.Token,file);}
                catch(OperationCanceledException){}catch{PickerHint.Text="启动失败，请检查程序路径和系统权限。";}
            };
            bool active=string.Equals(desktopTarget?.Executable,file,StringComparison.OrdinalIgnoreCase);
            var choose=new Button{Style=(Style)FindResource("Chip"),Padding=new Thickness(8,4,8,4),Margin=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=file+"\n点击切换目标窗口",
                Content=new TextBlock{Text=(active?"●  ":"✓  ")+name+(active?"  ·  "+desktopTarget.Title:""),TextTrimming=TextTrimming.CharacterEllipsis}};
            if(active)choose.Background=Color("#99543363");
            choose.Click+=(_,_)=>{
                var windows=DesktopTools.Windows().Where(t=>file.Equals(t.Executable,StringComparison.OrdinalIgnoreCase)).ToList();
                ShowWindows(windows,false);
                if(windows.Count==1)Grant(windows[0]);
                else if(windows.Count>1){PickerHint.Text="此软件有多个窗口，请选择一个再点「允许」。";DesktopPicker.IsDropDownOpen=true;}
            };
            row.Children.Add(choose);GrantedList.Children.Add(row);
        }
        GrantButton.IsEnabled=DesktopPicker.SelectedItem!=null;
        DesktopHint.Text=$"仅打开或按要求截图无需鼠键授权。已允许操作 {allowedApps.Count} 个软件，本次运行有效。"+
            (FullMode?"完全权限下只操作列表内的软件，不弹窗。":allowAppRequests?"新软件需先获得你的授权。":"只操作列表内的软件。")+
            "会占用实际鼠键，按 Esc 停止。";
    }
    void CancelAlias(object sender,RoutedEventArgs e){
        AliasEditor.Visibility=Visibility.Collapsed;AliasEditor.Tag=null;AliasText.Clear();
    }
    void ApplyAlias(object sender,RoutedEventArgs e){
        if(AliasEditor.Tag is not string file||!allowedApps.ContainsKey(file)||busy)return;
        string label=AliasText.Text.Trim();
        if(!AppCatalog.SafeName(label)||allowedApps.Any(t=>t.Key!=file&&appNames.Matches(t.Key,t.Value,label))){
            PickerHint.Text="请填写唯一的软件名，不要用路径或命令。";return;
        }
        allowedApps[file]=label;customLabels.Add(file);CancelAlias(null,null);UpdateDesktopPanel();
        PickerHint.Text="可以说「帮我打开"+label+"」。游戏也可说「启动游戏"+label+"」。";
    }
    void ChangeAppRequest(object sender,RoutedEventArgs e){
        if(!FullMode)allowAppRequests=RequestApp.IsChecked==true;
        UpdateDesktopPanel();
    }
    void ShowWindows(List<DesktopTarget> windows,bool keepSelection){
        var old=keepSelection?DesktopPicker.SelectedItem as DesktopTarget:null;
        DesktopPicker.ItemsSource=windows;
        DesktopPicker.SelectedItem=windows.FirstOrDefault(t=>t.SameInstance(old));
        if(DesktopPicker.SelectedIndex<0&&windows.Count==1)DesktopPicker.SelectedIndex=0;
        if(DesktopPicker.SelectedIndex<0)PickerHint.Text=windows.Count==0?"没有可用的窗口，请打开并还原软件。":$"可选 {windows.Count} 个窗口。选中后点「允许」，可添加多个软件。";
    }
    void RefreshTargets(object sender,RoutedEventArgs e)=>ShowWindows(DesktopTools.Windows(),true);
    void OpenApplications(object sender,EventArgs e){
        if(!preview&&DesktopPicker.Items.Count==0)RefreshTargets(null,null);
    }
    void TargetChanged(object sender,SelectionChangedEventArgs e){
        if(GrantButton==null||PickerHint==null)return;
        var current=DesktopPicker.SelectedItem as DesktopTarget;
        GrantButton.IsEnabled=current!=null;
        DesktopPicker.ToolTip=current?.Executable;
        if(current!=null)PickerHint.Text=Paths.Clip(current.Executable,110);
    }
    void Grant(DesktopTarget window){
        if(!customLabels.Contains(window.Executable))allowedApps[window.Executable]=appNames.Label(window.Executable,window.AppName);
        desktopTarget=window;
        UpdateDesktopPanel();
    }
    async void GrantApplication(object sender,RoutedEventArgs e){
        if(busy||!opt.AssistantMode||DesktopPicker.SelectedItem is not DesktopTarget selected)return;
        if(selected.ProcessName.Equals("launcher_main",StringComparison.OrdinalIgnoreCase)){
            try{
                await IndexApplications(life.Token);
                string entry=await Task.Run(()=>appNames.SignedEntry(selected.Executable),life.Token);
                if(exiting||busy||!opt.AssistantMode||!ReferenceEquals(DesktopPicker.SelectedItem,selected))return;
                if(entry!=null)appNames.Add(appNames.Label(entry,"launcher"),selected.Executable);
            }catch(OperationCanceledException){return;}catch(TimeoutException){if(busy||exiting||!opt.AssistantMode||!ReferenceEquals(DesktopPicker.SelectedItem,selected))return;}
        }
        if(!DesktopTools.Valid(selected)){RefreshTargets(null,null);PickerHint.Text="窗口已变化，请重新选择。";return;}
        Grant(selected);
    }
    async void PickApplication(object sender,RoutedEventArgs e){
        if(busy||!opt.AssistantMode)return;
        var dialog=new OpenFileDialog{Title="选择可操作的软件 · 仅本次运行",Filter="应用程序|*.exe",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        string file=Path.GetFullPath(dialog.FileName);
        if(!AppCatalog.LocalExe(file)){PickerHint.Text="请选择其他本机应用程序的 EXE 文件。";return;}
        try{await IndexApplications(life.Token,true);}catch(OperationCanceledException){return;}catch(TimeoutException){}
        if(exiting||busy||!opt.AssistantMode)return;
        if(!customLabels.Contains(file))allowedApps[file]=appNames.Label(file,DesktopTools.AppName(Path.GetFileNameWithoutExtension(file)));
        var matches=DesktopTools.Windows().Where(t=>file.Equals(t.Executable,StringComparison.OrdinalIgnoreCase)).ToList();
        ShowWindows(matches,false);
        if(matches.Count==1)desktopTarget=matches[0];
        else PickerHint.Text=matches.Count==0?"已允许启动和操作。可以说「帮我打开"+allowedApps[file]+"」。":"已允许。请选中需要操作的窗口。";
        UpdateDesktopPanel();
    }
    void RevokeApplication(string file){
        allowedApps.Remove(file);customLabels.Remove(file);
        if(AliasEditor.Tag as string==file)CancelAlias(null,null);
        if(desktopTarget?.Previous!=null&&!Granted(desktopTarget.Previous))desktopTarget.Previous=null;
        if(!Granted(desktopTarget))desktopTarget=null;
        UpdateDesktopPanel();
    }
    // Resolve by app identity first. Window text never grants access to another process.
    static DesktopTarget MatchTarget(IEnumerable<DesktopTarget> windows,string arg,DesktopTarget current,out string failure,Dictionary<string,string> grants=null,AppCatalog index=null){
        failure=null;
        var parts=arg.Split(new[]{'|','｜'},2,StringSplitOptions.TrimEntries);
        string app=parts[0].Trim('"','“','”');
        if(app is "当前" or "当前窗口" or "已选窗口"){
            var same=windows.FirstOrDefault(t=>t.SameInstance(current));
            if(same==null)failure=BindHelp;
            return same;
        }
        if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app[..^4];
        var hits=windows.Where(t=>(t.Matches(app)||grants!=null&&grants.TryGetValue(t.Executable,out var name)&&index.Matches(t.Executable,name,app))&&(parts.Length<2||t.Title.Contains(parts[1],StringComparison.OrdinalIgnoreCase))).ToArray();
        if(hits.Length==1)return hits[0];
        var preferred=hits.FirstOrDefault(t=>t.SameInstance(current));
        if(preferred!=null)return preferred;
        failure=hits.Length==0?WindowNotFound:
            "工作台 · 找到多个窗口，请先在「桌面操作」选定一个，或用「/选择软件 软件名 | 窗口标题关键词」。";
        return null;
    }
    bool AuthorizeApp(DesktopTarget window,Func<string,string,bool> ask){
        if(!opt.AssistantMode||exiting||string.IsNullOrEmpty(window?.Executable))return false;
        if(Granted(window))return true;
        if(!CanRequestApp)return false;
        return ask($"允许本次运行期间操作 {window.AppName} 的普通窗口吗？\n\n程序  ·  {window.Executable}\n窗口  ·  {window.Title}\n\n可读取可见控件并使用真实鼠键。请关闭敏感页面。可在工作台撤销，按 Esc 停止当前任务。","申请软件授权");
    }
    async Task<string> RunDesktop(WorkRequest req,bool proposed,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(req.Verb=="窗口"){
            if(proposed||!AllowAction("列出本机当前可见窗口的标题与进程名。",true))return NotGranted;
            return "可用窗口\n"+string.Join("\n",DesktopTools.Windows().Select(t=>t.ToString()))+"\n用「/选择软件 软件名」选定目标。";
        }
        if(req.Verb=="选择软件"){
            var old=desktopTarget;desktopTarget=null;
            if(old!=null)old.Previous=null;
            await IndexApplications(token);
            var chosen=MatchTarget(preview?testTargets:DesktopTools.Windows(),req.Arg,old,out string problem,allowedApps,appNames);
            if(chosen==null){UpdateDesktopPanel();return problem;}
            if(!Granted(chosen)&&!CanRequestApp){UpdateDesktopPanel();return BindHelp;}
            if(!AuthorizeApp(chosen,AskUser)){UpdateDesktopPanel();return NotGranted;}
            token.ThrowIfCancellationRequested();
            if((!preview&&!DesktopTools.Valid(chosen))||!opt.AssistantMode)return BindHelp;
            if(proposed&&Granted(old)&&!chosen.SameInstance(old)){
                old.Previous=null;chosen.Previous=old;
            }
            Grant(chosen);
            return "目标已选定 · "+chosen.AppName+"。可用「/控件」查看当前窗口。";
        }
        var target=desktopTarget;
        if(!Granted(target))return BindHelp;
        if(!proposed)target.Previous=null;
        string action=$"目标窗口  ·  {target}\n程序  ·  {target.Executable}\n\n{req.Verb}  {req.Arg}"+
            (proposed&&req.Verb!="控件"?"\n操作后将刷新可见控件。":"")+"\n\n按 Esc 停止任务。";
        if(!AllowAction(action,true))return NotGranted;
        token.ThrowIfCancellationRequested();
        if(!ReferenceEquals(target,desktopTarget)||!Granted(target)||!opt.AssistantMode)return BindHelp;
        if(preview){testInputs.Add((target,req));return req.Verb=="控件"?"#1 Edit":"已发送"+req.Verb;}
        string result=await DesktopTools.Perform(target,req,token);
        if(proposed&&req.Verb!="控件"){
            try{result+="\n更新后的控件\n"+await DesktopTools.Observe(target,token);}
            catch(Exception ex) when(ex is not OperationCanceledException){return "工作台 · "+result+" 窗口发生变化，已停止后续操作。";}
        }
        return result;
    }
}
