// Adapted from @deepseek-ai/dsh-cua (protocol.ts, coordinates.ts) and
// @deepseek-ai/dsh-tool-fs-search (glob.ts), 0.3.0-rc.5. See licenses/DeepSeek-tools.txt.
namespace Aemeath;
internal static class ToolContract {
    internal static readonly string[] WindowMethods={"getState", "mouseMove", "click", "scroll", "drag", "pressKey", "typeText"};
    internal static readonly string[] MouseButtons={"left", "right", "middle", "x1", "x2"};
    internal static readonly string[] ExcludedRoots={".git", ".svn", ".hg", ".bzr", ".jj", ".sl"};
    internal const int MaxPoint=999,MaxScroll=10;
    internal static int ToPixel(int value,int extent){
        if(value<0||value>MaxPoint||extent<=0)throw new ArgumentOutOfRangeException(nameof(value));
        return Math.Min((int)((long)value*extent/(MaxPoint+1)),extent-1);
    }
}
