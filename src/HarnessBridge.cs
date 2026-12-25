namespace Aemeath;

// Invoke the desktop CLI the same way as its dsh.cmd, without cmd.exe or shell interpolation.
internal static class HarnessBridge {
    internal static void Validate(string exe){
        if(string.IsNullOrWhiteSpace(exe)||!Path.IsPathFullyQualified(exe)||exe.StartsWith(@"\\")||
           !Path.GetFileName(exe).Equals("DeepSeek Harness.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(exe))
            throw new InvalidOperationException("请先在工作台选中受信任的 DeepSeek Harness.exe。");
        string folder=Path.GetDirectoryName(exe);
        if(!File.Exists(Path.Combine(folder,@"resources\app.asar"))||
           !File.Exists(Path.Combine(folder,@"resources\runtime\cli\bin\dsh.cmd")))
            throw new InvalidOperationException("所选版本缺少桌面 CLI。请检查 Harness 安装目录。");
    }
    internal static ProcessStartInfo Command(string exe,string dir,WorkPermission mode,bool help=false){
        Validate(exe);
        var utf8=new UTF8Encoding(false);
        var start=new ProcessStartInfo(exe){
            WorkingDirectory=dir,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=utf8,StandardOutputEncoding=utf8,StandardErrorEncoding=utf8
        };
        start.Environment["ELECTRON_RUN_AS_NODE"]="1";
        start.Environment.Remove("NODE_OPTIONS");
        start.Environment.Remove("NODE_PATH");
        var args=start.ArgumentList;
        args.Add("--expose-internals");
        args.Add(Path.Combine(Path.GetDirectoryName(exe),@"resources\app.asar\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js"));
        args.Add("headless");
        if(help)args.Add("--help");
        else{
            bool full=mode==WorkPermission.Full;
            args.Add("--permission-mode");args.Add(full?"danger-full-access":"workspace-write");
            args.Add("--approval-policy");args.Add(full?"never":"ask");
            args.Add("-");
        }
        return start;
    }
    static async Task<string> Drain(StreamReader reader,int keep,CancellationToken token){
        var result=new StringBuilder();
        char[] buffer=new char[4096];
        int len;
        while((len=await reader.ReadAsync(buffer.AsMemory(),token))>0){
            if(result.Length<keep)result.Append(buffer,0,Math.Min(len,keep-result.Length));
        }
        return result.ToString();
    }
    internal static async Task<string> Run(string exe,string dir,WorkPermission mode,string task,CancellationToken token,bool help=false){
        if(!help&&string.IsNullOrWhiteSpace(task))throw new InvalidOperationException("请在 /委托 后写下任务。");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(help?25:300));
        var ct=timeout.Token;
        using var child=new Process{StartInfo=Command(exe,dir,mode,help)};
        ct.ThrowIfCancellationRequested();
        if(!child.Start())throw new InvalidOperationException("没有启动 Harness。");
        using var stop=ct.Register(()=>{try{if(!child.HasExited)child.Kill(true);}catch{}});
        try{
            var output=Drain(child.StandardOutput,16001,ct);
            var errors=Drain(child.StandardError,0,ct);
            if(!help)await child.StandardInput.WriteAsync(task.AsMemory(),ct);
            child.StandardInput.Close();
            await child.WaitForExitAsync(ct);
            string result=(await output).Trim();
            await errors;
            if(child.ExitCode!=0||result=="")
                throw new InvalidOperationException($"Harness 没有返回结果（退出码 {child.ExitCode}）。请在原应用检查登录、模型及工作区权限，重试前请核对文件。");
            return Paths.Clip(result,16000);
        }catch(Exception) when(ct.IsCancellationRequested){
            if(token.IsCancellationRequested)throw new OperationCanceledException(token);
            throw new InvalidOperationException("Harness 响应超时，已请求停止。请检查工作区，已完成的修改会保留。");
        }finally{
            try{if(!child.HasExited)child.Kill(true);}catch{}
        }
    }
}
