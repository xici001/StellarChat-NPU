using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MdTable=Markdig.Extensions.Tables.Table;
using MdRow=Markdig.Extensions.Tables.TableRow;
using MdCell=Markdig.Extensions.Tables.TableCell;
using MdList=Markdig.Syntax.ListBlock;
using MdBlock=Markdig.Syntax.Block;
namespace Aemeath;

// The original text remains the source of truth for copy, history and speech.
// Use WPF elements only: never navigate, execute markup or fetch embedded images.
internal sealed class ReportView:Decorator {
    static readonly MarkdownPipeline Pipeline=new MarkdownPipelineBuilder()
        .DisableHtml().UsePipeTables().UseEmphasisExtras().UsePreciseSourceLocation().Build();
    static readonly DependencyProperty ReportProperty=DependencyProperty.RegisterAttached(
        "Report",typeof(string),typeof(ReportView),new PropertyMetadata(null));
    internal static void SetReport(TextBlock target,string value)=>target.SetValue(ReportProperty,value);
    internal static bool Enabled(TextBlock target)=>target.GetValue(ReportProperty)!=null;

    readonly TextBlock source,plain;
    readonly List<Action<int>> reveal=new();
    readonly double size;
    string parsed;
    int elements;
    internal ReportView(TextBlock source,TextBlock plain){
        this.source=source;this.plain=plain;size=plain.FontSize;
        DataContextChanged+=(_,e)=>Display(e.NewValue as string??"");
        SetBinding(DataContextProperty,new Binding("Text"){Source=source,Mode=BindingMode.OneWay});
    }
    void Display(string part){
        var full=(string)source.GetValue(ReportProperty);
        // During narration, parse the entire document once, but only expose the
        // characters reached by the playback clock. Never show dangling markers.
        string text=full.Length>0&&full.StartsWith(part,StringComparison.Ordinal)?full:part;
        if(text!=parsed||(part.Length<text.Length&&Child!=null&&reveal.Count==0)){
            parsed=text;reveal.Clear();elements=0;Child=null;
            if(text.Length is >0 and <=120000 && !text.StartsWith("已调用  ·  ")&&
                Regex.IsMatch(text,@"(?m)^\s{0,3}(?:#{1,6}\s|[-+*>]\s|[-_*]{3}|~~~|\d+[.)]\s)|[*|\x60]|__|~~|\]\(")){
                try{
                    var doc=Markdown.Parse(text,Pipeline);
                    var body=Blocks(doc);
                    if(body.Children.Count>0)Child=body;
                }catch(Exception ex) when(ex is not OutOfMemoryException){
                    // A malformed or excessively complex response is still readable.
                    reveal.Clear();
                }
            }
            plain.Visibility=Child==null?Visibility.Visible:Visibility.Collapsed;
            Visibility=Child==null?Visibility.Collapsed:Visibility.Visible;
        }
        foreach(var update in reveal)update(part.Length);
        if(part.Length==text.Length)reveal.Clear();
    }
    void Count(){if(++elements>3600)throw new InvalidOperationException("Report too complex");}
    void At(FrameworkElement block,int start){
        reveal.Add(n=>block.Visibility=n>start?Visibility.Visible:Visibility.Collapsed);
    }
    TextBlock Label(double scale=1){
        Count();
        var t=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=size*scale,LineHeight=Math.Ceiling(size*scale*1.57)};
        t.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
        return t;
    }
    StackPanel Blocks(ContainerBlock container,bool compact=false){
        var panel=new StackPanel();
        foreach(var block in container){
            if(block is LinkReferenceDefinitionGroup)continue;
            var item=BlockView(block);
            if(item==null)continue;
            if(panel.Children.Count!=0)item.Margin=new Thickness(0,compact?3:block is HeadingBlock?13:8,0,0);
            At(item,block.Span.Start);
            panel.Children.Add(item);
        }
        return panel;
    }
    FrameworkElement BlockView(MdBlock block){
        Count();
        switch(block){
            case MdTable table:return TableView(table);
            case MdList list:{
                var rows=new StackPanel();
                if(!int.TryParse(list.OrderedStart,out int number))number=1;
                foreach(var entry in list.OfType<ListItemBlock>()){
                    var row=new DockPanel{Margin=new Thickness(0,1,0,2)};
                    var bullet=Label();
                    bullet.Text=list.IsOrdered?(number++)+".":"•";
                    bullet.MinWidth=19;bullet.Margin=new Thickness(1,0,4,0);
                    bullet.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
                    row.Children.Add(bullet);row.Children.Add(Blocks(entry,true));
                    At(row,entry.Span.Start);rows.Children.Add(row);
                }
                return rows;
            }
            case QuoteBlock quote:{
                var line=new Border{BorderThickness=new Thickness(3,0,0,0),Padding=new Thickness(10,2,0,2),Child=Blocks(quote)};
                line.SetResourceReference(Border.BorderBrushProperty,"Accent");return line;
            }
            case ThematicBreakBlock:{
                var rule=new Border{Height=1};
                rule.SetResourceReference(Border.BackgroundProperty,"SubEdge");return rule;
            }
            case CodeBlock code:{
                var area=Label(.92);
                area.Text=code.Lines.ToString();area.FontFamily=new FontFamily("Cascadia Mono,Consolas,Microsoft YaHei UI");
                var box=new Border{Child=area,CornerRadius=new CornerRadius(6),Padding=new Thickness(10,7,10,7)};
                box.SetResourceReference(Border.BackgroundProperty,"TextField");return box;
            }
            case LeafBlock leaf when leaf.Inline!=null:{
                int level=(leaf as HeadingBlock)?.Level??0;
                var t=Label(level switch{0=>1,1=>1.35,2=>1.19,_=>1.07});
                if(level>0)t.FontWeight=FontWeights.Bold;
                AddSpans(t.Inlines,leaf.Inline);
                return t;
            }
            case ContainerBlock group:return Blocks(group);
            default:return null;
        }
    }
    void AddSpans(InlineCollection dest,ContainerInline parent){
        foreach(var part in parent){
            Count();
            if(part is ContainerInline group){
                var span=new Span();
                if(group is EmphasisInline e){
                    if(e.DelimiterChar=='~')span.TextDecorations=TextDecorations.Strikethrough;
                    else{
                        if(e.DelimiterCount>=2)span.FontWeight=FontWeights.Bold;
                        if(e.DelimiterCount%2!=0)span.FontStyle=FontStyles.Italic;
                    }
                }else if(group is LinkInline link){
                    span.SetResourceReference(TextElement.ForegroundProperty,"Accent");
                    span.ToolTip=link.Url;
                }
                AddSpans(span.Inlines,group);dest.Add(span);continue;
            }
            string value=part switch{
                LiteralInline literal=>literal.Content.ToString(),
                CodeInline code=>code.Content,
                LineBreakInline=>"\n",
                AutolinkInline link=>link.Url,
                HtmlEntityInline entity=>entity.Transcoded.ToString(),
                _=>part.ToString()
            };
            if(string.IsNullOrEmpty(value))continue;
            var run=new Run();
            if(part is CodeInline){
                run.FontFamily=new FontFamily("Cascadia Mono,Consolas,Microsoft YaHei UI");
                run.SetResourceReference(TextElement.BackgroundProperty,"Tool");
            }
            int start=Math.Max(0,part.Span.Start);
            reveal.Add(n=>{
                int len=Math.Clamp(n-start,0,value.Length);
                if(len>0&&len<value.Length&&char.IsHighSurrogate(value[len-1]))len--;
                if(run.Text.Length!=len)run.Text=value[..len];
            });
            dest.Add(run);
        }
    }
    FrameworkElement TableView(MdTable table){
        var rows=table.OfType<MdRow>().ToList();
        int columns=rows.Max(r=>r.Count);
        if(columns<1||columns>32||rows.Count*columns>650)throw new InvalidOperationException("Large table");
        var grid=new Grid();
        var weights=Enumerable.Repeat(5,columns).ToArray();
        foreach(var row in rows){
            for(int column=0;column<row.Count;column++){
                var cell=(MdCell)row[column];
                int length=cell.Descendants<LiteralInline>().Sum(l=>l.Content.ToString().Sum(ch=>ch>255?2:1));
                weights[column]=Math.Max(weights[column],Math.Min(20,length));
            }
        }
        bool wide=columns>4;
        for(int i=0;i<columns;i++)grid.ColumnDefinitions.Add(new ColumnDefinition{
            Width=wide?new GridLength(65+weights[i]*4):new GridLength(weights[i],GridUnitType.Star)});
        for(int r=0;r<rows.Count;r++){
            var row=rows[r];
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            for(int c=0;c<row.Count;c++){
                var cell=(MdCell)row[c];
                var content=Blocks(cell,true);
                foreach(var paragraph in content.Children.OfType<TextBlock>()){
                    paragraph.FontSize=size*.93;paragraph.LineHeight=Math.Round(size*1.46);
                }
                var frame=new Border{Child=content,Padding=new Thickness(size<14?3:5,5,size<14?3:5,5),
                    BorderThickness=new Thickness(c==0?1:0,r==0?1:0,1,1)};
                frame.SetResourceReference(Border.BorderBrushProperty,"SubEdge");
                if(row.IsHeader){
                    frame.SetResourceReference(Border.BackgroundProperty,"Tool");
                    TextElement.SetFontWeight(frame,FontWeights.Bold);
                }
                Grid.SetRow(frame,r);Grid.SetColumn(frame,c);grid.Children.Add(frame);
                At(frame,row.Span.Start);
            }
        }
        if(!wide)return grid;
        return new ScrollViewer{Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
}
