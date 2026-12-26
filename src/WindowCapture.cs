using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace Aemeath;

// A one-frame capture of an HWND. Never copy pixels from the monitor or
// attempt to bypass capture exclusions when the application blocks capture.
internal static class WindowCapture {
    [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop {
        [PreserveSig]int CreateForWindow(nint window,ref Guid iid,out nint item);
    }
    [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(nint adapter,int driver,nint software,uint flags,nint levels,
        uint count,uint sdk,out nint device,out int level,out nint context);
    [DllImport("d3d11.dll")]static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi,out nint device);
    static GraphicsCaptureItem Item(nint window){
        Guid iid=new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        var factory=GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        Marshal.ThrowExceptionForHR(factory.CreateForWindow(window,ref iid,out nint ptr));
        try{return MarshalInterface<GraphicsCaptureItem>.FromAbi(ptr);}
        finally{if(ptr!=0)Marshal.Release(ptr);}
    }
    static IDirect3DDevice Device(){
        nint gpu=0,context=0,dxgi=0,device=0;
        try{
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(0,1,0,0x20,0,0,7,out gpu,out _,out context));
            Guid id=new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(gpu,in id,out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out device));
            return MarshalInterface<IDirect3DDevice>.FromAbi(device);
        }finally{
            foreach(var p in new[]{device,dxgi,context,gpu})if(p!=0)Marshal.Release(p);
        }
    }
    internal static async Task<byte[]> Read(nint window,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(window==0||!GraphicsCaptureSession.IsSupported())throw new InvalidOperationException("当前系统不支持窗口截图。");
        var item=Item(window);
        var size=item.Size;
        if(size.Width<24||size.Height<24||(long)size.Width*size.Height>34000000)throw new InvalidOperationException("请还原窗口后重试。");
        using var device=Device();
        using var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size);
        using var session=pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled=false;
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pool.FrameArrived+=(_,_)=>ready.TrySetResult();
        session.StartCapture();
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
        using var frame=pool.TryGetNextFrame();
        if(frame==null||frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height)
            throw new InvalidOperationException("窗口尺寸已改变，请重试。");
        using var source=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,BitmapAlphaMode.Ignore).AsTask(token);
        using var stream=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream).AsTask(token);
        double scale=Math.Min(1,Math.Min(1950d/size.Width,1440d/size.Height));
        encoder.SetSoftwareBitmap(source);
        encoder.BitmapTransform.ScaledWidth=(uint)Math.Max(1,size.Width*scale);
        encoder.BitmapTransform.ScaledHeight=(uint)Math.Max(1,size.Height*scale);
        await encoder.FlushAsync().AsTask(token);
        if(stream.Size==0||stream.Size>10000000)throw new InvalidOperationException("窗口没有返回可用画面。");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size).AsTask(token);
        var data=new byte[stream.Size];
        reader.ReadBytes(data);
        // A minimized or protected window may yield an entirely black image.
        // Do not invite a model to invent a page from an unusable frame.
        using var jpeg=new MemoryStream(data);
        using var bitmap=new System.Drawing.Bitmap(jpeg);
        for(int y=0;y<bitmap.Height;y+=Math.Max(1,bitmap.Height/60))
            for(int x=0;x<bitmap.Width;x+=Math.Max(1,bitmap.Width/80)){
                var c=bitmap.GetPixel(x,y);
                if(c.R>10||c.G>10||c.B>10)return data;
            }
        Array.Clear(data);
        throw new InvalidOperationException("窗口未返回可见内容。");
    }
}
