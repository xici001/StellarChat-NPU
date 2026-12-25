using System.Windows;
using System.Reflection;
namespace Aemeath;
internal static class Program {
    public static readonly string AppId="Local\\StellarChatNPU_"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())))[..16];
    [STAThread]
    static int Main(string[] args){
        bool checkGlass=args.Contains("--glass-test");
        bool checkScreen=args.Contains("--screen-test");
        bool checkThinking=args.Contains("--thinking-test");
        bool checkOptions=args.Contains("--options-test");
        bool checkSync=args.Contains("--sync-test");
        bool checkUi=args.Contains("--ui-test")||checkGlass||checkScreen||checkThinking||checkOptions||checkSync;
        bool test=args.Contains("--test")||args.Contains("--snapshot")||checkUi;
        if(test){
            int assets=Array.IndexOf(args,"--assets");
            if(assets>=0&&assets+1<args.Length)Paths.Root=Path.GetFullPath(args[assets+1]);
            Paths.Data=Path.Combine(Environment.CurrentDirectory,checkSync?"sync-check":checkOptions?"options-check":checkThinking?"thinking-check":checkScreen?"screen-check":checkGlass?"glass-check":checkUi?"ui-check":"diagnostics");
        }
        try{
            Paths.Init();
            if(args.Contains("--test")){
                if(args.Contains("--ocr")){File.WriteAllBytes(Paths.D("sample.jpg"),Test.Sample());File.WriteAllText(Paths.D("ocr.txt"),Grab.Text(Test.Sample()).GetAwaiter().GetResult());return 0;}
                try{Test.Run(args.Contains("--external")).GetAwaiter().GetResult();return 0;}
                catch(Exception ex){File.AppendAllText(Paths.D("result.txt"),ex.ToString());return 2;}
            }
#if CLIENT
            using var instance=new Mutex(true,AppId+(test?"_test":""),out bool first);
            if(!first){
                if(EventWaitHandle.TryOpenExisting(AppId+(test?"_test":"")+(args.Contains("--orb")?"_orb":"_restore"),out var wake)){
                    wake.Set();wake.Dispose();
                }
                return 0;
            }
            using var ev=new EventWaitHandle(false,EventResetMode.AutoReset,AppId+(test?"_test":"")+"_restore");
            using var orbEvent=new EventWaitHandle(false,EventResetMode.AutoReset,AppId+(test?"_test":"")+"_orb");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.DispatcherUnhandledException+=(_,e)=>{
                Paths.Log("异常 "+e.Exception.ToString());e.Handled=true;
                if(!test) MessageBox.Show("遇到异常，请查看 logs\\app.log。\n"+e.Exception.Message,"星间来信");
            };
            var main=new ChatWindow(test);
            app.MainWindow=main;
            var wait=ThreadPool.RegisterWaitForSingleObject(ev,(_,_)=>app.Dispatcher.BeginInvoke(main.RestoreWindow),null,-1,false);
            if(checkUi){
                app.Dispatcher.BeginInvoke(async ()=>{if(checkSync)await main.VerifySync();else if(checkOptions)await main.VerifyOptions();else if(checkThinking)await main.VerifyThinking();else if(checkScreen)await main.VerifyScreenTool();else if(checkGlass)await main.VerifyGlass();else await main.VerifyClient();});
                return app.Run();
            }
            if(test){main.Preview();return 0;}
            var orbWait=ThreadPool.RegisterWaitForSingleObject(orbEvent,(_,_)=>app.Dispatcher.BeginInvoke(main.SwitchToOrb),null,-1,false);
            if(args.Contains("--orb")){main.StartTray();main.SwitchToOrb();}
            else if(args.Contains("--tray"))main.StartTray();else main.Show();
            int result=app.Run();wait.Unregister(null);orbWait.Unregister(null);return result;
#else
            return 0;
#endif
        }catch(Exception e){
            Paths.Log(e.ToString());if(test)File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"test-error.txt"),e.ToString());else MessageBox.Show(e.Message,"星间来信启动失败");return 1;
        }
    }
}
internal static class Test {
    internal static byte[] Sample(){
        using var surface=new System.Drawing.Bitmap(1160,660);
        using var g=System.Drawing.Graphics.FromImage(surface);
        g.Clear(System.Drawing.Color.FromArgb(245,245,255));
        g.FillRectangle(System.Drawing.Brushes.White,64,75,1032,498);
        using var font=new System.Drawing.Font("Microsoft YaHei UI",46,System.Drawing.FontStyle.Bold,System.Drawing.GraphicsUnit.Pixel);
        g.DrawString("星炬学院   /   今日安排",font,System.Drawing.Brushes.MidnightBlue,112,112);
        g.FillRectangle(System.Drawing.Brushes.CornflowerBlue,116,235,928,118);
        g.DrawString("18:30    天文社   ·   北楼 406",font,System.Drawing.Brushes.White,142,262);
        g.DrawString("20:00    电影社   ·   礼堂",font,System.Drawing.Brushes.SlateBlue,142,405);
        using var ms=new MemoryStream();surface.Save(ms,System.Drawing.Imaging.ImageFormat.Jpeg);
        return ms.ToArray();
    }
    internal static async Task Run(bool external){
        var file=Paths.D("result.txt");File.WriteAllText(file,"开始 "+DateTime.Now+"\r\n");
        void Log(string msg)=>File.AppendAllText(file,msg+"\r\n");
        void Check(bool test,string label){if(!test)throw new Exception(label);Log("通过 "+label);}
        var opt=new Options();
        var card=Card.Read(Card.Resolve(Card.DefaultFile));
        var id=Card.Import(Card.Resolve(Card.DefaultFile));
        Check(Card.Read(Card.Resolve(id)).Name==card.Name,"JSON 角色卡导入");
        using var embed=new Semantic();
        var db=new Journal(embed,"diagnostic");
        db.Wipe();
        var v=embed.Encode("喜欢喝榛果拿铁");double related=Semantic.Score(v,Semantic.Pack(embed.Encode("榛果咖啡真好喝")));
        double other=Semantic.Score(v,Semantic.Pack(embed.Encode("海边的蓝天和白云")));
        Log("相似度 "+related+" 对照 "+other);Check(related>other&&embed.Available,"本地 BGE 语义检索");
        db.Commit("我的猫叫芝麻，记住了哦。","好呀。",false,true,"轻快");
        for(int i=0;i<19;i++)db.Commit("嗯","嗯",false,true,"轻快");
        db=new Journal(embed,"diagnostic");
        Check(db.Recall("我的猫叫什么",new()).Contains("芝麻"),"数据库重新打开后跨轮次检索");
        Check(!new Journal(embed,"another").Notes().Any(),"角色隔离");
        var note=db.Notes().Single();db.Edit("我的猫叫栗子",note.Id);
        Check(db.Recall("我的猫叫什么",new()).Contains("栗子")&&!db.Recall("猫",new()).Contains("芝麻"),"记忆纠错");
        db.Forget(note.Id);Check(!db.Recall("猫",new()).Contains("栗子"),"忘记旧记录");
        db.Wipe();
        using var engine=new Engine(external?52743:0);
        await engine.Ready();Check(engine.Loaded,"FLM qwen3.5:4b device=npu "+engine.Port);
        async Task<string> Ask(string prompt,byte[] pic=null,bool active=false){
            string mood;
            string task=prompt;
            if(pic!=null){var ocr=await Grab.Text(pic);Log("合成屏 OCR："+ocr);task=Grab.PictureQuestion(prompt,ocr);}
            var messages=db.Build(card,opt,task,pic,active,out mood);
            var reply=await engine.Send(messages,null,CancellationToken.None,pic!=null,150,pic!=null);
            Log(prompt+" => "+reply+" | TTFT "+engine.First.ToString("F2")+" t/s "+engine.Tps.ToString("F2")+" FLM MiB "+(engine.LastMemory>>20));
            Check(reply.Length>0&&!reply.Contains("<think>"),"有效短答");
            db.Commit(active?"":prompt,reply,pic!=null,true,mood);
            return reply;
        }
        await Ask("今天在星炬学院过得怎么样？说件有趣的小事吧。");
        await Ask("今天的方案改了六次又换回原来的。我有点委屈，先别教我怎么做。");
        await Ask("记住咯，我家的小猫叫芝麻，喜欢躲在窗帘后面。");
        for(int i=0;i<18;i++)db.Commit("今天忙着改第"+(i+1)+"页文案","忙完记得喝点水。",false,false,"平静");
        db=new Journal(embed,"diagnostic");
        var recall=await Ask("你还记得我的小猫叫什么吗？它平时爱躲在哪？");
        Check(recall.Contains("芝麻")&&recall.Contains("窗帘"),"实际模型跨轮次回忆");
        var vision=await Ask("请直接说出图中天文社的开始时间和教室号。",Sample());
        Check(vision.Contains("406")&&vision.Contains("18"),"图片问答");
        await Ask("现在发一条你自己想发的短消息。",null,true);
        Log("PASS "+DateTime.Now);
    }
}
