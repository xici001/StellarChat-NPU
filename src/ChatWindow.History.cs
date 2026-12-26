using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Aemeath;
internal partial class ChatWindow {
    const int HistoryPageSize=24;
    readonly HashSet<MessageKey> marked=new();
    readonly Dictionary<MessageKey,CheckBox> pageChecks=new();
    MessageKey[] pendingDelete=Array.Empty<MessageKey>();
    bool pendingClear;
    int pageIndex,pageTotal;
    bool InManager=>Manager.Visibility==Visibility.Visible;
    bool Confirming=>ConfirmGrid.Visibility==Visibility.Visible;

    void ManageHistory(object sender,RoutedEventArgs e){
        if(busy||Confirming)return;
        Sheet.Visibility=Apply.Visibility=Visibility.Collapsed;
        marked.Clear();FilterLogs.Clear();pageIndex=0;
        Manager.Visibility=Visibility.Visible;DialogTitle.Text="清除记忆";
        RemovalInfo.Text="仅删除「"+Paths.Clip(card.Name,14)+"」的对话和对应的自动记忆。人设、偏好和手动新增的独立记忆都会保留。";
        RenderMessagePage();
    }
    void LeaveManager(){
        marked.Clear();pageChecks.Clear();LogRows.Children.Clear();
        Manager.Visibility=Visibility.Collapsed;
        Sheet.Visibility=Visibility.Visible;FilterLogs.Clear();
        bool setup=Settings.Visibility==Visibility.Visible;
        Apply.Visibility=setup?Visibility.Visible:Visibility.Collapsed;
        DialogTitle.Text=setup?"相处设置":"我们的小事";
    }
    void FilterMessages(object sender,TextChangedEventArgs e){
        if(Manager==null||!InManager)return;
        pageIndex=0;marked.Clear();RenderMessagePage();
    }
    void PageBack(object sender,RoutedEventArgs e){
        if(pageIndex>0){pageIndex--;RenderMessagePage();}
    }
    void PageForward(object sender,RoutedEventArgs e){
        if(pageIndex+1<pageTotal){pageIndex++;RenderMessagePage();}
    }
    void RefreshChecks(){
        DeleteSelection.Content=marked.Count==0?"删除所选":$"删除所选（{marked.Count}）";
        DeleteSelection.IsEnabled=marked.Count>0;
        SelectPage.IsEnabled=pageChecks.Count>0;
        SelectPage.Content=pageChecks.Count>0 && pageChecks.Keys.All(marked.Contains)?"取消本页":"全选本页";
    }
    void SelectPageClick(object sender,RoutedEventArgs e){
        bool set=!pageChecks.Keys.All(marked.Contains);
        foreach(var check in pageChecks.Values)check.IsChecked=set;
        RefreshChecks();
    }
    void RenderMessagePage(){
        string filter=FilterLogs.Text.Trim();
        FilterHint.Visibility=FilterLogs.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        int count=db.MessageCount(filter);
        pageTotal=Math.Max(1,(count+HistoryPageSize-1)/HistoryPageSize);
        pageIndex=Math.Clamp(pageIndex,0,pageTotal-1);
        PrevPage.IsEnabled=pageIndex>0;NextPage.IsEnabled=pageIndex+1<pageTotal;
        PageCount.Text=$"{count} 条  ·  {pageIndex+1} / {pageTotal}";
        // Do not expose a global clear operation while the user is looking at filtered results.
        DeleteHistory.Visibility=filter==""?Visibility.Visible:Visibility.Collapsed;
        DeleteHistory.IsEnabled=count>0;
        LogRows.Children.Clear();pageChecks.Clear();
        if(count==0)LogRows.Children.Add(new TextBlock{Text=filter.Length==0?"还没有可删除的对话。":"未找到匹配消息。",Foreground=Skin("Muted"),Margin=new Thickness(6,17,0,0)});
        foreach(var item in db.Messages(filter,pageIndex*HistoryPageSize,HistoryPageSize)){
            var key=item.Key;bool selected=marked.Contains(key);
            var stack=new StackPanel();
            string who=key.Mine?"我":Paths.Clip(card.Name,14);
            stack.Children.Add(new TextBlock{Text=$"{who}   ·   {item.At:yyyy/MM/dd HH:mm}"+(item.Image?"   ·   画面":""),FontSize=11,Foreground=Skin("Muted"),Margin=new Thickness(0,0,0,3),TextWrapping=TextWrapping.Wrap});
            stack.Children.Add(new TextBlock{Text=item.Body,TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=21,Foreground=Skin("Ink")});
            var check=new CheckBox{Content=stack,IsChecked=selected,Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Top,Margin=new Thickness(0),Padding=new Thickness(9,0,0,0)};
            var row=new Border{Child=check,Margin=new Thickness(0,0,0,7),Padding=new Thickness(10,9,11,10),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11)};
            void Changed(object s,RoutedEventArgs args){
                bool on=check.IsChecked==true;
                if(on)marked.Add(key);else marked.Remove(key);
                row.Background=Skin(on?"Highlight":"Note");
                row.BorderBrush=Skin(on?"Accent":"SubEdge");
                RefreshChecks();
            }
            pageChecks[key]=check;check.Checked+=Changed;check.Unchecked+=Changed;Changed(null,null);
            row.MouseLeftButtonUp+=(_,ev)=>{if(!ev.Handled){check.IsChecked=check.IsChecked!=true;ev.Handled=true;}};
            LogRows.Children.Add(row);
        }
        RefreshChecks();ManageScroll.ScrollToHome();
    }
    void ClearAllClick(object sender,RoutedEventArgs e){
        if(InManager && FilterLogs.Text.Trim().Length==0)AskToDelete(Array.Empty<MessageKey>(),true);
    }
    void DeleteSelectedClick(object sender,RoutedEventArgs e)=>AskToDelete(marked.ToArray(),false);
    void AskToDelete(MessageKey[] keys,bool everything){
        if(busy||Confirming||selecting)return;
        int count=everything?db.MessageCount():keys.Length;if(count<1)return;
        pendingDelete=keys;pendingClear=everything;
        ConfirmTitle.Text=everything?$"清空全部 {count} 条消息？":$"删除选中的 {count} 条消息？";
        ConfirmBody.Text="仅影响「"+Paths.Clip(card.Name,14)+"」的"+(everything?"全部对话":"所选消息")+"和对应的自动记忆。人设、相处偏好、手动新增的独立记忆与已有备份均保留。删除后无法撤销。";
        Main.IsEnabled=Overlay.IsEnabled=false;
        ConfirmGrid.Visibility=Visibility.Visible;KeepMessages.Focus();
    }
    void CancelDeletion(object sender,RoutedEventArgs e){
        pendingDelete=Array.Empty<MessageKey>();pendingClear=false;
        ConfirmGrid.Visibility=Visibility.Collapsed;Overlay.IsEnabled=true;Main.IsEnabled=Overlay.Visibility!=Visibility.Visible;
        if(Overlay.IsVisible)FilterLogs.Focus();else Input.Focus();
    }
    void PerformDeletion(object sender,RoutedEventArgs e){
        if(!Confirming||busy)return;
        var keys=pendingDelete;bool clear=pendingClear;
        int count=clear?db.MessageCount():keys.Length;
        CancelDeletion(null,null);
        if(count==0)return;
        try{
            if(clear)db.ClearConversation();else db.RemoveMessages(keys);
            pausedReads=default;
            last=DateTime.Now;lastTurnUsedTool=false;marked.Clear();Reload();
            if(InManager){
                RenderMessagePage();ListNotes();
                if(editing!=0)CancelEditClick(null,null);
            }
            if(clear){LeaveManager();Dismiss(null,null);}
            if(!InManager)ShowNotice($"已删除 {count} 条消息，人设和独立记忆已保留。");
            else RemovalInfo.Text=$"已删除 {count} 条消息及对应的自动记忆。人设、相处偏好与独立记忆已保留。";
        }catch(Exception ex){MessageBox.Show(this,"未能完成删除，请检查本地数据库。\n"+ex.Message,"清除记忆");}
    }
}
