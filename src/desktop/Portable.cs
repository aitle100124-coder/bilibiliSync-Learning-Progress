#if PORTABLE
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

[assembly: AssemblyTitle("学习计划")]
[assembly: AssemblyProduct("学习计划")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyCompany("Aitle")]

internal static class Portable {
    static readonly Assembly App=typeof(Portable).Assembly;
    public static readonly string Root=StoragePath(App.Location);
    internal static string StoragePath(string executable){
        return Path.Combine(Path.GetPathRoot(executable),Path.GetFileNameWithoutExtension(executable));
    }
    public static string InstanceName {
        get {
            using(var path=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Root.ToUpperInvariant())))
                return @"Local\StudyPlan-"+Digest(path);
        }
    }

    static void EnsureDirectory(string path){
        Directory.CreateDirectory(path);
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("学习计划不能使用链接目录："+path);
    }

    static string Digest(Stream input){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(input)).Replace("-","");
    }

    static void Unpack(ZipArchiveEntry entry,string expected){
        var parts=entry.FullName.Split('/');
        if(parts.Length<2 || (parts[0]!="runtime" && parts[0]!="resources"))
            throw new InvalidDataException("资源路径不正确");
        string target=Root;
        for(int i=0;i<parts.Length;i++){
            string part=parts[i];
            if(String.IsNullOrEmpty(part) || part=="." || part==".." || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new InvalidDataException("资源文件名不正确");
            target=Path.Combine(target,part);
            if(i<parts.Length-1)EnsureDirectory(target);
        }
        if(File.Exists(target)){
            using(var file=File.OpenRead(target))
                if(file.Length==entry.Length && Digest(file)==expected)return;
        }
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var input=entry.Open())
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                input.CopyTo(output);
                output.Position=0;
                if(Digest(output)!=expected)throw new InvalidDataException("资源校验失败，请重新复制完整的 EXE 文件。");
            }
            if(File.Exists(target))File.Replace(temp,target,null);
            else File.Move(temp,target);
        }finally{
            if(File.Exists(temp))File.Delete(temp);
        }
    }

    public static void Prepare(){
        if(!Environment.Is64BitOperatingSystem)throw new PlatformNotSupportedException("需要 64 位 Windows 系统。");
        try{PrepareStorage();}
        catch(UnauthorizedAccessException ex){
            throw new IOException("无法写入 "+Root+"。请检查目录权限，或把学习计划移到根目录可写的盘。",ex);
        }
    }

    static void PrepareStorage(){
        // A drive root can grant other Windows accounts write access by default.
        if(!Directory.Exists(Root) && !Root.StartsWith(@"\\") &&
            new DriveInfo(Path.GetPathRoot(Root)).DriveFormat=="NTFS"){
            var acl=new DirectorySecurity();
            acl.SetAccessRuleProtection(true,false);
            using(var identity=WindowsIdentity.GetCurrent()){
                foreach(var sid in new[]{identity.User,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})
                    acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            }
            Directory.CreateDirectory(Root,acl);
        }
        EnsureDirectory(Root);
        string marker=Path.Combine(Root,".study-plan");
        if(!File.Exists(marker)){
            if(Directory.GetFileSystemEntries(Root).Length>0)
                throw new IOException(Root+" 已被其他文件占用。请先检查该目录，或将程序移到其他盘。");
            File.WriteAllText(marker,"学习计划");
        }
        EnsureDirectory(Path.Combine(Root,"data"));
        using(var archive=new ZipArchive(App.GetManifestResourceStream("payload.zip"),ZipArchiveMode.Read))
        using(var hashes=new StreamReader(App.GetManifestResourceStream("payload.sha256"))){
            foreach(var entry in archive.Entries)Unpack(entry,hashes.ReadLine());
        }
    }
}
#endif
