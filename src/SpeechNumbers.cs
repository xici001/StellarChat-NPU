using System.Globalization;
namespace Aemeath;

// The source string is never rewritten in the conversation or in storage.
// A number occupies one subtitle unit, weighted by the length of its spoken form.
internal sealed record SpeechText(string Voice,List<(int Start,double Weight)> Units){
    internal bool HasWords=>Regex.IsMatch(Regex.Replace(Voice,@"https?://\S+",""),@"[0-9０-９a-zA-Z\u3400-\u9fff]");
}
internal static class SpeechNumbers {
    const string Digits="零一二三四五六七八九";
    const string Small=" 十百千",Large=" 万亿兆";
    static readonly Regex Number=new(
        @"(?<![A-Za-z0-9_])(?<sign>[-+−]?)(?<money>[¥￥][ \u00a0]*)?"+
        @"(?<whole>[1-9][0-9]{0,2}(?:[,，\u202f\u00a0][0-9]{3})+(?![0-9])|[0-9]+)"+
        @"(?:[.．](?<fraction>[0-9]+))?(?:[ \u00a0]*(?<unit>万元|亿元|元|万|亿|%|％))?",
        RegexOptions.CultureInvariant);
    static readonly Regex Identifier=new(
        @"(?:编号|账号|帐号|账号尾号|卡号|工号|学号|房间号|房号|电话|手机|邮编|序列号|密码|验证码|订单号|单号|号码|尾号|版本号?|[a-z]*id|qq)\s*(?:为|是|[:：#])?\s*$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    // Integer arithmetic by four-place groups avoids rounding or overflow.
    static string Cardinal(string digits){
        if(digits=="0")return "零";
        var word=new StringBuilder();
        bool zero=false;
        for(int i=0;i<digits.Length;){
            int group=(digits.Length-i-1)/4;
            int last=digits.Length-4*group;
            bool present=false;
            while(i<last){
                int d=digits[i++]-'0';
                if(d==0){zero=word.Length>0;continue;}
                if(zero){word.Append('零');zero=false;}
                int place=last-i;
                if(!(word.Length==0&&d==1&&place==1))word.Append(Digits[d]);
                if(place>0)word.Append(Small[place]);
                present=true;
            }
            if(present&&group>0){word.Append(Large[group]);zero=false;}
        }
        return word.ToString();
    }
    static bool IsPartOfCode(string s,int left,int right){
        static bool Link(char c)=>".．:/-：".Contains(c);
        return left>=2&&Link(s[left-1])&&char.IsAsciiDigit(s[left-2])||
            right+1<s.Length&&Link(s[right])&&char.IsAsciiDigit(s[right+1])||
            right<s.Length&&char.IsAsciiLetter(s[right])||
            Identifier.IsMatch(s[Math.Max(0,left-22)..left]);
    }
    static string Speak(string input,Match m){
        var g=m.Groups;
        string sign=g["sign"].Value;
        string whole=string.Concat(g["whole"].Value.Where(char.IsAsciiDigit));
        string fraction=g["fraction"].Value;
        string unit=g["unit"].Value;
        bool grouped=whole.Length!=g["whole"].Length;
        bool currency=g["money"].Success;
        int right=m.Index+m.Length;
        if(whole.Length>16||whole.Length>1&&whole[0]=='0')return null;
        if(unit.Length==0&&!currency){
            // Leave dates, clock times, software versions and IDs to their existing front ends.
            if(IsPartOfCode(input,m.Index,right)||right<input.Length&&input[right]=='年'&&whole.Length==4)return null;
            if(!grouped&&(whole.Length>=10||fraction.Length==0&&whole.Length<3))return null;
        }
        string prefix=sign==""?"":sign=="+"?"正":"负";
        if(unit is "%" or "％"){prefix+="百分之";unit="";}
        if(currency&&unit=="")unit="元";
        string amount=Cardinal(whole);
        if(unit=="元"&&fraction.Length is 1 or 2){
            int jiao=fraction[0]-'0',fen=fraction.Length==2?fraction[1]-'0':0;
            string value=whole!="0"||jiao+fen==0?amount+"元":"";
            if(jiao>0)value+=Digits[jiao]+"角";
            if(fen>0)value+=(jiao==0&&whole!="0"?"零":"")+Digits[fen]+"分";
            return prefix+value;
        }
        if(fraction.Length>0)amount+="点"+string.Concat(fraction.Select(c=>Digits[c-'0']));
        return prefix+amount+unit;
    }
    internal static SpeechText Prepare(string source,bool chinese=true){
        var units=new List<(int Start,double Weight)>();
        var voice=new StringBuilder();
        void Plain(int start,int stop){
            if(stop<=start)return;
            string piece=source[start..stop];
            voice.Append(piece);
            foreach(int index in StringInfo.ParseCombiningCharacters(piece)){
                char c=piece[index];
                if(char.IsLetterOrDigit(c))units.Add((start+index,char.IsAsciiLetter(c)?.42:1));
            }
        }
        int pos=0;
        if(chinese&&source.Any(char.IsDigit)){
            string folded=new string(source.Select(c=>c is >= '０' and <= '９'?(char)('0'+c-'０'):c).ToArray());
            foreach(Match match in Number.Matches(folded)){
                string spoken=Speak(folded,match);
                if(spoken==null)continue;
                Plain(pos,match.Index);
                units.Add((match.Index,spoken.Length));
                voice.Append(spoken);
                pos=match.Index+match.Length;
            }
        }
        Plain(pos,source.Length);
        return new SpeechText(voice.ToString(),units);
    }
    // Wait for enough streamed digits to distinguish a group separator from a pause.
    internal static bool GroupSeparator(string text,int index,bool final){
        if(index<=0||!char.IsDigit(text[index-1]))return false;
        int next=index+1;
        while(next<text.Length&&next<=index+4&&char.IsDigit(text[next]))next++;
        int digits=next-index-1;
        return digits==3||!final&&next==text.Length&&digits<3;
    }
}
