// Offline user backgrounds. The imported file is archived verbatim; preview buffers
// are detached from the source stream so the picker never leaves a source locked.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

internal sealed class BackgroundLibrary : IDisposable {
    const int W=1920,H=1080,Limit=8192;
    const PixelFormat Format=PixelFormat.Format32bppArgb;
    const string InvalidImage="无法读取背景。请选择完整的 JPG 或 PNG 图片。";
    readonly string root,folder,descriptor;
    public Bitmap Picture {get;private set;}
    public Bitmap Panorama {get;private set;}
    public string Label {get;private set;}
    public int Riverside {get;private set;}
    const string DeskId="riverside-desk",LoungeId="riverside-lounge";
    bool disposed;

    sealed class Asset : IDisposable {
        internal Bitmap picture,panorama;
        internal string label;
        internal int riverside;
        public void Dispose(){
            if(picture!=null)picture.Dispose();
            if(panorama!=null)panorama.Dispose();
        }
    }
    public BackgroundLibrary(string appfolder){
        root=Path.GetFullPath(appfolder);
        folder=Path.Combine(root,"Backgrounds");
        descriptor=Path.Combine(folder,"active.txt");
        using(var next=Startup())Swap(next);
    }
    void Swap(Asset next){
        Bitmap old=Picture,sky=Panorama;
        Picture=next.picture;Panorama=next.panorama;Label=next.label;Riverside=next.riverside;
        next.picture=next.panorama=null;
        if(old!=null)old.Dispose();
        if(sky!=null)sky.Dispose();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        if(Picture!=null)Picture.Dispose();
        if(Panorama!=null)Panorama.Dispose();
        Picture=Panorama=null;
    }
    static void CheckLocal(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("背景文件和背景目录不能使用链接。");
    }
    static bool Png(string name){
        string ext=Path.GetExtension(name).ToLowerInvariant();
        if(ext==".png")return true;
        if(ext==".jpg"||ext==".jpeg")return false;
        throw new InvalidDataException("背景仅支持 JPG、JPEG 和 PNG 格式。");
    }
    static bool SimpleName(string name){
        if(name.Length==0||name.Length>255||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0
            ||name!=Path.GetFileName(name)||name[0]=='.')return false;
        string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if(stem=="CON"||stem=="PRN"||stem=="NUL"||stem=="AUX"||stem=="CONIN$"||stem=="CONOUT$")return false;
        if(stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&
           "0123456789¹²³".IndexOf(stem[3])>=0)return false;
        return true;
    }
    Asset Startup(){
        // Missing, corrupt or renamed backgrounds must never prevent display startup.
        // Only the literal "auto" (or no descriptor) enables drop-in discovery.
        try{
            string choice="auto";
            if(Directory.Exists(folder))CheckLocal(folder);
            if(File.Exists(descriptor)){
                CheckLocal(descriptor);
                using(var f=File.OpenRead(descriptor)){
                    if(f.Length>1024)throw new InvalidDataException();
                    using(var reader=new StreamReader(f,new UTF8Encoding(false,true),true))
                        choice=reader.ReadToEnd().Trim();
                }
            }
            if(choice==DeskId||choice==LoungeId){
                return ReadRiverside(choice==LoungeId);
            }else if(String.Equals(choice,"auto",StringComparison.OrdinalIgnoreCase)){
                foreach(string file in new[]{"room_360.jpg","background.jpg","background.png"}){
                    Asset found=TryFile(Path.Combine(root,file));
                    if(found!=null)return found;
                }
            }else if(!String.Equals(choice,"builtin",StringComparison.OrdinalIgnoreCase)&&SimpleName(choice)){
                Asset found=TryFile(Path.Combine(folder,choice));
                if(found!=null)return found;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidDataException){}
        return BuiltIn();
    }
    static Asset TryFile(string path){
        try{
            if(!File.Exists(path))return null;
            CheckLocal(path);
            using(var stream=File.OpenRead(path))return Read(stream,Png(path),false);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
        return null;
    }
    Asset ReadRiverside(bool lounge){
        string path=Path.Combine(folder,"Riverside");
        CheckLocal(path);
        Asset a=TryFile(Path.Combine(path,lounge?"living_space.jpg":"empty_desk.jpg"));
        if(a==null || a.panorama==null || a.panorama.Width!=4096 || a.panorama.Height!=2048){
            if(a!=null)a.Dispose();
            throw new InvalidDataException("江畔夜读全景图缺失或损坏，原背景已保留。");
        }
        a.riverside=lounge?2:1;
        a.label=lounge?"江畔夜读 · 客厅":"江畔夜读 · 书桌";
        return a;
    }
    public void SelectRiverside(bool lounge){
        if(disposed)throw new ObjectDisposedException("BackgroundLibrary");
        if(Riverside==(lounge?2:1))return;
        EnsureFolder();
        using(var a=ReadRiverside(lounge))Choose(lounge?LoungeId:DeskId,a);
    }
    static Asset BuiltIn(){
        var assembly=typeof(BackgroundLibrary).Assembly;
        using(Stream s=assembly.GetManifestResourceStream("NightRoom")){
            if(s!=null)return Read(s,true,true);
        }
        // Allow source-only diagnostic builds with the test binary in a sibling folder.
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        string file=Path.Combine(dir,"Source","NightRoom.png");
        if(!File.Exists(file))file=Path.Combine(dir,"..","Source","NightRoom.png");
        using(var stream=File.OpenRead(file))return Read(stream,true,true);
    }
    void EnsureFolder(){
        Directory.CreateDirectory(folder);
        CheckLocal(folder);
        if(File.Exists(descriptor))CheckLocal(descriptor);
    }
    // A same-directory rename publishes complete files only. Cleanup only targets
    // the temporary file this call successfully created, never a prior selection.
    void Publish(string path,Stream source,bool replace){
        string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        bool ours=false;
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                ours=true;
                source.CopyTo(f);
                f.Flush(true);
            }
            if(replace&&File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            ours=false;
        }finally{
            if(ours)try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    void Choose(string name,Asset next){
        using(var s=new MemoryStream(Encoding.UTF8.GetBytes(name+Environment.NewLine)))
            Publish(descriptor,s,true);
        Swap(next);
    }
    public void Import(string fullpath){
        if(disposed)throw new ObjectDisposedException("BackgroundLibrary");
        if(String.IsNullOrWhiteSpace(fullpath))throw new ArgumentException("请选择本机的 JPG 或 PNG 文件。");
        try{
            string path=Path.GetFullPath(fullpath);
            bool png=Png(path);
            using(var f=File.OpenRead(path))
            using(var next=Read(f,png,false)){
                EnsureFolder();
                string name=Guid.NewGuid().ToString("N")+Path.GetExtension(path).ToLowerInvariant();
                f.Position=0;
                Publish(Path.Combine(folder,name),f,false);
                Choose(name,next);
            }
        }catch(UnauthorizedAccessException ex){throw new IOException("无法读取图片或写入 Backgrounds 文件夹，请检查权限。",ex);}
        catch(IOException ex){throw new IOException("无法导入背景，请检查图片路径、磁盘空间和 Backgrounds 文件夹。",ex);}
    }
    public void Reset(){
        if(disposed)throw new ObjectDisposedException("BackgroundLibrary");
        try{
            using(var next=BuiltIn()){
                EnsureFolder();
                Choose("builtin",next);
            }
        }catch(UnauthorizedAccessException ex){throw new IOException("无法写入 Backgrounds 文件夹，请检查权限。",ex);}
        catch(IOException ex){throw new IOException("无法保存内置背景选项，请检查 Backgrounds 文件夹。",ex);}
    }

    // Reject oversized images before asking GDI+ to allocate their decoded pixels.
    static int Next(Stream s){
        int b=s.ReadByte();
        if(b<0)throw new InvalidDataException(InvalidImage);
        return b;
    }
    static int Short(Stream s){return (Next(s)<<8)|Next(s);}
    static int Long(Stream s){return (Short(s)<<16)|Short(s);}
    static void Dimensions(int w,int h){
        if(w<1||h<1)throw new InvalidDataException(InvalidImage);
        if(w>Limit||h>Limit)throw new InvalidDataException("图片过大，宽度和高度均不能超过 8192 像素。");
    }
    static void CheckHeader(Stream s,bool png){
        if(png){
            if(Long(s)!=unchecked((int)0x89504e47)||Long(s)!=0x0d0a1a0a||Long(s)!=13||Long(s)!=0x49484452)
                throw new InvalidDataException(InvalidImage);
            Dimensions(Long(s),Long(s));
            return;
        }
        if(Short(s)!=0xffd8)throw new InvalidDataException(InvalidImage);
        while(Next(s)==255){
            int marker=Next(s);
            while(marker==255)marker=Next(s);
            if(marker==0xda||marker==0xd9)break;
            if(marker==1||(marker>=0xd0&&marker<=0xd7))continue;
            int len=Short(s);
            if(len<2)break;
            if(marker>=0xc0&&marker<=0xcf&&marker!=0xc4&&marker!=0xc8&&marker!=0xcc){
                if(len<8)break;
                Next(s);
                int height=Short(s);
                Dimensions(Short(s),height);
                return;
            }
            s.Seek(len-2,SeekOrigin.Current);
        }
        throw new InvalidDataException(InvalidImage);
    }
    static Asset Read(Stream s,bool png,bool builtin){
        CheckHeader(s,png);
        s.Position=0;
        var result=new Asset();
        try{
            using(var image=Image.FromStream(s,false,true)){
                if(image.RawFormat.Guid!=(png?ImageFormat.Png:ImageFormat.Jpeg).Guid)
                    throw new InvalidDataException(InvalidImage);
                Dimensions(image.Width,image.Height);
                if(Array.IndexOf(image.PropertyIdList,0x112)>=0){
                    byte[] o=image.GetPropertyItem(0x112).Value;
                    if(o!=null&&o.Length>=2&&o[0]>=2&&o[0]<=8){
                        var rotation=new[]{0,0,4,2,6,5,1,7,3};
                        image.RotateFlip((RotateFlipType)rotation[o[0]]);
                    }
                }
                bool pano=!builtin&&image.Width>=1024&&image.Width==2*image.Height;
                if(pano){
                    int w=Math.Min(4096,image.Width);
                    result.panorama=Cover(image,w,w/2);
                    result.picture=Front(result.panorama);
                }else result.picture=Cover(image,W,H);
                result.label=builtin?"内置夜景":pano?"自定义全景":"自定义图片";
            }
            return result;
        }catch(Exception ex){
            result.Dispose();
            if(ex is InvalidDataException)throw;
            throw new InvalidDataException(InvalidImage,ex);
        }
    }
    static Bitmap Cover(Image source,int w,int h){
        var dest=new Bitmap(w,h,Format);
        try{
            double scale=Math.Min((double)source.Width/w,(double)source.Height/h);
            float sw=(float)(w*scale),sh=(float)(h*scale);
            using(var g=Graphics.FromImage(dest))
            using(var attr=new ImageAttributes()){
                g.Clear(Color.FromArgb(13,17,25));
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source,new Rectangle(0,0,w,h),(source.Width-sw)/2,(source.Height-sh)/2,sw,sh,GraphicsUnit.Pixel,attr);
            }
            return dest;
        }catch{dest.Dispose();throw;}
    }
    static int Mix(int a,int b,int f){
        unchecked{
            int rb=((a&0xff00ff)*(256-f)+(b&0xff00ff)*f)>>8;
            int g=((a&0xff00)*(256-f)+(b&0xff00)*f)>>8;
            return (int)0xff000000|(rb&0xff00ff)|(g&0xff00);
        }
    }
    // The centre of an equirectangular map faces forward. Trace each pixel's
    // camera ray into longitude/latitude rather than cropping a curved image.
    static Bitmap Front(Bitmap sky){
        int w=sky.Width,h=sky.Height;
        var pixels=new int[w*h];
        var data=sky.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,Format);
        try{Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}
        finally{sky.UnlockBits(data);}
        double k=Math.Tan(36*Math.PI/180)*2/W;
        var inv=new double[W];
        var ix=new int[W];var fx=new int[W];
        for(int x=0;x<W;x++){
            double a=(x+.5-W*.5)*k,u=(.5+Math.Atan(a)/(2*Math.PI))*w-.5;
            ix[x]=(int)u;fx[x]=(int)((u-ix[x])*256);
            inv[x]=k/Math.Sqrt(1+a*a);
        }
        var front=new int[W*H];
        Parallel.For(0,H,delegate(int y){
            double dy=y+.5-H*.5;
            for(int x=0;x<W;x++){
                double v=(.5+Math.Atan(dy*inv[x])/Math.PI)*h-.5;
                int iy=(int)v,f=(int)((v-iy)*256),i=iy*w+ix[x];
                front[y*W+x]=Mix(Mix(pixels[i],pixels[i+1],fx[x]),
                                  Mix(pixels[i+w],pixels[i+w+1],fx[x]),f);
            }
        });
        var image=new Bitmap(W,H,Format);
        try{
            data=image.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,Format);
            try{Marshal.Copy(front,0,data.Scan0,front.Length);}
            finally{image.UnlockBits(data);}
            return image;
        }catch{image.Dispose();throw;}
    }
}
