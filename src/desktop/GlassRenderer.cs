// Native OpenGL host for bilalgursen/liquid-glass's unmodified fragment shader bodies.
// The two .frag resources only change the GLSL platform header from ES 3.0 to desktop 3.3.
// Copyright and MIT license are shipped in resources/LICENSE-Liquid-Glass.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class GlassFrame {
    public readonly Dictionary<string,double[]> Values=new Dictionary<string,double[]>();
    public int Program;
    public double Width,Height,Density=1;
    public GlassFrame Set(string name,params double[] values){Values[name]=values;return this;}
    public static GlassFrame Engine(double width,double height,double density,double unit,double x,double y,double hx,double hy,double radius){
        var f=new GlassFrame{Width=width,Height=height,Density=density};
        double r=Math.Max(0,Math.Min(radius,Math.Min(hx,hy)-.5))/unit;
        f.Set("uSize",Math.Round(width*density),Math.Round(height*density)).Set("uCenter",x/unit,y/unit)
         .Set("uHalf",Math.Max(hx/unit,.5),Math.Max(hy/unit,.5)).Set("uUnit",unit*density)
         .Set("uDevicePx",1/(unit*density)).Set("uCssPx",1/unit).Set("uRadius",r)
         .Set("uCorners",r,r,r,r).Set("uFieldRadius",r).Set("uFieldCorners",r,r,r,r)
         .Set("uRoom",0,0).Set("uBodyX",0).Set("uDrop",0,0,0).Set("uDropCount",0)
         .Set("uBlob",0,0,0,0).Set("uBlobShape",0,0).Set("uBlobNeck",0,0).Set("uBlobFade",0,.5)
         .Set("uBlobMat",0,0,1.6,.35).Set("uBlobLine",0,0,0,1).Set("uBlobLook",1,1,1,1)
         .Set("uBevel",50.4).Set("uBand",0).Set("uTextured",0).Set("uRefract",0).Set("uMag",0).Set("uDisp",0)
         .Set("uBlurCenter",0).Set("uBlurEdge",0).Set("uBlurShift",Math.Log(Math.Max(unit*density/2.27,.001),2))
         .Set("uFrost",0).Set("uFrostBlur",0).Set("uFrostMix",1).Set("uFrostEdge",1).Set("uBackSkip",0)
         .Set("uFrostPass",0,0,0,0).Set("uRadial",0,0).Set("uBezel",0,0,1,0).Set("uBezelShine",0)
         .Set("uRim",.55).Set("uCaustic",.08).Set("uInner",.1).Set("uTopRefl",.3).Set("uTopBase",.02)
         .Set("uRimWidth",1).Set("uFresnel",.02).Set("uShadow",.066).Set("uShadowSoft",20.4)
         .Set("uShadowOffset",11).Set("uShadowFlush",0).Set("uSurface",1,1,1).Set("uColor",1,1,1)
         .Set("uBorder",0,0,0).Set("uBorderWidth",0).Set("uBorderAlpha",0).Set("uOutline",0,0,0,0).Set("uOutlineWidth",0)
         .Set("uEdgeClear",.2).Set("uSaturation",1).Set("uBendCurve",1.6).Set("uEdgeBand",.35)
         .Set("uAroundBox",0,0,width/unit,height/unit).Set("uAroundScale",unit*density).Set("uReach",0)
         .Set("uMirror",0,0,.58*Math.Min(hx,hy)/unit,.65).Set("uSeen",.25,.35,.4,1.8)
         .Set("uSoft",0).Set("uBounce",.6,0).Set("uFall",1).Set("uUnder",.08,.24)
         .Set("uLightDir",0,-1).Set("uLightMix",0).Set("uGlow",0,0,1,0).Set("uGlowHalo",0,0).Set("uGlowBlob",1)
         .Set("uLight",0,0,1,0).Set("uNearCount",0).Set("uNearFade",1);
        return f;
    }
    public static GlassFrame Control(double width,double height,double density,double unit,double x,double y,double hx,double hy,double radius){
        return new GlassFrame{Width=width,Height=height,Density=density,Program=1}
         .Set("uSize",Math.Round(width*density),Math.Round(height*density)).Set("uUnit",unit*density)
         .Set("uDevicePx",1/(unit*density)).Set("uCenter",x,y).Set("uHalf",hx,hy).Set("uRadius",radius)
         .Set("uStretch",1,1).Set("uShift",0,0).Set("uBevel",62).Set("uRefract",37).Set("uMag",0).Set("uDisp",.12)
         .Set("uBlurC",.35).Set("uBlurE",2.2).Set("uBlurShift",Math.Log(Math.Max(unit*density/2.27,.001),2))
         .Set("uSurface",1,1,1).Set("uTopRefl",.3).Set("uFrostCenter",249/255.0,250/255.0,252/255.0)
         .Set("uFrostEdge",226/255.0,228/255.0,233/255.0).Set("uFrost",0).Set("uInner",.1)
         .Set("uLightDir",0,-1).Set("uLightMix",0).Set("uRim",.55).Set("uCaustic",.08).Set("uLight",0,0,1,0)
         .Set("uLensOn",1).Set("uFgHide",0).Set("uShSoft",34).Set("uShOff",22).Set("uShOp",.12);
    }
}

