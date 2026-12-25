using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Drawing=System.Drawing;
namespace Aemeath;

internal partial class ChatWindow {
    readonly Dictionary<string,byte[]> pendingAvatars=new(StringComparer.OrdinalIgnoreCase);
    ImageSource myHead;
    internal ImageSource Face(bool mine)=>mine?myHead:head;
    static string AvatarPath(string key){
        string name=key==""?"user":"role-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key.ToUpperInvariant())))[..24];
        return Paths.D(Path.Combine("config","avatars",name+".png"));
    }
    ImageSource OriginalFace(string key){
        var file=Path.ChangeExtension(Card.Resolve(key),".png");
        if(key=="Aemeath.json"||!File.Exists(file))file=Paths.R(File.Exists(Paths.R(@"assets\Aemeath.png"))?@"assets\Aemeath.png":@"characters\Default.png");
        try{return ImageFor(file);}catch{return Icon;}
    }
    static ImageSource DefaultUser(){
        var group=new DrawingGroup();
        using(var canvas=group.Open()){
            canvas.DrawEllipse(Color("#7276A2"),null,new Point(20,20),20,20);
            canvas.DrawEllipse(Brushes.White,null,new Point(20,14),6,6);
            canvas.DrawGeometry(Brushes.White,null,Geometry.Parse("M8,32 Q9,22 20,22 Q31,22 32,32 Z"));
        }
        var image=new DrawingImage(group);image.Freeze();return image;
    }
    ImageSource Avatar(string key,ImageSource fallback,bool pending=false){
        try{
            if(pending&&pendingAvatars.TryGetValue(key,out var image)){
                if(image==null)return fallback;
                using var stream=new MemoryStream(image);return ImageFor(stream,256);
            }
            string file=AvatarPath(key);
            if(File.Exists(file))return ImageFor(file);
        }catch(Exception ex){Paths.Log("头像加载失败 "+ex.GetType().Name);}
        return fallback;
    }
    void LoadFaces(ImageSource original){
        SmallFace.ImageSource=head=Avatar(opt.Selected,original);
        myHead=Avatar("",DefaultUser());
    }
    void PreviewAvatars(string key){
        RoleFacePreview.ImageSource=Avatar(key,OriginalFace(key),true);
        MyFacePreview.ImageSource=Avatar("",DefaultUser(),true);
    }
    static byte[] CropAvatar(string file){
        using var input=File.OpenRead(file);
        if(input.Length>20*1024*1024)throw new InvalidDataException("请选择小于 20 MB 的图片。");
        using var image=Drawing.Image.FromStream(input,false,false);
        if((long)image.Width*image.Height>40000000)throw new InvalidDataException("分辨率过高，请先缩小图片。");
        if(image.PropertyIdList.Contains(0x112)&&image.GetPropertyItem(0x112)?.Value is {Length:>=2} orientation){
            image.RotateFlip(orientation[0] switch{
                2=>Drawing.RotateFlipType.RotateNoneFlipX,3=>Drawing.RotateFlipType.Rotate180FlipNone,
                4=>Drawing.RotateFlipType.Rotate180FlipX,5=>Drawing.RotateFlipType.Rotate90FlipX,
                6=>Drawing.RotateFlipType.Rotate90FlipNone,7=>Drawing.RotateFlipType.Rotate270FlipX,
                8=>Drawing.RotateFlipType.Rotate270FlipNone,_=>Drawing.RotateFlipType.RotateNoneFlipNone
            });
        }
        int side=Math.Min(image.Width,image.Height);
        using var output=new Drawing.Bitmap(256,256);
        using(var g=Drawing.Graphics.FromImage(output)){
            g.InterpolationMode=Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(image,new Drawing.Rectangle(0,0,256,256),(image.Width-side)/2,(image.Height-side)/2,side,side,Drawing.GraphicsUnit.Pixel);
        }
        using var stream=new MemoryStream();output.Save(stream,Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
    void AvatarClick(object sender,RoutedEventArgs e){
        if(busy||Cards.SelectedIndex<0||sender is not Button{Tag:string action})return;
        string role=choices.Keys.ElementAt(Cards.SelectedIndex);
        string key=action.StartsWith("user")?"":role;
        if(action.EndsWith("reset"))pendingAvatars[key]=null;
        else{
            var picker=new OpenFileDialog{Title=key==""?"选择我的头像":"选择角色头像",Filter="头像图片|*.png;*.jpg;*.jpeg;*.bmp"};
            if(picker.ShowDialog(this)!=true)return;
            try{pendingAvatars[key]=CropAvatar(picker.FileName);}
            catch(InvalidDataException ex){ErrorSetting(ex.Message);return;}
            catch{ErrorSetting("图片读取失败。请选择可打开的 PNG、JPG 或 BMP 图片。");return;}
        }
        PreviewAvatars(role);
    }
    void SaveAvatars(){
        foreach(var (key,bytes) in pendingAvatars){
            var path=AvatarPath(key);
            if(bytes==null){if(File.Exists(path))File.Delete(path);continue;}
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(temp,bytes);
                File.Move(temp,path,true);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        pendingAvatars.Clear();
    }
}
