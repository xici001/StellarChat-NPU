using System.Net.Http;
using System.Windows;
using System.Windows.Threading;

namespace Aemeath;
internal partial class ChatWindow {
    async Task VerifyWorkspaceEntry(Action<bool,string> check){
        async Task Layout(){await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GlassRoot.UpdateLayout();}
        opt.Current.Speak=false;opt.LightTheme=false;
        Width=585;Height=728;GlassLevel.Value=100;ApplyTheme();SetStatus();await Layout();
        check(SlimMode.IsVisible&&!QuickPolicy.IsVisible&&!commandGrant,"transparent companion header and tools paused");
        InvokeTest(SlimMode);await Layout();
        check(WorkPage.IsVisible&&CompanionPanel.IsVisible,"header opens mode picker");
        InvokeTest(AssistantModeButton);await Layout();
        check(AssistantPanel.IsVisible&&AllowCommands.IsChecked==true&&commandGrant&&Permission==WorkPermission.Ask,
            "PowerShell available on assistant entry without elevating policy");
        check(opt.WorkFolder==DefaultWorkspace&&opt.WorkFiles&&Directory.Exists(DefaultWorkspace)&&
            Options.Load().WorkFolder==DefaultWorkspace&&FolderPath.Text==DefaultWorkspace,"no choice creates and saves dedicated workspace");
        DrawTestWindow("workspace",1);
        Dismiss(null,null);await Layout();
        check(QuickPolicy.IsVisible&&QuickPolicy.SelectedIndex==0&&SlimMode.Content.ToString().Contains("助手"),"composer shows permission picker");
        SetBusy(true);
        check(!QuickPolicy.IsEnabled&&!SlimMode.IsEnabled&&!WorkButton.IsEnabled,"cannot switch policy or mode mid-task");
        SetBusy(false);
        var location=new WorkRequest("命令","(Get-Location).Path");
        check(await ExtraTool(location,true,life.Token)==NotGranted,"Ask still requires command approval");
        QuickPolicy.SelectedIndex=1;
        check(WorkPolicy.SelectedIndex==1&&Permission==WorkPermission.Workspace&&
            await ExtraTool(location,true,life.Token)==NotGranted,"workspace policy still requires command approval");
        QuickPolicy.SelectedIndex=2;
        check(WorkPolicy.SelectedIndex==2&&FullMode&&
            (await ExtraTool(location,true,life.Token)).Contains(DefaultWorkspace),"explicit full policy runs local location check in default workspace");
        WorkPolicy.SelectedIndex=0;
        check(QuickPolicy.SelectedIndex==0&&!FullMode&&Permission==WorkPermission.Ask,"policy synchronized both ways");
        AllowCommands.IsChecked=false;ToggleCommands(null,null);ResetAgent();UpdateWorkMode();
        check(!commandGrant&&!AgentTools(false,false).Any(x=>x.Verb=="命令"),"session opt-out removes PowerShell");
        GlassLevel.Value=0;await Layout();
        check(WorkButton.IsVisible&&!SlimMode.IsVisible,"opaque header contains mode picker");
        InvokeTest(WorkButton);await Layout();
        InvokeTest(CompanionModeButton);await Layout();
        check(!opt.AssistantMode&&!commandGrant&&QuickPolicy.Visibility==Visibility.Collapsed,"companion hides permissions");
        InvokeTest(AssistantModeButton);await Layout();
        check(!commandGrant&&AllowCommands.IsChecked==false,"manual opt-out survives re-entry");
        AllowCommands.IsChecked=true;ToggleCommands(null,null);
        var custom=Paths.D("示例项目");Directory.CreateDirectory(custom);
        SetWorkspace(ResolveWorkspace(custom));SaveWorkOptions();RestoreWorkspace();
        check(!PickFolder()&&opt.WorkFolder==custom&&Options.Load().WorkFolder==custom,"restore existing folder and preserve it on change cancellation");
        ClearFolder(null,null);
        check(opt.WorkFolder==DefaultWorkspace&&ForgetFolder.IsEnabled==false,"return to default workspace");
        opt.WorkFolder="";RestoreWorkspace();
        check(opt.WorkFolder==DefaultWorkspace&&commandGrant,"empty profile restored under app data root");
        Dismiss(null,null);await Layout();

        const string goal="ssh demo进服务器看看有哪些项目";
        check(AssistantRequest(goal).Verb=="助手"&&TerminalRequest(goal)&&!TerminalRequest("打开记事本"),"terminal intent kept separate from window selection");
        var fake=new ApiFixture();using var transport=new HttpClient(fake);
        apiTestTransport=transport;
        opt.Api=new ApiOptions{Address="https://chat.example.invalid/v1",Model="test-model",Enabled=true,Stream=true,ShareHistory=true};
        fake.Steps.Enqueue(WindowNotFound);
        await Talk(goal,null,false);
        check(fake.Body.Contains("powershell")&&!fake.Body.Contains("select_app")&&
            !AvailableTools(false,terminal:true).Contains("选择软件"),"simulated terminal request excludes desktop tools");
        check(AssistantContext("再试试").Contains("demo"),"window failure preserves task subject for follow-up");
        opt.Api.ShareHistory=false;
        check(AssistantContext("再试试")=="","disabled history sharing excludes failed task too");
    }
}