internal sealed class GlassPicture : IDisposable {
    readonly Image image;
    internal readonly uint[] Textures=new uint[3];
    internal readonly BitmapSource[] Sources=new BitmapSource[3];
    WriteableBitmap bitmap;
    internal byte[] Pixels;
    bool disposed;
    public GlassPicture(Image target){image=target;}
    public bool Draw(GlassFrame frame,BitmapSource back=null,BitmapSource front=null,BitmapSource around=null){
        if(disposed)return false;
        var renderer=GlassRenderer.Shared;
        if(renderer==null)return false;
        int w=Math.Max(2,(int)Math.Round(frame.Width*frame.Density));
        int h=Math.Max(2,(int)Math.Round(frame.Height*frame.Density));
        if(bitmap==null || bitmap.PixelWidth!=w || bitmap.PixelHeight!=h){
            bitmap=new WriteableBitmap(w,h,96*frame.Density,96*frame.Density,PixelFormats.Pbgra32,null);
            Pixels=new byte[w*h*4];image.Source=bitmap;
        }
        try{
            renderer.Draw(this,frame,back,front,around,w,h);
            bitmap.WritePixels(new Int32Rect(0,0,w,h),Pixels,w*4,0);
            return true;
        }catch(Exception ex){GlassRenderer.Failure=ex.Message;return false;}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        var renderer=GlassRenderer.Existing;
        if(renderer!=null)renderer.Free(Textures);
        Array.Clear(Sources,0,Sources.Length);
        image.Source=null;bitmap=null;Pixels=null;
    }
}

internal sealed class GlassRenderer : IDisposable {
    static GlassRenderer shared;
    static bool attempted;
    public static string Failure="";
    public static string Driver="";
    public static GlassRenderer Existing {get{return shared;}}
    public static GlassRenderer Shared {get{
        if(!attempted){attempted=true;try{shared=new GlassRenderer();}catch(Exception ex){Failure=ex.Message;}}
        return shared;
    }}
    public static void Shutdown(){if(shared!=null){shared.Dispose();shared=null;}attempted=false;}
    IntPtr hwnd,dc,rc;
    readonly uint[] programs=new uint[2];
    readonly Dictionary<string,int>[] locations={new Dictionary<string,int>(),new Dictionary<string,int>()};
    readonly Dictionary<string,int> offsets=new Dictionary<string,int>();
    float[] block;
    uint uniformBuffer,fbo,output,blank;
    int allocatedW,allocatedH;
    bool disposed;

