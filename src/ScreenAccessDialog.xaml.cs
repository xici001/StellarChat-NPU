using System.Windows;
using System.Windows.Input;
namespace Aemeath;
internal enum ScreenDecision { Cancel, Once, Session, Off }

internal partial class ScreenAccessDialog:Window {
    internal ScreenDecision Decision{get;private set;}
    internal ScreenAccessDialog(ChatWindow host,Window owner,string name,DisplayScope scope,bool forCall){
        InitializeComponent();
        Resources.MergedDictionaries.Add(host.Resources);Owner=owner;
        DisplayName.Text=scope.Label;
        Question.Text=forCall?$"{name}想看一下屏幕来回答这条消息。":$"允许{name}在聊天时按需查看当前屏幕？";
        AllowOnce.Visibility=forCall?Visibility.Visible:Visibility.Collapsed;
        ContentRendered+=(_,_)=>Cancel.Focus();
        Closed+=(_,_)=>Resources.MergedDictionaries.Clear();
    }
    void MoveDialog(object sender,MouseButtonEventArgs e){
        if(e.ButtonState==MouseButtonState.Pressed)try{DragMove();}catch(InvalidOperationException){}
    }
    void Choose(ScreenDecision decision){Decision=decision;DialogResult=decision is ScreenDecision.Once or ScreenDecision.Session;}
    void SessionClick(object s,RoutedEventArgs e)=>Choose(ScreenDecision.Session);
    void OnceClick(object s,RoutedEventArgs e)=>Choose(ScreenDecision.Once);
    void DisableClick(object s,RoutedEventArgs e)=>Choose(ScreenDecision.Off);
    void Deny(object s,RoutedEventArgs e)=>Choose(ScreenDecision.Cancel);
}
