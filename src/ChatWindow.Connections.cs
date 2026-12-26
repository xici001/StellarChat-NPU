using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    AgentLink editingLink;
    void RefreshLinkSummary(){
        opt.External??=new();
        opt.External.Profiles??=new();
        var active=opt.External.Active;
        LinkOff.Visibility=active==null?Visibility.Collapsed:Visibility.Visible;
        LinkSummary.Text=active==null?"未启用。可以接入自己的服务或本机 Agent，把任务交给它执行。":
            opt.External.Mode==HandoffMode.Auto?
                $"自动识别 · {active.Name}\n普通消息由小星陪伴回复。输入 /聊天 只聊天，/agent 指定任务。":
                $"手动转交 · {active.Name}\n输入 /agent 加任务内容，其余消息沿用当前模式。";
    }
    void CloseLinkEditor(){
        LinkKey.Clear();LinkEditor.Visibility=Visibility.Collapsed;LinkEdit.Content="配置";
        editingLink=null;
    }
    void ToggleLinkEditor(object sender,RoutedEventArgs args){
        if(LinkEditor.IsVisible){CloseLinkEditor();return;}
        LinkEditor.Visibility=Visibility.Visible;LinkEdit.Content="收起";
        LinkType.ItemsSource=new[]{"Chat Completions · Agent 服务","HTTP JSON · 自定义任务接口","本机程序 · 标准输入输出","ACP v1 · 标准输入输出"};
        LinkMode.ItemsSource=new[]{"关闭转交","仅手动 · /agent","自动识别聊天和任务"};
        LinkPicker.ItemsSource=opt.External.Profiles.Select(p=>p.Name).Append("＋ 新建连接").ToArray();
        int selected=opt.External.Profiles.FindIndex(p=>p.Id==opt.External.Selected);
        LinkPicker.SelectedIndex=selected<0?opt.External.Profiles.Count:selected;
        PickLink(null,null);
    }
    void PickLink(object sender,SelectionChangedEventArgs args){
        if(LinkPicker.SelectedIndex<0)return;
        editingLink=opt.External.Profiles.ElementAtOrDefault(LinkPicker.SelectedIndex);
        var item=editingLink??new AgentLink();
        LinkName.Text=item.Name;LinkAddress.Text=item.Api.Address;LinkModel.Text=item.Api.Model;
        LinkKey.Clear();LinkClearKey.IsChecked=false;
        LinkKeyHint.Text=item.Api.HasKey?"API Key 已加密保存，留空沿用":"API Key（可选，独立加密保存）";
        LinkClearKey.Visibility=item.Api.HasKey?Visibility.Visible:Visibility.Collapsed;
        LinkProgram.Text=item.Program;LinkArgs.Text=string.Join(Environment.NewLine,item.Arguments);
        LinkFolder.Text=item.Folder;
        LinkMode.SelectedIndex=item.Id==opt.External.Selected?(int)opt.External.Mode:1;
        LinkRemove.Visibility=editingLink==null?Visibility.Collapsed:Visibility.Visible;
        LinkType.SelectedIndex=(int)item.Kind;ChangeLinkType(null,null);
    }
    void ChangeLinkType(object sender,SelectionChangedEventArgs args){
        var kind=(AgentKind)LinkType.SelectedIndex;
        bool local=kind is AgentKind.Command or AgentKind.Acp;
        LinkNote.Text="";
        LinkLocal.Visibility=local?Visibility.Visible:Visibility.Collapsed;
        LinkHttp.Visibility=local?Visibility.Collapsed:Visibility.Visible;
        LinkChat.Visibility=kind==AgentKind.Chat?Visibility.Visible:Visibility.Collapsed;
        LinkHelp.Text=kind switch{
            AgentKind.Command=>"任务文字通过标准输入发送，读取标准输出。请选择非交互式 Agent，参数不需要加引号。",
            AgentKind.Acp=>"需要支持 ACP v1 的程序。每个任务建立独立会话，客户端请求授权时单独询问。",
            AgentKind.Json=>"POST 到完整地址，发送 task 和 request_id。支持返回纯文本或带 result、output、reply、message、text 的 JSON。",
            _=>"填写兼容 Chat Completions 的 Agent 服务地址（可填到 /v1）。执行能力由服务提供，普通模型接口只能回复文字。"
        };
    }
    void BrowseLinkProgram(object sender,RoutedEventArgs args){
        var pick=new OpenFileDialog{Title="选择可信的 Agent 客户端",Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)LinkProgram.Text=pick.FileName;
    }
    void BrowseLinkFolder(object sender,RoutedEventArgs args){
        var pick=new OpenFolderDialog{Title="选择外部 Agent 工作目录",InitialDirectory=Directory.Exists(LinkFolder.Text)?LinkFolder.Text:Paths.Data};
        if(pick.ShowDialog(this)==true)LinkFolder.Text=pick.FolderName;
    }
    AgentLink ReadLink(){
        var next=new AgentLink{Name=LinkName.Text.Trim(),Kind=(AgentKind)LinkType.SelectedIndex};
        if(editingLink!=null)next.Id=editingLink.Id;
        if(opt.External.Profiles.Any(x=>x.Id!=next.Id&&string.Equals(x.Name,next.Name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("已有同名连接，请换一个名称。");
        if(next.Local){
            next.Program=LinkProgram.Text.Trim().Trim('"');
            next.Arguments=LinkArgs.Text.ReplaceLineEndings("\n").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            next.Folder=ResolveWorkspace(LinkFolder.Text.Trim().Trim('"'));
        }else{
            var api=editingLink?.Api??new ApiOptions();
            next.Api=api.Create(LinkAddress.Text,next.Kind==AgentKind.Chat?LinkModel.Text:"",LinkKey.Password,
                LinkClearKey.IsChecked==true,false,false,false,next.Kind==AgentKind.Json);
        }
        next.Validate();
        return next;
    }
    void CheckLink(object sender,RoutedEventArgs args){
        try{ReadLink();LinkNote.Text="配置格式有效。未连接服务，也未运行程序。保存后用 /agent 发送测试任务。";}
        catch(Exception e){LinkNote.Text=e.Message;}
    }
    void ApplyLinks(AgentLinks next){
        var old=opt.External;opt.External=next;
        try{opt.Save();}catch{opt.External=old;throw;}
        CloseLinkEditor();UpdateWorkMode();SetStatus();Sheet.ScrollToTop();
    }
    void SaveLink(object sender,RoutedEventArgs args){
        if(busy||exiting||LinkMode.SelectedIndex<0)return;
        try{
            var profile=ReadLink();
            var list=opt.External.Profiles.ToList();
            int i=list.FindIndex(p=>p.Id==profile.Id);
            if(i<0)list.Add(profile);else list[i]=profile;
            ApplyLinks(new(){Profiles=list,Selected=profile.Id,Mode=(HandoffMode)LinkMode.SelectedIndex});
        }catch(Exception e){LinkNote.Text=e.Message;}
    }
    void DisableLink(object sender,RoutedEventArgs args){
        if(busy||exiting)return;
        try{ApplyLinks(new(){Profiles=opt.External.Profiles,Selected=opt.External.Selected});}
        catch{ShowNotice("未能保存停用设置。");}
    }
    void DeleteLink(object sender,RoutedEventArgs args){
        if(busy||exiting||editingLink==null||!AskUser("删除连接「"+editingLink.Name+"」和保存的密钥？不会删除聊天记录。","删除外部连接"))return;
        var old=opt.External;bool active=old.Selected==editingLink.Id;
        try{ApplyLinks(new(){Profiles=old.Profiles.Where(p=>p.Id!=editingLink.Id).ToList(),
            Selected=active?"":old.Selected,Mode=active?HandoffMode.Off:old.Mode});}
        catch{LinkNote.Text="未能保存连接设置。";}
    }
}
