namespace Aemeath;
internal partial class ChatWindow {
    static void CheckCues(Action<bool,string> check){
        var examples=new (string Input,string Spoken)[]{
            ("[<停顿半秒，语气放平>]但别担心。","但别担心。"),
            ("嗯，[<用指尖画个圈>]我在呢。","嗯，我在呢。"),
            ("[<陌生动作>][<眨眼>]哎呀！[<低声>]","哎呀！"),
            ("[<停 0.5 秒。接着轻声说。>]总价（含税 1,008.05 元）。","总价（含税 一千零八元零五分）。"),
            ("[<无台词，只有动作>]",""),
            ("[<abc>]你好[<def>]","你好"),
            ("[<未闭合","[<未闭合"),
            ("[注意] 正常（补充内容） < 3","[注意] 正常（补充内容） < 3"),
            ("（停顿半秒，语气放平）别担心。","（停顿半秒，语气放平）别担心。"),
            ("(停顿半秒, 语气放平) 早上好！","(停顿半秒, 语气放平) 早上好！"),
            ("【轻声】我在呢。[微笑]","【轻声】我在呢。[微笑]"),
            ("*歪了歪头*（眨眨眼）今天呢？","*歪了歪头*（眨眨眼）今天呢？"),
            ("[<动作]、[动作>]、［＜低声＞］","[<动作]、[动作>]、［＜低声＞］"),
            ("[<未闭合，[<轻声>]嗯。","[<未闭合，嗯。"),
            ("[<微笑>]（微笑）我知道。","（微笑）我知道。"),
            ("[<语气放平>]本周共计 1,008.05 元。","本周共计 一千零八元零五分。"),
            ("明天（周六）见。","明天（周六）见。"),
            ("总价（含税 42.50 元）","总价（含税 四十二元五角）"),
            ("日期（2026年12月）","日期（2026年12月）"),
            ("（预计 3 天）","（预计 3 天）"),
            ("（停顿半秒，另加 20 元）","（停顿半秒，另加 二十元）"),
            ("（语气很重要）","（语气很重要）"),
            ("答复（补充说明","答复（补充说明"),
            ("停顿半秒，语气放平。","停顿半秒，语气放平。"),
            ("（笑）**重点**","（笑）**重点**")
        };
        foreach(var e in examples){
            var plan=SpeechCues.Prepare(e.Input);
            if(plan.Voice!=e.Spoken||plan.HasWords!=(e.Spoken.Length>0))
                throw new Exception($"cue {e.Input} -> {plan.Voice}");
        }
        check(true,$"speech cue cases {examples.Length}");
        check(SpeechCues.Prepare("[<轻声>]Hello 12,345.60",false).Voice=="Hello 12,345.60","cue and non-Chinese voice");
        const string intro="我会把你最在意的事情记下来";
        foreach(string cue in new[]{"[<沉吟几秒。微笑，抬头！>]","[<"+new string('轻',110)+"，小声。>]"}){
            string text=intro+cue+"，明天见。";
            var feed=new ReadAlong(_=>{});
            for(int i=1;i<=intro.Length+cue.Length;i++){
                if(!feed.Feed(text[..i],false)||feed.Parts.TryRead(out _))throw new Exception("partial direction delivered");
            }
            feed.Feed(text,true);
            var output=new StringBuilder();
            while(feed.Parts.TryRead(out var part))output.Append(SpeechCues.Prepare(part.Text).Voice);
            if(output.ToString()!=intro+"，明天见。")throw new Exception("streamed speech cue");
            var units=SpeechCues.Prepare(text).Units;
            if(units.Any(u=>u.Start>=intro.Length&&u.Start<intro.Length+cue.Length)||units[^2].Start!=text.IndexOf('天'))
                throw new Exception("caption offset after cue");
        }
        check(true,"streamed cue punctuation and original caption offsets");
    }
}
