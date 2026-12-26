using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
namespace Aemeath;

internal partial class ChatWindow {
    async Task VerifyFormat(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root||!speech.TestingSilent)throw new InvalidOperationException();
        async Task Layout(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        const string body="""
            # 星港工作站项目分析

            ## 一、项目概述

            这是一个**工业物联网（IoT）服务器的运维工作区**，包含数据采集、设备管理和可视化三个模块。

            ---

            ## 二、主要模块与用途

            ### 核心业务模块

            | 模块 | 端口 | 用途 |
            |------|------|------|
            | central_control/ | 5005–5007 | **数据中心（中控）**——用于统一管理设备状态、生产批次和运行数据。 |
            | api/ | 8180 | 处理查询并同步数据。 |
            | web/ | 3000 | 显示状态与趋势。 |

            ### 后续建议

            - 补充接口文档。
            - 核对配置信息。
            """;
        var fake=new ApiFixture();
        using var transport=new HttpClient(fake);
        apiTestTransport=transport;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="qwen-test",Enabled=true,Stream=true};
        opt.AssistantMode=opt.WorkFiles=opt.WorkspaceAccess=true;
        opt.WorkFolder=Paths.D("示例资料");Directory.CreateDirectory(opt.WorkFolder);
        tasks=new WorkTasks(opt.Selected);opt.Current.Speak=false;opt.Thinking=false;fullGrant=true;
        Width=570;Height=792;GlassLevel.Value=100;opt.LightTheme=false;ApplyTheme();
        UpdateWorkMode();SetStatus();Reload();await Layout();
        check(Think.IsEnabled&&Think.Content.ToString()=="思考"&&Think.IsChecked==false,"assistant API thinking control");
        Think.IsChecked=true;await Layout();
        check(Options.Load().AssistantApiThinking&&!Options.Load().Thinking,"independent API setting persisted");
        fake.Calls.Enqueue(("list_directory","{\"path\":\".\"}"));
        fake.Steps.Enqueue(body);
        await Talk("请结合工作区给出简要的评估和建议。",null,false);await Layout();
        bool Flag(string request){
            using var parsed=JsonDocument.Parse(request);
            return parsed.RootElement.GetProperty("chat_template_kwargs").GetProperty("enable_thinking").GetBoolean();
        }
        check(fake.Requests==2&&Flag(fake.Body)&&fake.Body.Contains("tool_call_id")&&fake.Body.Contains("tools"),"thinking reaches streamed function turns");
        TextBlock Source()=>((ValueTuple<bool,TextBlock>)History.Children.OfType<Grid>().Last().Tag).Item2;
        ReportView View()=>((StackPanel)Source().Parent).Children.OfType<ReportView>().Single();
        var original=db.Recent().Last().Reply;
        check(original.Contains(body)&&Source().Text==body&&Source().Visibility==Visibility.Collapsed,"lossless source and rich view");
        Scroll.ScrollToEnd();await Layout();
        DrawTestWindow("format",1);
        var panel=(StackPanel)View().Child;
        static string Visible(TextBlock t)=>new TextRange(t.ContentStart,t.ContentEnd).Text;
        var title=panel.Children.OfType<TextBlock>().First();
        check(Visible(title)=="星港工作站项目分析"&&title.FontSize>18,"heading rendered");
        check(panel.Children.OfType<TextBlock>().Any(t=>t.Inlines.OfType<Span>().Any(s=>s.FontWeight==FontWeights.Bold)),"Chinese bold rendered");
        var table=panel.Children.OfType<Grid>().Single();
        check(table.Children.Count==12&&table.ColumnDefinitions.Count==3&&table.RowDefinitions.Count==4,"pipe table grid");
        check(table.ActualWidth>250&&table.ActualWidth<=View().ActualWidth+1,"table width contained");
        check(ReportSpeech(null,body).Contains("主要模块")&&!ReportSpeech(null,body).Contains("---")&&!ReportSpeech(null,body).Contains("central_control"),"no rules or table delimiters narrated");
        Source().Text=body[..body.IndexOf("工业",StringComparison.Ordinal)];await Layout();
        panel=(StackPanel)View().Child;
        table=panel.Children.OfType<Grid>().Single();
        var caption=Visible(panel.Children.OfType<TextBlock>().ElementAt(2));
        check(table.Visibility==Visibility.Collapsed&&caption=="这是一个","narration hides future table and bold text");
        Source().Text=body;await Layout();
        check(table.IsVisible&&Source().Text==body,"full report restored");
        Width=380;Height=625;await Layout();Scroll.ScrollToEnd();await Layout();
        check(table.ActualWidth<=View().ActualWidth+1&&Think.IsVisible&&Think.ActualWidth>52,"narrow window reflow");
        DrawTestWindow("narrow",1);
        Width=550;Height=800;GlassLevel.Value=40;opt.LightTheme=true;ApplyTheme();Reload();await Layout();
        check(Source().Text==body&&View().Child is StackPanel&&db.Recent().Last().Reply==original,"history reload unchanged");
        DrawTestWindow("light",2);
        ToOrb();await Layout();
        var message=(StackPanel)((Grid)((Border)orb.Stream.Children[^1]).Child).Children[1];
        check(orb.Think.IsEnabled&&orb.Think.IsChecked==true&&message.Children.OfType<ReportView>().Single().Child is StackPanel,"orb formatting and toggle");
        orb.Think.IsChecked=false;await Layout();
        check(!ThinkEnabled&&!Options.Load().AssistantApiThinking&&Think.IsChecked==false,"orb setting mirrored");
        CloseOrb();Show();await Layout();
        opt.Api.Stream=false;
        fake.Steps.Enqueue("已完成。");
        await Talk("只解释一下软件测试的用途。",null,false);
        check(!Flag(fake.Body),"thinking off in non-streamed response");
        Think.IsChecked=true;fake.RejectThinking=true;
        fake.Steps.Enqueue("已复核。");
        int count=fake.Requests;
        await Talk("只解释一下单元测试的用途。",null,false);
        check(fake.Requests==count+2&&!fake.Body.Contains("chat_template_kwargs")&&Source().Text=="已复核。","unsupported optional flag retries once without native setting");
        string code="## 说明\n\n> 参考 [文档](https://example.invalid)\n\n\u0060\u0060\u0060cs\n**raw** | # literal\n\u0060\u0060\u0060\n\n1. \u0060sample()\u0060";
        var sample=Bubble(code,false,DateTime.Now,formatted:true);await Layout();
        check(sample.Text==code&&((StackPanel)View().Child).Children.OfType<Border>().Any(b=>b.Child is TextBlock t&&t.Text.Contains("**raw**")),"code preserved under Markdown");
        apiTestTransport=null;
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"--local-model");
        if(index>0){
            if(!ushort.TryParse(args[index+1],out ushort port)||port==0)throw new InvalidOperationException();
            opt.Api=new ApiOptions{Address=$"http://127.0.0.1:{port}/v1",Model=args[index+2],Enabled=true,Stream=true};
            opt.WorkFiles=fullGrant=false;
            foreach(bool enabled in new[]{false,true}){
                Think.IsChecked=enabled;
                await Talk("只回答这道算术题，不调用工具。请用 Markdown 二级标题「结果」开头，下一行用双星号加粗 17 乘以 23 的答案。",null,false);
                await Layout();
                check(ThinkEnabled==enabled&&Source().Text.Contains("391")&&!Source().Text.Contains("<think>")&&View().Child is StackPanel,
                    "local API math and formatted response, thinking="+enabled);
            }
        }
    }
}