    T Load<T>(string name) where T:class {
        IntPtr p=Native.wglGetProcAddress(name);
        if(p==IntPtr.Zero || p==new IntPtr(1) || p==new IntPtr(2) || p==new IntPtr(3) || p==new IntPtr(-1))
            throw new NotSupportedException("OpenGL 3.3 is required ("+name+")");
        return Marshal.GetDelegateForFunctionPointer(p,typeof(T)) as T;
    }
    delegate uint CreateShader(uint type);
    delegate void ShaderSource(uint shader,int count,IntPtr source,IntPtr lengths);
    delegate void ShaderOp(uint shader);
    delegate void ShaderInfo(uint shader,uint pname,out int value);
    delegate void InfoLog(uint shader,int size,out int length,StringBuilder log);
    delegate uint CreateProgram();
    delegate void AttachShader(uint program,uint shader);
    delegate int UniformLocation(uint program,string name);
    delegate void Uniform1i(int loc,int value);
    delegate void Uniform1f(int loc,float a);
    delegate void Uniform2f(int loc,float a,float b);
    delegate void Uniform3f(int loc,float a,float b,float c);
    delegate void Uniform4f(int loc,float a,float b,float c,float d);
    delegate void ActiveTexture(uint slot);
    delegate void Generate(uint target);
    delegate void GenObjects(int count,out uint value);
    delegate void BindObject(uint target,uint value);
    delegate void FrameTexture(uint target,uint attachment,uint textureTarget,uint texture,int level);
    delegate uint CheckFramebuffer(uint target);
    delegate void DeleteObjects(int count,ref uint value);
    delegate uint BlockIndex(uint program,string name);
    delegate void BlockBinding(uint program,uint index,uint binding);
    delegate void BlockInfo(uint program,uint index,uint pname,out int value);
    delegate void UniformIndices(uint program,int count,IntPtr names,out uint index);
    delegate void UniformOffsets(uint program,int count,ref uint index,uint pname,out int offset);
    delegate void BindBufferBase(uint target,uint index,uint buffer);
    delegate void BufferData(uint target,IntPtr size,IntPtr data,uint usage);
    delegate void BufferSubData(uint target,IntPtr offset,IntPtr size,float[] data);
    CreateShader createShader;ShaderSource shaderSource;ShaderOp compileShader,linkProgram,useProgram,deleteShader,deleteProgram;
    ShaderInfo getShader,getProgram;InfoLog shaderLog,programLog;CreateProgram createProgram;AttachShader attachShader;
    UniformLocation uniformLocation;Uniform1i uniform1i;Uniform1f uniform1f;Uniform2f uniform2f;Uniform3f uniform3f;Uniform4f uniform4f;
    ActiveTexture activeTexture;Generate generateMipmap;GenObjects genFramebuffers,genBuffers;BindObject bindFramebuffer,bindBuffer;
    FrameTexture framebufferTexture;CheckFramebuffer checkFramebuffer;DeleteObjects deleteFramebuffers,deleteBuffers;
    BlockIndex blockIndex;BlockBinding blockBinding;BlockInfo blockInfo;UniformIndices uniformIndices;UniformOffsets uniformOffsets;
    BindBufferBase bindBufferBase;BufferData bufferData;BufferSubData bufferSubData;

