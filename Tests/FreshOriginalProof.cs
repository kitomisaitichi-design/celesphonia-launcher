using System;
using System.IO;
using System.Collections.Generic;
using System.Text;

// Isolated fixture for the fresh-original verifier. No game archive or
// installed profile is opened. Compile with the launcher sources and select
// /main:FreshOriginalProof.
public static class FreshOriginalProof {
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    static void ExpectFailure(Action action,string message){
        try{action();}catch(IOException){return;}
        throw new Exception(message);
    }
    static void Write(string root,string relative,string content){
        string path=Store.Child(root,relative.Replace('/','\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path,content,new UTF8Encoding(false));
    }
    static void CheckLayout(string root,bool www){
        Directory.CreateDirectory(root);
        string prefix=www?"www/":"";
        Write(root,"package.json","{\"main\":\""+prefix+"index.html\"}");
        Write(root,"Game.exe","engine");
        Write(root,prefix+"index.html","<html><head></head><body></body></html>");
        Write(root,prefix+"data/System.json","{}");
        Write(root,prefix+"img/test.png","original image");
        Write(root,prefix+"ManualTransFile.json","original translation export");
        var files=new List<MixedNativeFile>();
        foreach(string path in new[]{"package.json","Game.exe",prefix+"index.html",prefix+"data/System.json",
                                     prefix+"img/test.png",prefix+"ManualTransFile.json"}){
            string actual=Store.Child(root,path.Replace('/','\\'));
            files.Add(new MixedNativeFile{Path=path,Size=new FileInfo(actual).Length,Hash=Store.Hash(actual)});
        }
        UniversalSupport.VerifyOriginalInventory(root,files,false);
        Write(root,prefix+"ManualTransFile.json","user edited export");
        UniversalSupport.VerifyOriginalInventory(root,files,false);
        Write(root,prefix+"img/test.png","corrupt image");
        ExpectFailure(()=>UniversalSupport.VerifyOriginalInventory(root,files,false),"Corrupt asset was accepted.");
        UniversalSupport.VerifyOriginalInventory(root,files,true);
        File.Delete(Store.Child(root,(prefix+"data/System.json").Replace('/','\\')));
        ExpectFailure(()=>UniversalSupport.VerifyOriginalInventory(root,files,true),"Missing launch dependency was accepted.");
        var unsafeFile=new MixedNativeFile{Path="../outside",Size=0,Hash=new string('0',64)};
        ExpectFailure(()=>UniversalSupport.VerifyOriginalInventory(root,new[]{unsafeFile},false),"Traversal was accepted.");
    }
    public static int Main(){
        string root=Path.Combine(Path.GetTempPath(),"CphFreshProof-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            CheckLayout(Path.Combine(root,"root-layout"),false);
            CheckLayout(Path.Combine(root,"www-layout"),true);
            Console.WriteLine("Fresh original verification passed for root and www layouts.");
            return 0;
        }finally{if(Directory.Exists(root))ExtendedSafeCleanup.RemoveTreeSafely(root);}
    }
}
