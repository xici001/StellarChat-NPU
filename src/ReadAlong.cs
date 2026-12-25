using System.Threading.Channels;
namespace Aemeath;

internal sealed record SpokenPart(string Before,string Text){
    internal string Full=>Before+Text;
}

// The model reports a growing, filtered answer. Only send stable prefixes to the
// synthesizer. The database and the bubble deliberately have independent cursors.
internal sealed class ReadAlong(Action<string> paint){
    readonly Channel<SpokenPart> parts=Channel.CreateUnbounded<SpokenPart>(
        new UnboundedChannelOptions{SingleReader=true,SingleWriter=true});
    string sent="",latest="",visible="";
    bool closed,detached;
    internal ChannelReader<SpokenPart> Parts=>parts.Reader;
    internal string Visible=>visible;
    internal void PlaybackFailed(Exception error)=>parts.Writer.TryComplete(error);
    internal void Display(string text){
        if(detached||text.Length<=visible.Length||!latest.StartsWith(text,StringComparison.Ordinal))return;
        visible=text;paint(text);
    }
    internal void Reveal(){
        if(detached)return;
        detached=true;parts.Writer.TryComplete();
        if(latest.Length>0&&visible!=latest){visible=latest;paint(latest);}
    }
    internal bool Feed(string text,bool final){
        if(detached||closed)return false;
        latest=text;
        if(!text.StartsWith(sent,StringComparison.Ordinal))return false;
        while(sent.Length<text.Length){
            int end=Split(text,sent.Length,final);
            if(end<=sent.Length)break;
            var part=new SpokenPart(sent,text[sent.Length..end]);
            if(!parts.Writer.TryWrite(part))return false;
            sent=part.Full;
        }
        if(final){closed=true;parts.Writer.TryComplete();}
        return true;
    }
    static int Split(string s,int start,bool final){
        int soft=start==0?12:19;
        int words=0;
        bool inUrl=false;
        for(int i=start;i<s.Length;i++){
            char c=s[i];
            int cue=SpeechCues.End(s,i,final);
            if(cue<0)return start; // An internal comma must not commit half a direction.
            if(cue>0){i=cue-1;continue;}
            if(char.IsLetterOrDigit(c))words++;
            if(c=='h'&&(s.AsSpan(i).StartsWith("https://")||s.AsSpan(i).StartsWith("http://")))inUrl=true;
            if(char.IsWhiteSpace(c)||"。！？；，".Contains(c))inUrl=false;
            bool stop="。！？!?；;\n".Contains(c);
            if(c=='.'&&i+1<s.Length&&(char.IsWhiteSpace(s[i+1])||s[i+1]=='”'))stop=true;
            bool comma="、：".Contains(c)||((c=='，'||c==',')&&!SpeechNumbers.GroupSeparator(s,i,final));
            // Join short interjections to the next phrase to keep the voice natural.
            if(!inUrl&&((stop&&words>=4)||(comma&&words>=soft))){
                int j=i+1;
                while(j<s.Length&&"。？！!?…’”」』》）)]\n".Contains(s[j]))j++;
                return j;
            }
            if(i-start>=54&&char.IsWhiteSpace(c)&&!char.IsDigit(s[i-1]))return i+1;
            if(i-start>=85&&!inUrl){
                int j=i;
                if(char.IsLowSurrogate(s[j]))j--;
                // Wait until a number and its money unit have both arrived.
                if(char.IsLetter(s[j])&&!"万亿元角分".Contains(s[j])&&!char.IsSurrogate(s[j]))return j;
            }
        }
        return final?s.Length:start;
    }
}

// Align display units to voiced time in the actual waveform, including leading
// silence and pauses. GSV emits PCM without a phoneme or word timing track.
internal sealed class CaptionTiming {
    readonly List<(int sample,int end)> points=new();
    int next;
    internal CaptionTiming(string text,SpeechText spoken,short[] samples,int hz){
        int stride=Math.Max(1,hz/100);
        double[] envelope=new double[(samples.Length+stride-1)/stride];
        double peak=0;
        for(int k=0;k<envelope.Length;k++){
            double sum=0;
            int begin=k*stride,end=Math.Min(begin+stride,samples.Length);
            for(int j=begin;j<end;j++)sum+=(double)samples[j]*samples[j];
            envelope[k]=Math.Sqrt(sum/(end-begin));
            peak=Math.Max(peak,envelope[k]);
        }
        double total=0;
        for(int k=0;k<envelope.Length;k++){
            // Vowels and softer consonants count alike. Ignore quiet gaps.
            total+=peak==0?1:Math.Clamp((envelope[k]/peak-.012)*22,0,1);
            envelope[k]=total;
        }
        var units=spoken.Units;
        double weight=units.Sum(u=>u.Weight),elapsed=0;
        int frame=0;
        for(int i=0;i<units.Count;i++){
            double target=total*elapsed/weight;
            elapsed+=units[i].Weight;
            while(frame+1<envelope.Length&&envelope[frame]<=target)frame++;
            int end=i+1<units.Count?units[i+1].Start:text.Length;
            points.Add((frame*stride,end));
        }
    }
    internal int Advance(int sample){
        int end=0;
        while(next<points.Count&&points[next].sample<=sample)end=points[next++].end;
        return end;
    }
}