    GlassRenderer(){
        try{
            hwnd=Native.CreateWindowEx(0,"STATIC","学习计划 glass renderer",0,0,0,1,1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(hwnd==IntPtr.Zero)throw new InvalidOperationException("Cannot create the glass drawing surface");
            dc=Native.GetDC(hwnd);
            var p=new Native.PixelFormat{Size=(short)Marshal.SizeOf(typeof(Native.PixelFormat)),Version=1,Flags=0x24,Color=32,Alpha=8};
            if(!Native.SetPixelFormat(dc,Native.ChoosePixelFormat(dc,ref p),ref p))throw new InvalidOperationException("Cannot set OpenGL pixel format");
            rc=Native.wglCreateContext(dc);
            if(rc==IntPtr.Zero || !Native.wglMakeCurrent(dc,rc))throw new InvalidOperationException("Cannot create OpenGL context");
            Driver=Marshal.PtrToStringAnsi(Native.glGetString(0x1F02))+" / "+Marshal.PtrToStringAnsi(Native.glGetString(0x1F01));
            createShader=Load<CreateShader>("glCreateShader");shaderSource=Load<ShaderSource>("glShaderSource");compileShader=Load<ShaderOp>("glCompileShader");
            getShader=Load<ShaderInfo>("glGetShaderiv");shaderLog=Load<InfoLog>("glGetShaderInfoLog");deleteShader=Load<ShaderOp>("glDeleteShader");
            createProgram=Load<CreateProgram>("glCreateProgram");attachShader=Load<AttachShader>("glAttachShader");linkProgram=Load<ShaderOp>("glLinkProgram");
            getProgram=Load<ShaderInfo>("glGetProgramiv");programLog=Load<InfoLog>("glGetProgramInfoLog");useProgram=Load<ShaderOp>("glUseProgram");deleteProgram=Load<ShaderOp>("glDeleteProgram");
            uniformLocation=Load<UniformLocation>("glGetUniformLocation");uniform1i=Load<Uniform1i>("glUniform1i");uniform1f=Load<Uniform1f>("glUniform1f");
            uniform2f=Load<Uniform2f>("glUniform2f");uniform3f=Load<Uniform3f>("glUniform3f");uniform4f=Load<Uniform4f>("glUniform4f");
            activeTexture=Load<ActiveTexture>("glActiveTexture");generateMipmap=Load<Generate>("glGenerateMipmap");
            genFramebuffers=Load<GenObjects>("glGenFramebuffers");bindFramebuffer=Load<BindObject>("glBindFramebuffer");framebufferTexture=Load<FrameTexture>("glFramebufferTexture2D");
            checkFramebuffer=Load<CheckFramebuffer>("glCheckFramebufferStatus");deleteFramebuffers=Load<DeleteObjects>("glDeleteFramebuffers");
            genBuffers=Load<GenObjects>("glGenBuffers");bindBuffer=Load<BindObject>("glBindBuffer");deleteBuffers=Load<DeleteObjects>("glDeleteBuffers");
            blockIndex=Load<BlockIndex>("glGetUniformBlockIndex");blockBinding=Load<BlockBinding>("glUniformBlockBinding");blockInfo=Load<BlockInfo>("glGetActiveUniformBlockiv");
            uniformIndices=Load<UniformIndices>("glGetUniformIndices");uniformOffsets=Load<UniformOffsets>("glGetActiveUniformsiv");
            bindBufferBase=Load<BindBufferBase>("glBindBufferBase");bufferData=Load<BufferData>("glBufferData");bufferSubData=Load<BufferSubData>("glBufferSubData");
            for(int i=0;i<2;i++){
                string fragment;
                using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(i==0?"LiquidGlass.frag":"LiquidControls.frag"))
                using(var reader=new StreamReader(s))fragment=reader.ReadToEnd();
                string vertex="#version 330 core\nout vec2 vUv;\nvoid main(){vec2 q=vec2((gl_VertexID<<1)&2,gl_VertexID&2);vUv=q;gl_Position=vec4(q*2.0-1.0,0,1);}";
                uint vs=Compile(0x8B31,vertex),fs=Compile(0x8B30,fragment);
                programs[i]=createProgram();attachShader(programs[i],vs);attachShader(programs[i],fs);linkProgram(programs[i]);
                int ok;getProgram(programs[i],0x8B82,out ok);deleteShader(vs);deleteShader(fs);
                if(ok==0){var log=new StringBuilder(16000);int len;programLog(programs[i],log.Capacity,out len,log);throw new InvalidOperationException(log.ToString());}
                useProgram(programs[i]);uniform1i(Location(i,"uBack"),0);uniform1i(Location(i,"uFront"),1);
                if(i==0){uniform1i(Location(i,"uAround"),2);uniform1i(Location(i,"uFrostPic"),3);}
            }
            uint lens=blockIndex(programs[1],"Lens");
            if(lens==uint.MaxValue)throw new NotSupportedException("Missing OpenGL Lens block");
            blockBinding(programs[1],lens,0);
            int bytes;blockInfo(programs[1],lens,0x8A40,out bytes);block=new float[bytes/4];
            foreach(string name in new[]{"uSize","uUnit","uCenter","uStretch","uHalf","uRadius","uBevel","uRefract","uShift","uMag","uDisp","uBlurC","uBlurE","uBlurShift","uSurface","uTopRefl","uFrostCenter","uFrostEdge","uFrost","uInner","uLightDir","uLightMix","uDevicePx","uRim","uCaustic","uLight","uLensOn","uFgHide","uShSoft","uShOff","uShOp"}){
                IntPtr str=Marshal.StringToHGlobalAnsi(name),ptr=Marshal.AllocHGlobal(IntPtr.Size);
                try{
                    Marshal.WriteIntPtr(ptr,str);uint index;uniformIndices(programs[1],1,ptr,out index);
                    if(index==uint.MaxValue)throw new NotSupportedException("Missing OpenGL uniform "+name);
                    int offset;uniformOffsets(programs[1],1,ref index,0x8A3B,out offset);
                    if(offset<0 || offset>=bytes || offset%4!=0)throw new NotSupportedException("Invalid OpenGL uniform "+name);
                    offsets[name]=offset/4;
                }
                finally{Marshal.FreeHGlobal(ptr);Marshal.FreeHGlobal(str);}
            }
            genBuffers(1,out uniformBuffer);bindBufferBase(0x8A11,0,uniformBuffer);bufferData(0x8A11,new IntPtr(bytes),IntPtr.Zero,0x88E8);
            genFramebuffers(1,out fbo);Native.glGenTextures(1,out output);Native.glGenTextures(1,out blank);
            activeTexture(0x84C0);Native.glBindTexture(0x0DE1,blank);SetTexture(false);
            Native.glTexImage2D(0x0DE1,0,0x8058,1,1,0,0x80E1,0x1401,new byte[4]);
            Native.glDisable(0x0BE2);Native.glDisable(0x0B71);Native.glDisable(0x0BD0); // no blend, depth or dithering
        }catch{Dispose();throw;}
        finally{Native.wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
    }
    uint Compile(uint type,string source){
        uint shader=createShader(type);
        IntPtr str=Marshal.StringToHGlobalAnsi(source),ptr=Marshal.AllocHGlobal(IntPtr.Size);
        try{Marshal.WriteIntPtr(ptr,str);shaderSource(shader,1,ptr,IntPtr.Zero);}
        finally{Marshal.FreeHGlobal(ptr);Marshal.FreeHGlobal(str);}
        compileShader(shader);
        int ok;getShader(shader,0x8B81,out ok);
        if(ok==0){var log=new StringBuilder(16000);int len;shaderLog(shader,log.Capacity,out len,log);deleteShader(shader);throw new InvalidOperationException(log.ToString());}
        return shader;
    }
    int Location(int program,string name){int loc;if(!locations[program].TryGetValue(name,out loc)){loc=uniformLocation(programs[program],name);locations[program][name]=loc;}return loc;}
    void SetTexture(bool mip){
        Native.glTexParameteri(0x0DE1,0x2801,mip?0x2703:0x2601);Native.glTexParameteri(0x0DE1,0x2800,0x2601);
        Native.glTexParameteri(0x0DE1,0x2802,0x812F);Native.glTexParameteri(0x0DE1,0x2803,0x812F);
    }
    void Texture(GlassPicture view,int slot,BitmapSource source){
        activeTexture((uint)(0x84C0+slot));
        if(source==null){Native.glBindTexture(0x0DE1,blank);return;}
        if(view.Textures[slot]==0)Native.glGenTextures(1,out view.Textures[slot]);
        Native.glBindTexture(0x0DE1,view.Textures[slot]);
        if(ReferenceEquals(source,view.Sources[slot]))return;
        if(source.Format!=PixelFormats.Pbgra32)source=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        int stride=source.PixelWidth*4;var top=new byte[stride*source.PixelHeight];var bottom=new byte[top.Length];
        source.CopyPixels(top,stride,0);
        for(int y=0;y<source.PixelHeight;y++)Buffer.BlockCopy(top,y*stride,bottom,(source.PixelHeight-1-y)*stride,stride);
        SetTexture(slot!=1);Native.glTexImage2D(0x0DE1,0,0x8058,source.PixelWidth,source.PixelHeight,0,0x80E1,0x1401,bottom);
        if(slot!=1)generateMipmap(0x0DE1);
        view.Sources[slot]=source;
    }
    public void Draw(GlassPicture view,GlassFrame f,BitmapSource back,BitmapSource front,BitmapSource around,int w,int h){
        if(disposed)throw new ObjectDisposedException("GlassRenderer");
        if(!Native.wglMakeCurrent(dc,rc))throw new InvalidOperationException("Failed to activate OpenGL renderer");
        try{
            bindFramebuffer(0x8D40,fbo);
            if(w>allocatedW || h>allocatedH){
                allocatedW=Math.Max(w,allocatedW);allocatedH=Math.Max(h,allocatedH);
                activeTexture(0x84C0+4);Native.glBindTexture(0x0DE1,output);SetTexture(false);
                Native.glTexImage2D(0x0DE1,0,0x8058,allocatedW,allocatedH,0,0x80E1,0x1401,null);
                framebufferTexture(0x8D40,0x8CE0,0x0DE1,output,0);
                if(checkFramebuffer(0x8D40)!=0x8CD5)throw new InvalidOperationException("Incomplete OpenGL framebuffer");
            }
            useProgram(programs[f.Program]);
            Texture(view,0,back);Texture(view,1,front);Texture(view,2,around);
            activeTexture(0x84C0+3);Native.glBindTexture(0x0DE1,blank);
            if(f.Program==1)Array.Clear(block,0,block.Length);
            foreach(var pair in f.Values){
                var v=pair.Value;
                if(f.Program==1){int at;if(offsets.TryGetValue(pair.Key,out at))for(int j=0;j<v.Length;j++)block[at+j]=(float)v[j];continue;}
                int loc=Location(0,pair.Key);if(loc<0)continue;
                switch(v.Length){case 1:uniform1f(loc,(float)v[0]);break;case 2:uniform2f(loc,(float)v[0],(float)v[1]);break;case 3:uniform3f(loc,(float)v[0],(float)v[1],(float)v[2]);break;case 4:uniform4f(loc,(float)v[0],(float)v[1],(float)v[2],(float)v[3]);break;}
            }
            if(f.Program==1){bindBufferBase(0x8A11,0,uniformBuffer);bufferSubData(0x8A11,IntPtr.Zero,new IntPtr(block.Length*4),block);}
            Native.glViewport(0,0,w,h);Native.glDrawArrays(0x0004,0,3);
            Native.glReadPixels(0,0,w,h,0x80E1,0x1401,view.Pixels);
            uint error=Native.glGetError();
            if(error!=0)throw new InvalidOperationException("OpenGL draw error 0x"+error.ToString("X"));
            int stride=w*4;var row=new byte[stride];
            for(int y=0;y<h/2;y++){int a=y*stride,b=(h-1-y)*stride;Buffer.BlockCopy(view.Pixels,a,row,0,stride);Buffer.BlockCopy(view.Pixels,b,view.Pixels,a,stride);Buffer.BlockCopy(row,0,view.Pixels,b,stride);}
        }finally{Native.wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
    }
    public void Free(uint[] textures){
        if(disposed)return;
        if(!Native.wglMakeCurrent(dc,rc))return;
        try{foreach(uint tex in textures)if(tex!=0){uint t=tex;Native.glDeleteTextures(1,ref t);}}
        finally{Native.wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);}
        Array.Clear(textures,0,textures.Length);
    }
    public void Dispose(){
        if(disposed)return;disposed=true;
        if(rc!=IntPtr.Zero){
            Native.wglMakeCurrent(dc,rc);
            foreach(uint p in programs)if(p!=0 && deleteProgram!=null)deleteProgram(p);
            if(uniformBuffer!=0)deleteBuffers(1,ref uniformBuffer);
            if(fbo!=0)deleteFramebuffers(1,ref fbo);
            if(output!=0)Native.glDeleteTextures(1,ref output);
            if(blank!=0)Native.glDeleteTextures(1,ref blank);
            Native.wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);Native.wglDeleteContext(rc);rc=IntPtr.Zero;
        }
        if(dc!=IntPtr.Zero){Native.ReleaseDC(hwnd,dc);dc=IntPtr.Zero;}
        if(hwnd!=IntPtr.Zero){Native.DestroyWindow(hwnd);hwnd=IntPtr.Zero;}
    }
    static class Native {
        [StructLayout(LayoutKind.Sequential)] internal struct PixelFormat {
            public short Size,Version;public uint Flags;public byte Pixel,Color,R,Rs,G,Gs,B,Bs,Alpha,As,Accum,Ar,Ag,Ab,Aa,Depth,Stencil,Aux,Layer,Reserved;public uint Mask,Visible,Damage;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr CreateWindowEx(int ex,string cls,string name,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("user32.dll")] internal static extern bool DestroyWindow(IntPtr h);
        [DllImport("gdi32.dll")] internal static extern int ChoosePixelFormat(IntPtr dc,ref PixelFormat p);
        [DllImport("gdi32.dll")] internal static extern bool SetPixelFormat(IntPtr dc,int index,ref PixelFormat p);
        [DllImport("opengl32.dll")] internal static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] internal static extern bool wglMakeCurrent(IntPtr dc,IntPtr rc);
        [DllImport("opengl32.dll")] internal static extern bool wglDeleteContext(IntPtr rc);
        [DllImport("opengl32.dll",CharSet=CharSet.Ansi)] internal static extern IntPtr wglGetProcAddress(string name);
        [DllImport("opengl32.dll")] internal static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll")] internal static extern uint glGetError();
        [DllImport("opengl32.dll")] internal static extern void glGenTextures(int count,out uint texture);
        [DllImport("opengl32.dll")] internal static extern void glDeleteTextures(int count,ref uint texture);
        [DllImport("opengl32.dll")] internal static extern void glBindTexture(uint target,uint texture);
        [DllImport("opengl32.dll")] internal static extern void glTexParameteri(uint target,uint name,int value);
        [DllImport("opengl32.dll")] internal static extern void glTexImage2D(uint target,int level,int format,int w,int h,int border,uint pixelFormat,uint type,byte[] data);
        [DllImport("opengl32.dll")] internal static extern void glDisable(uint flag);
        [DllImport("opengl32.dll")] internal static extern void glViewport(int x,int y,int w,int h);
        [DllImport("opengl32.dll")] internal static extern void glDrawArrays(uint mode,int start,int count);
        [DllImport("opengl32.dll")] internal static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,byte[] data);
    }
}

internal static class GlassSnapshot {
    public static double Density(Visual visual){
        var source=PresentationSource.FromVisual(visual);
        return source==null?1:Math.Min(2,Math.Max(1,source.CompositionTarget.TransformToDevice.M11));
    }
    public static BitmapSource Paint(double width,double height,double density,Action<DrawingContext> paint){
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())paint(dc);
        var bitmap=new RenderTargetBitmap(Math.Max(2,(int)Math.Round(width*density)),Math.Max(2,(int)Math.Round(height*density)),96*density,96*density,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
    public static BitmapSource Region(FrameworkElement element,Rect region,double density){
        return Paint(region.Width,region.Height,density,dc=>{
            var brush=new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=region,Stretch=Stretch.Fill};
            dc.DrawRectangle(brush,null,new Rect(region.Size));
        });
    }
}
