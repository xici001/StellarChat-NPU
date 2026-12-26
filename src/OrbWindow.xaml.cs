using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Threading;
namespace Aemeath;

internal partial class OrbWindow:Window {
    const double SizeBall=62, PanelWidth=284, PanelHeight=170;
    readonly ChatWindow host;
    readonly Options opt;
    readonly bool preview;
    bool shifted,moving,closing;
    Point grip;
    TextBlock alert;
    bool pinnedEnd=true,scrollQueued;
    internal bool Expanded=>Chat.Visibility==Visibility.Visible;
    internal double AvatarX=>Left+(shifted?PanelWidth:0);
    internal double AvatarY=>Top;
    internal OrbWindow(ChatWindow owner,Options options,ImageSource head,bool test){
        host=owner;opt=options;preview=test;
        InitializeComponent();
        Resources.MergedDictionaries.Add(owner.Resources);
        Icon=owner.Icon;
        Portrait.ImageSource=head;Who.Text=owner.TitleName.Text;
        Draft.SetBinding(TextBox.TextProperty,new Binding("Text"){
            Source=owner.Input,Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged
        });
        Prompt.Visibility=Draft.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        ApplyLook();
        var area=SystemParameters.WorkArea;
        Place(opt.OrbX==double.MinValue?area.Right-SizeBall-22:opt.OrbX,
              opt.OrbY==double.MinValue?area.Top+area.Height*.45:opt.OrbY,true);
        Ball.MouseLeftButtonDown+=(_,e)=>{
            moving=false;grip=e.GetPosition(Ball);Ball.CaptureMouse();e.Handled=true;
        };
        Ball.MouseMove+=(_,e)=>{
            if(Ball.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed&&!moving&&(e.GetPosition(Ball)-grip).Length>4){
                moving=true;Ball.ReleaseMouseCapture();DragFromHandle();
            }
        };
        Ball.MouseLeftButtonUp+=(_,e)=>{
            if(!Ball.IsMouseCaptured)return;
            Ball.ReleaseMouseCapture();e.Handled=true;if(!moving)SetExpanded(!Expanded,true);
        };
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&host.CancelMicrophone()){e.Handled=true;return;}
            if(e.Key==Key.Escape||(e.Key==Key.M&&Keyboard.Modifiers==ModifierKeys.Control)){
                e.Handled=true;SetExpanded(!Expanded,true);
            }else if(e.Key==Key.T&&Keyboard.Modifiers==ModifierKeys.Control){
                e.Handled=true;host.SwitchGlass();
            }
        };
        Activated+=(_,_)=>{if(Expanded)host.ReadOrb();};
        Loaded+=(_,_)=>Tail(true);
        Closing+=(_,e)=>{if(!closing){e.Cancel=true;Dispatcher.BeginInvoke(host.HideOrb);}};
        Closed+=(_,_)=>{
            BindingOperations.ClearBinding(Draft,TextBox.TextProperty);
            Stream.Children.Clear();Resources.MergedDictionaries.Clear();
        };
    }
    internal void ApplyLook(){
        bool clear=opt.GlassTransparency==100;
        Tint.Opacity=1-opt.GlassTransparency/100.0;
        Resources["OrbSub"]=host.FindResource(clear?"Ink":"Muted");
        Resources["OrbEdge"]=new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            clear?(byte)144:(byte)72,opt.LightTheme?(byte)97:(byte)233,opt.LightTheme?(byte)74:(byte)224,opt.LightTheme?(byte)106:(byte)255));
        Resources["OrbEntry"]=host.FindResource(clear?"ChatTool":"TextField");
        Resources["OrbAction"]=host.FindResource("SendFill");
    }
    void Place(double x,double y,bool open){
        Rect wa=SystemParameters.WorkArea;
        x=Math.Clamp(x,wa.Left,Math.Max(wa.Left,wa.Right-SizeBall));
        Width=SizeBall+(open?PanelWidth:0);Height=open?PanelHeight:SizeBall;
        shifted=open&&x-wa.Left>=PanelWidth;
        Grid.SetColumn(Ball,shifted?1:0);Grid.SetColumn(Chat,shifted?0:1);
        Chat.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        Left=preview?-16000:Math.Clamp(x-(shifted?PanelWidth:0),wa.Left,Math.Max(wa.Left,wa.Right-Width));
        Top=preview?-16000:Math.Clamp(y,wa.Top,Math.Max(wa.Top,wa.Bottom-Height));
    }
    internal void SetExpanded(bool open,bool focus=false){
        if(!open){host.CancelMicrophone();host.FoldReading();}
        Place(AvatarX,AvatarY,open);
        if(open){
            Tail(true);
            if(focus){Activate();FocusEditor();host.ReadOrb();}
        }
    }
    void DragFromHandle(){
        try{DragMove();}catch(InvalidOperationException){}
        Place(AvatarX,AvatarY,Expanded);
        host.RememberOrb();
    }
    void DragPanel(object sender, MouseButtonEventArgs e){
        if(e.ChangedButton==MouseButton.Left&&e.ButtonState==MouseButtonState.Pressed)DragFromHandle();
    }
    internal void DismissOrb(){closing=true;Close();}
    internal void FocusEditor(){if(IsVisible&&Expanded)Draft.Focus();}
    void DraftChanged(object sender,TextChangedEventArgs e){
        if(Prompt!=null)Prompt.Visibility=Draft.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
    }
    void DraftKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){
            e.Handled=true;if(!e.IsRepeat&&!host.IsChatBusy)SubmitClick(null,null);
        }
    }
    void SubmitClick(object sender,RoutedEventArgs e){
        Draft.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        host.SendFromOrb();FocusEditor();
    }
    void FoldClick(object sender,RoutedEventArgs e)=>SetExpanded(false);
    void OpenClick(object sender,RoutedEventArgs e)=>host.RestoreWindow();
    void VoiceClick(object sender,RoutedEventArgs e)=>host.VoiceClick(sender,e);
    void MicrophoneClick(object sender,RoutedEventArgs e)=>host.MicrophoneClick(sender,e);
    void LookClick(object sender,RoutedEventArgs e)=>host.ToggleScreenAccess();
    void ThinkChanged(object sender,RoutedEventArgs e)=>host.ThinkChanged(sender,e);
    internal void RenderScreenStatus(bool allowed,bool reading,string hint){
        LookButton.ToolTip=hint;
        LookButton.Foreground=(Brush)host.FindResource(allowed||reading?"Accent":"Ink");
        ToolDot.Visibility=allowed||reading?Visibility.Visible:Visibility.Collapsed;
        ToolDot.Fill=reading?Brushes.HotPink:Brushes.MediumTurquoise;
        if(reading){ShortState.Text="看屏中";Badge.Fill=Brushes.HotPink;}
    }
    void Detach(object sender,RoutedEventArgs e)=>host.ClearOrbImage();
    internal void SetPhoto(ImageSource image){
        Photo.Source=image;ClipBox.Visibility=image==null?Visibility.Collapsed:Visibility.Visible;
        Tail(true);
    }
    internal void SetMode(bool busy,bool online,bool unread,bool watching,bool started){
        Submit.Content=busy?"停止":"发送";
        ShortState.Text=watching?"看屏中":busy?"回复中…":online?"在线":started?"连接中":"准备中";
        StateDot.Fill=host.Dot.Fill;
        Badge.Fill=unread?Brushes.HotPink:StateDot.Fill;
    }
    internal void ClearTranscript(){
        Stream.Children.Clear();alert=null;
    }
    internal void AppendLine(bool mine,TextBlock source){
        while(Stream.Children.Count>=12)Stream.Children.RemoveAt(0);
        var line=new TextBlock{FontSize=13,LineHeight=20,TextWrapping=TextWrapping.Wrap,
            HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,
            TextAlignment=mine?TextAlignment.Right:TextAlignment.Left};
        line.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=source,Mode=BindingMode.OneWay});
        line.SetResourceReference(TextBlock.ForegroundProperty,mine?"Accent":"Ink");
        line.SetResourceReference(EffectProperty,"TextHalo");
        var face=new System.Windows.Shapes.Ellipse{Width=22,Height=22,VerticalAlignment=VerticalAlignment.Top,
            HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,Fill=new ImageBrush(host.Face(mine)){Stretch=Stretch.UniformToFill}};
        RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
        var message=new StackPanel{Margin=mine?new Thickness(0,0,28,0):new Thickness(28,0,0,0)};
        if(!mine)message.Children.Add(ChatWindow.WorkflowBlock(source));
        message.Children.Add(line);
        if(!mine&&ReportView.Enabled(source)){
            var report=new ReportView(source,line);
            report.SizeChanged+=(_,_)=>Tail(false);
            message.Children.Add(report);
        }
        var row=new Grid();row.Children.Add(face);row.Children.Add(message);
        var box=new Border{Child=row,Tag=line,Padding=new Thickness(1,1,1,3),Margin=mine?new Thickness(14,0,0,1):new Thickness(0,0,4,1)};
        box.SetResourceReference(EffectProperty,"TextHalo");
        line.SizeChanged+=(_,_)=>Tail(false);
        Stream.Children.Add(box);Tail(true);
    }
    internal void NoticeLine(string text){
        if(alert!=null){Stream.Children.Remove(alert);alert=null;}
        if(string.IsNullOrWhiteSpace(text))return;
        alert=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=12,LineHeight=19};
        alert.SetResourceReference(TextBlock.ForegroundProperty,"Danger");
        alert.SetResourceReference(EffectProperty,"TextHalo");
        Stream.Children.Add(alert);Tail(true);
    }
    internal void Tail(bool force){
        if(force)pinnedEnd=true;
        else if(Outputs.ScrollableHeight-Outputs.VerticalOffset>38)pinnedEnd=false;
        else pinnedEnd=true;
        if(scrollQueued||!Expanded)return;
        scrollQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
            scrollQueued=false;
            if(pinnedEnd&&Expanded&&!closing)Outputs.ScrollToEnd();
        });
    }
}
