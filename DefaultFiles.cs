using System;
using System.IO;
using BepInEx;
internal static class DefaultFiles {
    static void Copy(string resource,string path) {
        if(File.Exists(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using(Stream input=typeof(DefaultFiles).Assembly.GetManifestResourceStream(resource)) {
            if(input==null) throw new IOException("Missing embedded resource: "+resource);
            using(FileStream output=new FileStream(path,FileMode.CreateNew)) {
                byte[] buffer=new byte[4096]; int n;
                while((n=input.Read(buffer,0,buffer.Length))>0) output.Write(buffer,0,n);
            }
        }
        UnityEngine.Debug.Log("Headmod defaults: Created "+path);
    }
    internal static void Install() {
        foreach(string name in new string[]{"EvaanCompatibility.mapping.txt","EvaanCompatibility.mouth_limits.txt","EvaanCompatibility.tongue_limits.txt","EvaanCompatibility.native_patterns.txt"}) Copy(name,Path.Combine(Paths.ConfigPath,name));
        string folder=Path.Combine(Paths.BepInExRootPath,"StudioFaceAnimator");
        Copy("manual.mapping.txt",Path.Combine(folder,"mapping.txt"));
        Copy("manual.cues.txt",Path.Combine(folder,"cues.txt"));
    }
}
