namespace Aemeath;
internal partial class ChatWindow {
    static void CheckNumberSpeech(Action<bool,string> check){
        var examples=new (string Input,string Spoken)[]{
            ("花了 12,345.60 元。","花了 一万二千三百四十五元六角。"),
            ("1,020 元","一千零二十元"),("５，００８．０４元","五千零八元零四分"),
            ("3,490.07元","三千四百九十元零七分"),("6,000.00 元","六千元"),
            ("￥0.05","五分"),("0.50元","五角"),("0.00元","零元"),
            ("-2,359.08元","负二千三百五十九元零八分"),
            ("3.125元","三点一二五元"),("均价 9.50 万元","均价 九点五零万元"),
            ("8,012,003.40","八百零一万二千零三点四零"),
            ("100,010,001","一亿零一万零一"),("10,000,000","一千万"),
            ("同比 12.35%","同比 百分之十二点三五"),
            ("１２，３４５．０６","一万二千三百四十五点零六"),
            ("账上 9,008 元，实收 5,006.02 元。","账上 九千零八元，实收 五千零六元零二分。"),
            ("版本 1.6.1，编号 001203，2025年12月，09:30。","版本 1.6.1，编号 001203，2025年12月，09:30。"),
            ("电话 13800000000，订单号 872605。","电话 13800000000，订单号 872605。"),
            ("1、2、3","1、2、3")
        };
        foreach(var example in examples){
            string value=SpeechNumbers.Prepare(example.Input).Voice;
            if(value!=example.Spoken)throw new Exception($"number speech {example.Input} -> {value}");
        }
        check(SpeechNumbers.Prepare("12,345.60",false).Voice=="12,345.60","non-Chinese voice retains original input");
        check(true,$"Chinese number readings {examples.Length} cases");
        check(SpeechNumbers.Prepare("１２，３４５．０６").HasWords,"standalone full-width number is speakable");
        foreach(string number in new[]{"12,345.60 元","１２，３４５．６０元","9,876,543.21元"}){
            string prefix="把这一个月的清单都加起来一共是";
            string whole=prefix+number+"。";
            var feed=new ReadAlong(_=>{});
            for(int i=1;i<whole.Length;i++){
                if(!feed.Feed(whole[..i],false)||feed.Parts.TryRead(out _))throw new Exception("split inside streamed amount");
            }
            check(feed.Feed(whole,true)&&feed.Parts.TryRead(out var part)&&part.Text==whole,"streaming keeps all amount digits together");
            var plan=SpeechNumbers.Prepare(whole);
            var timing=new CaptionTiming(whole,plan,new short[16000],16000);
            int end=0;
            for(int i=0;i<=16000;i+=80){
                int k=timing.Advance(i);
                if(k>0)end=k;
                if(end>prefix.Length&&end<prefix.Length+number.Length)throw new Exception("caption exposed a partial amount");
            }
            check(end==whole.Length,"original formatted amount is one caption");
        }
    }
}
