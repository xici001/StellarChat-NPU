using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
namespace Aemeath;

internal partial class ChatWindow {
    bool skinReady;
    bool? clearMode;
    readonly Dictionary<string,Brush> surface=new();
    readonly DispatcherTimer saveSkin=new(){Interval=TimeSpan.FromMilliseconds(420)};
    void SetupGlass(){
        opt.GlassTransparency=Math.Clamp(opt.GlassTransparency,0,100);
        GlassLevel.Value=opt.GlassTransparency;
        saveSkin.Tick+=(_,_)=>{saveSkin.Stop();SaveStyle();};
        skinReady=true;ApplyTheme();
    }
    void SaveStyle(){
        try{opt.Save();}catch(Exception e){ShowNotice("窗口样式未能保存。"+e.Message);}
    }
    void SaveThemeSoon(){saveSkin.Stop();saveSkin.Start();}
    void GlassLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e){
        if(!skinReady)return;
        opt.GlassTransparency=(int)Math.Round(e.NewValue);
        if(opt.GlassTransparency<100)opt.LastGlass=opt.GlassTransparency;
        UpdateGlass();SaveThemeSoon();
    }
    void UpdateGlass(){
        // Only the tint layer is translucent. Text, portrait, icons and controls remain sharp.
        Backdrop.Opacity=1-opt.GlassTransparency/100.0;
        GlassReadout.Text=opt.GlassTransparency+"%";
        GlassButton.ToolTip="背景透明度 "+GlassReadout.Text+" · Ctrl + T 切换全透明";
        bool clear=opt.GlassTransparency==100;
        if(clearMode==clear){orb?.ApplyLook();return;}
        bool follow=Scroll.ScrollableHeight-Scroll.VerticalOffset<65;
        clearMode=clear;
        HeroArt.Visibility=clear?Visibility.Collapsed:Visibility.Visible;
        WorkButton.Visibility=HeroArt.Visibility;
        SlimTitle.Visibility=clear?Visibility.Visible:Visibility.Collapsed;
        HeroRow.Height=new GridLength(clear?60:158);
        WindowEdge.BorderThickness=new Thickness(clear?5:1);
        // 1/255 alpha is a hit surface for layered HWNDs. It keeps invisible input and resize handles usable.
        var hit=Color("#01000000");hit.Freeze();
        foreach(var entry in surface)Resources[entry.Key]=clear?hit:entry.Value;
        if(clear){
            var halo=new DropShadowEffect{Color=opt.LightTheme?Colors.White:Colors.Black,ShadowDepth=0,BlurRadius=2.5,Opacity=1};
            halo.Freeze();Resources["TextHalo"]=halo;
            Resources["Hint"]=Resources["Clock"]=Resources["OwnInk"]=Resources["Ink"];
            Resources["SelectedPin"]=Color(opt.LightTheme?"#60F25E95":"#89A04066");
            Resources["ComposerEdge"]=Brushes.Transparent;
        }else Resources.Remove("TextHalo");
        orb?.ApplyLook();
        if(follow)ToBottom();
    }
    void ToggleGlass(object sender,RoutedEventArgs e){
        bool open=GlassBar.Visibility!=Visibility.Visible;
        bool follow=Scroll.ScrollableHeight-Scroll.VerticalOffset<60;
        GlassBar.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        GlassButton.SetResourceReference(Button.BackgroundProperty,open?"Highlight":"ChatTool");
        if(open)GlassLevel.Focus();else Input.Focus();
        if(follow)ToBottom();
    }
    void FullGlass(object sender,RoutedEventArgs e){GlassLevel.Value=100;}
    void ThemeClick(object sender,RoutedEventArgs e){
        opt.LightTheme=!opt.LightTheme;
        ApplyTheme();SaveThemeSoon();
    }
    void ResetGlass(object sender,RoutedEventArgs e){
        opt.LightTheme=false;GlassLevel.Value=44;ApplyTheme();SaveThemeSoon();
    }
    void FitGlass(object sender,SizeChangedEventArgs e){
        var icons=e.NewSize.Width<422?Visibility.Collapsed:Visibility.Visible;
        EyeIcon.Visibility=MemoryIcon.Visibility=SendIcon.Visibility=icons;
        bool compact=e.NewSize.Width<464;
        OrbCaption.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        OrbButton.Width=compact?30:72;
        double available=e.NewSize.Width-(compact?254:296);
        SlimName.MaxWidth=Math.Clamp(available-85,30,112);
        SlimState.MaxWidth=Math.Max(80,available-12);
        double radius=WindowState==WindowState.Maximized?0:17;
        var host=(FrameworkElement)sender;
        host.Clip=new RectangleGeometry(new Rect(e.NewSize),radius,radius);
        if(WindowEdge!=null)WindowEdge.CornerRadius=new CornerRadius(radius);
    }
    Brush Skin(string key)=>(Brush)FindResource(key);
    void ApplyTheme(){
        bool light=opt.LightTheme;
        void Ink(string key,string midnight,string day){
            var brush=Color(light?day:midnight);brush.Freeze();Resources[key]=brush;
        }
        void Wash(string key,string[] midnight,string[] day,Point end){
            var gradient=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=end};
            var stops=light?day:midnight;
            for(int i=0;i<stops.Length;i++)gradient.GradientStops.Add(
                new GradientStop(((SolidColorBrush)Color(stops[i])).Color,i/(double)(stops.Length-1)));
            gradient.Freeze();Resources[key]=gradient;
        }
        Ink("Ink","#FFF9FF","#342C43");
        Ink("Muted","#D2D4E7","#736881");
        Ink("Caption","#FDD2E7","#984E72");
        Ink("Sub","#F1DCEC","#7B5674");
        Ink("Accent","#FFB2D5","#9D3E71");
        Ink("Danger","#FFA9BB","#A52D50");
        Ink("Pill","#8F101829","#D4FFFFFF");
        Ink("Label","#EDF2FF","#57435F");
        Ink("GlyphFill","#A0191C33","#E0FFFFFF");
        Ink("Edge","#3AEEEFFF","#7DFFFFFF");
        Ink("SubEdge","#29DFE8FF","#44AD799A");
        Ink("Tool","#26D5DCFF","#C7F3ECF6");
        Ink("ChatTool","#26D5DCFF","#C7F3ECF6");
        Ink("OwnInk","#FFFFFFFF","#FFFFFFFF");
        Ink("Hover","#4AB8C1EA","#F7DDED");
        Ink("Highlight","#73562E5B","#FFE1EC");
        Ink("TextField","#89101529","#E6F5F2F9");
        Ink("Paper","#F91B2135","#FBFFFFFF");
        Ink("BackdropDim","#79050713","#66504060");
        Ink("Thumb","#739CA4C6","#85B39BAF");
        Ink("Note","#822A314C","#FAF6FA");
        Ink("Bubble","#90131B32","#D8FFFFFF");
        Ink("BubbleLine","#40DEE4FF","#A2F8DFFF");
        Ink("BubbleMeLine","#70FFCCE6","#5495507C");
        Ink("Hint","#C9CBE1","#837591");
        Ink("Clock","#E4E2F1","#83718B");
        Ink("ClockBacking","#90141A2D","#AFFFFFFF");
        Ink("SelectedPin","#CC884665","#FFC6DE");
        Ink("Track","#393E4866","#50B59CBA");
        Ink("Orbital","#66FAE6FF","#DDFFFFFF");
        Ink("Halo","#16F0E7FF","#55FFFFFF");
        Ink("NotifyBack","#E8542B42","#FFE9DB");
        Ink("NotifyInk","#FFE9E0","#924631");
        Wash("Base",new[]{"#111427","#091022","#101228"},new[]{"#FFF5F8","#F9F6FC","#F0F1FC"},new Point(.85,1));
        Wash("Banner",new[]{"#78342246","#583F345B","#66385275"},new[]{"#A0FDE6EB","#90FAE2F5","#90CDDFF9"},new Point(1,.42));
        Wash("Fade",new[]{"#90211632","#50221638","#00161831"},new[]{"#C9FDE9F2","#7DFDE9F2","#00FDE9F2"},new Point(1,0));
        Wash("Composer",new[]{"#BF181E35","#AC10172B"},new[]{"#EFFFFFFF","#E5FFFFFF"},new Point(.95,1));
        Wash("BubbleMe",new[]{"#BF914971","#C271416D"},new[]{"#EEA44D79","#EF8D497B"},new Point(.95,1));
        Wash("Rim",new[]{"#9CFFE5F6","#53B2C4E4","#82EFD4FF"},new[]{"#FFFFF7FB","#AAE9D7E7","#EAFFFFFF"},new Point(.72,1));
        Ink("ComposerEdge","#3AEEEFFF","#7DFFFFFF");
        Wash("SendFill",new[]{"#D15C87","#A24E88"},new[]{"#D15C87","#A24E88"},new Point(1,1));
        surface.Clear();
        foreach(string key in new[]{"Rim","Composer","ComposerEdge","Bubble","BubbleLine","BubbleMe","BubbleMeLine","ClockBacking","GlyphFill","Hint","Clock","SelectedPin","SendFill","ChatTool","OwnInk"}){
            surface[key]=(Brush)Resources[key];
        }
        clearMode=null;
        ThemeButton.Content=light?"切换深色":"切换浅色";
        if(card!=null)SetStatus();
        SetTop();UpdateGlass();
    }
}
