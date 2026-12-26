using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
namespace Aemeath;

internal partial class ChatWindow {
    static readonly DependencyProperty StepsProperty=DependencyProperty.RegisterAttached(
        "StepLog",typeof(string),typeof(ChatWindow),new PropertyMetadata(""));
    static string SplitSteps(TextBlock source,string answer){
        if(!answer.StartsWith("已调用  ·  ",StringComparison.Ordinal))return answer;
        int end=answer.IndexOf("\n\n",StringComparison.Ordinal);
        if(end<0)return answer;
        string[] lines=answer["已调用  ·  ".Length..end].Split('\n');
        var steps=lines.Length>1?lines.Skip(1):lines[0].Split(" → ",StringSplitOptions.TrimEntries);
        source.SetValue(StepsProperty,string.Join("\n",steps.Select((s,i)=>$"{i+1:00}    {s}")));
        return answer[(end+2)..].Trim();
    }
    // Both the main window and the orb observe the same transcript. Neither
    // expansion state, progress text nor captions change the saved report.
    internal static StackPanel WorkflowBlock(TextBlock source){
        var block=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,6)};
        var toggle=new Button{Content="›  工作流程",FontSize=13,Padding=new Thickness(2,3,6,3),
            FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Left,Background=Brushes.Transparent,
            ToolTip="展开或收起本次工具调用"};
        toggle.SetResourceReference(Control.ForegroundProperty,"Ink");
        System.Windows.Automation.AutomationProperties.SetName(toggle,"工作流程");
        var steps=new TextBlock{FontSize=12,LineHeight=20,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(9,3,0,5)};
        steps.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
        var details=new Border{Visibility=Visibility.Collapsed,BorderThickness=new Thickness(2,0,0,0),
            Margin=new Thickness(6,2,0,3),Child=steps};
        details.SetResourceReference(Border.BorderBrushProperty,"Accent");
        toggle.Click+=(_,_)=>{
            bool show=details.Visibility!=Visibility.Visible;
            details.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            toggle.Content=show?"⌄  工作流程":"›  工作流程";
        };
        block.Children.Add(toggle);block.Children.Add(details);
        block.DataContextChanged+=(_,e)=>{
            steps.Text=e.NewValue as string??"";
            block.Visibility=steps.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        };
        block.SetBinding(DataContextProperty,new Binding{Source=source,Path=new PropertyPath(StepsProperty),Mode=BindingMode.OneWay});
        return block;
    }
}
