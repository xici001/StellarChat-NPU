using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Aemeath;
internal partial class ChatWindow {
    const string BindHelp="工作台 · 请在「桌面操作」中允许目标软件，或用「/选择软件 记事本」申请授权。";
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
        DesktopHint.Text=$"已允许 {allowedApps.Count} 个软件，仅本次运行有效。"+
            (FullMode?"完全权限下只操作列表内的软件，不弹窗。":allowAppRequests?"新软件需先获得你的授权。":"只操作列表内的软件。")+
            "会占用实际鼠键，按 Esc 停止。";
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
        allowedApps[window.Executable]=window.AppName;
        desktopTarget=window;
        UpdateDesktopPanel();
    }
    void GrantApplication(object sender,RoutedEventArgs e){
        if(busy||!opt.AssistantMode||DesktopPicker.SelectedItem is not DesktopTarget selected)return;
        if(!DesktopTools.Valid(selected)){RefreshTargets(null,null);PickerHint.Text="窗口已变化，请重新选择。";return;}
        Grant(selected);
    }
    void PickApplication(object sender,RoutedEventArgs e){
        if(busy||!opt.AssistantMode)return;
        var dialog=new OpenFileDialog{Title="选择可操作的软件 · 仅本次运行",Filter="应用程序|*.exe",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        string file=Path.GetFullPath(dialog.FileName);
        if(!Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase)||file.StartsWith(@"\\")||
           file.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)){PickerHint.Text="请选择其他本机应用程序的 .exe 文件。";return;}
        allowedApps[file]=DesktopTools.AppName(Path.GetFileNameWithoutExtension(file));
        var matches=DesktopTools.Windows().Where(t=>file.Equals(t.Executable,StringComparison.OrdinalIgnoreCase)).ToList();
        ShowWindows(matches,false);
        if(matches.Count==1)desktopTarget=matches[0];
        else PickerHint.Text=matches.Count==0?"已允许。使用前请先打开软件。":"已允许。请选中需要操作的窗口。";
        UpdateDesktopPanel();
    }
    void RevokeApplication(string file){
        allowedApps.Remove(file);
        if(desktopTarget?.Previous!=null&&!Granted(desktopTarget.Previous))desktopTarget.Previous=null;
        if(!Granted(desktopTarget))desktopTarget=null;
        UpdateDesktopPanel();
    }
    // Resolve by app identity first. Window text never grants access to another process.
    static DesktopTarget MatchTarget(IEnumerable<DesktopTarget> windows,string arg,DesktopTarget current,out string failure){
        failure=null;
        var parts=arg.Split(new[]{'|','｜'},2,StringSplitOptions.TrimEntries);
        string app=parts[0].Trim('"','“','”');
        if(app is "当前" or "当前窗口" or "已选窗口"){
            var same=windows.FirstOrDefault(t=>t.SameInstance(current));
            if(same==null)failure=BindHelp;
            return same;
        }
        if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app[..^4];
        var hits=windows.Where(t=>t.Matches(app)&&(parts.Length<2||t.Title.Contains(parts[1],StringComparison.OrdinalIgnoreCase))).ToArray();
        if(hits.Length==1)return hits[0];
        var preferred=hits.FirstOrDefault(t=>t.SameInstance(current));
        if(preferred!=null)return preferred;
        failure=hits.Length==0?"工作台 · 未找到对应的普通窗口。请打开并还原软件，或在「桌面操作」选择它。":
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
        if(req.Verb=="打开应用"){
            string name=req.Arg switch{"记事本"=>"notepad.exe","计算器"=>"calc.exe","画图"=>"mspaint.exe",_=>""};
            if(name=="")return "可直接打开记事本、计算器或画图。其他软件请先打开再从工作台选择窗口。";
            if(proposed||!Review("现在打开 Windows "+req.Arg+"？","打开应用"))return NotGranted;
            using var process=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,name)){UseShellExecute=false});
            return "已请求打开"+req.Arg+"。用「/选择软件 "+req.Arg+"」选定目标。";
        }
        if(req.Verb=="选择软件"){
            var old=desktopTarget;desktopTarget=null;
            if(old!=null)old.Previous=null;
            var chosen=MatchTarget(preview?testTargets:DesktopTools.Windows(),req.Arg,old,out string problem);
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
