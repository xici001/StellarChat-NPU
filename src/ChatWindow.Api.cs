using System.Windows;
using System.Windows.Controls;

namespace Aemeath;
internal partial class ChatWindow {
    bool UsingApi=>opt.Api.Enabled;
    System.Net.Http.HttpClient apiTestTransport;
    CancellationTokenSource apiProbe;
    void LoadProvider(){
        var api=opt.Api;
        ApiAddress.Text=api.Address;
        ApiModel.Text=api.Model;
        ApiSecret.Clear();
        KeyHint.Text=api.HasKey?"API Key · 已保存，留空沿用，输入可更换":"API Key · 免密服务可留空，密钥由 Windows 加密保存";
        ClearSecret.Visibility=api.HasKey?Visibility.Visible:Visibility.Collapsed;
        ClearSecret.IsChecked=false;
        ApiStream.IsChecked=api.Stream;
        ApiHistory.IsChecked=api.ShareHistory;
        ApiImages.IsChecked=api.AllowImage;
        Provider.ItemsSource=new[]{"本地模型 · NPU / GPU / CPU","API · OpenAI 兼容"};
        Provider.SelectedIndex=api.Enabled?1:0;
        ProviderChanged(null,null);
    }
    void ProviderChanged(object sender,SelectionChangedEventArgs e){
        if(ApiPanel==null)return;
        CancelProbe();
        bool api=Provider.SelectedIndex==1;
        ApiPanel.Visibility=api?Visibility.Visible:Visibility.Collapsed;
        LocalPanel.Visibility=api?Visibility.Collapsed:Visibility.Visible;
        Proactive.IsEnabled=!api;
        RestartEngine.IsEnabled=AutoAccess.IsEnabled=DisableAuto.IsEnabled=Accompany.IsEnabled=!api&&!UsingApi;
        EyeHelp.Text=api?"API 只支持手动分享。手动发送的截图及 OCR 文字会一并发给支持视觉的模型。完全权限下不再确认。":
            "点「看屏幕」"+(hot?"或按 Ctrl + Alt + S":"")+"框选，确认后仅在本机识别。限时看屏需单独开启。";
        if(api)ScreenPolicy.Text="API 模式不自动取图。开启发图后可在助手模式点名查看窗口，发给远程服务前会询问。";
        else if(!UsingApi)UpdateToolAppearance();
        else ScreenPolicy.Text="切回本地并保存后，可重新授权。";
        ApiResult.Text="发送一条测试消息，不带个人资料。";
    }
    ApiOptions ReadApi()=>opt.Api.Create(ApiAddress.Text,ApiModel.Text,ApiSecret.Password,
        ClearSecret.IsChecked==true,ApiStream.IsChecked==true,ApiHistory.IsChecked==true,ApiImages.IsChecked==true);
    void CancelProbe(){
        apiProbe?.Cancel();apiProbe=null;
        TestApi.Content="测试连接";
    }
    async void TestApiClick(object sender,RoutedEventArgs e){
        if(apiProbe!=null){CancelProbe();ApiResult.Text="已取消。";return;}
        using var probe=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        apiProbe=probe;
        try{
            var api=ReadApi();
            TestApi.Content="取消测试";ApiResult.Text="正在连接…";
            var watch=Stopwatch.StartNew();
            await ModelApi.Send(api,new(){new("user","请只回复 OK。")},null,probe.Token,preview?apiTestTransport:null);
            if(apiProbe==probe)ApiResult.Text=$"收到回复 · {watch.Elapsed.TotalSeconds:F1} 秒。保存后生效。";
        }catch(OperationCanceledException){ }
        catch(InvalidOperationException ex){if(apiProbe==probe)ApiResult.Text=ex.Message;}
        catch(Exception){if(apiProbe==probe)ApiResult.Text="连接失败，请检查接口与模型。";}
        finally{if(apiProbe==probe){apiProbe=null;TestApi.Content="测试连接";}}
    }
    bool ConfirmApiImage(){
        if(!opt.Api.AllowImage){ShowNotice("请先在 API 设置中允许手动发图。");return false;}
        if(FullMode)return true;
        string host=ApiOptions.Endpoint(opt.Api.Address).Authority;
        return MessageBox.Show(ChatSurface,$"这张截图及其识别文字将发送到 {host}。请确认画面中没有不想分享的信息。继续发送吗？",
            "向 API 分享这张截图",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
