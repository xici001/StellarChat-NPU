namespace Aemeath;

internal static class SpeechCues {
    internal const string Instruction="通常直接说台词。只有确实需要简短的动作、停顿或语气提示时，才用半角标记 [<动作或语气>] 单独包住提示，例如「[<停顿半秒，语气放平>]别担心，我在呢。」标记内只显示、不朗读，必须以 >] 闭合。台词、嗯和哎呀等要说出口的语气词、数字和普通括号里的补充信息都放在标记外。不要把整句回答包起来。";
    // A cue requires both literal delimiters. Never classify ordinary
    // parentheses, emphasis or unmarked actions by their wording.
    internal static int End(string text,int at,bool final){
        if(text[at]!='['||at+1>=text.Length||text[at+1]!='<')return 0;
        for(int i=at+2;i+1<text.Length;i++){
            if(text[i]=='>'&&text[i+1]==']')return i+2;
            if(text[i]==']'||(text[i]=='['&&text[i+1]=='<'))return 0;
        }
        return final?0:-1;
    }
    internal static SpeechText Prepare(string source,bool chinese=true){
        int start=0;
        var voice=new StringBuilder();
        var units=new List<(int Start,double Weight)>();
        void Keep(int stop){
            if(stop<=start)return;
            var piece=SpeechNumbers.Prepare(source[start..stop],chinese);
            if(voice.Length>0&&piece.Voice.Length>0&&char.IsLetterOrDigit(voice[^1])&&char.IsLetterOrDigit(piece.Voice[0]))
                voice.Append(chinese?"，":", ");
            voice.Append(piece.Voice);
            foreach(var u in piece.Units)units.Add((start+u.Start,u.Weight));
        }
        for(int i=0;i<source.Length;i++){
            int end=End(source,i,true);
            if(end<=0)continue;
            Keep(i);
            start=end;i=end-1;
        }
        if(start==0)return SpeechNumbers.Prepare(source,chinese);
        Keep(source.Length);
        return new SpeechText(voice.ToString().Trim(),units);
    }
}
