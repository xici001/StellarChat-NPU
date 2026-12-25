using System.Windows;
using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    internal bool IsChatBusy=>busy;
    internal void SendFromOrb(){
        if(Confirming||InManager||selecting||exiting||Overlay.IsVisible)return;
        SendClick(null,null);
    }
    internal void ReadOrb(){if(unread){unread=false;SetStatus();}}
    internal void ClearOrbImage()=>DetachClick(null,null);
    internal void HideOrb()=>ToTray();
    internal void RememberOrb(){
        if(orb==null||preview)return;
        opt.OrbX=orb.AvatarX;opt.OrbY=orb.AvatarY;SaveStyle();
    }
    internal void SwitchGlass(){
        GlassLevel.Value=GlassLevel.Value==100?Math.Clamp(opt.LastGlass,0,99):100;
    }
    void CloseOrb(){
        if(orb==null)return;
        RememberOrb();var old=orb;orb=null;old.DismissOrb();
    }
    void ToOrb(){
        if(exiting||selecting||Confirming||requestingDisplay)return;
        if(orb!=null){orb.SetExpanded(true,true);return;}
        if(InManager)LeaveManager();
        if(Overlay.Visibility==Visibility.Visible)Dismiss(null,null);
        SavePos();orb=new OrbWindow(this,opt,head,preview);
        var menu=new ContextMenu();
        void Item(string title,Action action){var m=new MenuItem{Header=title};m.Click+=(_,_)=>action();menu.Items.Add(m);}
        Item("收起 / 展开对话框",()=>orb?.SetExpanded(!orb.Expanded,true));
        Item("打开完整聊天",RestoreWindow);
        Item("切换模式与工作台",OpenWork);
        Item("切换语音回复",()=>VoiceClick(null,null));
        Item("切换玻璃 / 全透明",SwitchGlass);
        Item("分享画面…",()=>_=SelectPicture(false));
        Item("按需看屏 · 授权或关闭",ToggleScreenAccess);
        Item("停止定时看屏陪伴",StopWatch);
        Item("收进托盘",ToTray);Item("退出并释放模型",ExitApp);
        orb.Ball.ContextMenu=menu;
        foreach(var row in History.Children.OfType<Grid>().TakeLast(12)){
            if(row.Tag is ValueTuple<bool,TextBlock> data)orb.AppendLine(data.Item1,data.Item2);
        }
        if(NoticePanel.Visibility==Visibility.Visible)orb.NoticeLine(Notice.Text);
        orb.SetPhoto(Thumb.Source);SetStatus();
        orb.Show();Hide();orb.Tail(true);
    }
}
