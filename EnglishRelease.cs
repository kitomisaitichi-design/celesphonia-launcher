using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;

// One immutable generation: never combine a newer manifest with an older dictionary.
// Loose managed files can be incomplete after extraction. User overrides stay separate.
public static class EnglishRelease {
    static readonly Lazy<Dictionary<string,byte[]>> bundled=new Lazy<Dictionary<string,byte[]>>(Load);
    public static string Hash(byte[] b){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static Dictionary<string,byte[]> Load(){
        var result=new Dictionary<string,byte[]>();
        using(var stream=typeof(EnglishRelease).Assembly.GetManifestResourceStream("Celesphonia.EnglishRelease.zip")){
            if(stream==null)throw new IOException("This launcher build has no bundled English release. Extract the complete current launcher ZIP.");
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))foreach(var entry in zip.Entries){
                using(var input=entry.Open())using(var output=new MemoryStream()){input.CopyTo(output);result.Add(entry.FullName,output.ToArray());}
            }
        }
        var manifest=Store.Json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(result["release.json"]));
        var files=manifest["files"] as Dictionary<string,object>;
        if(Convert.ToInt32(manifest["format"])!=1||files==null||!files.ContainsKey("EnglishRuntime.js"))throw new IOException("Invalid bundled English release.");
        object spliceObject;
        if(manifest.TryGetValue("splices",out spliceObject))
            RestoreDictionaryBytes(result,files,spliceObject);
        // Identical pack files share one embedded byte array. Public packs keep
        // their complete historical layout and every logical hash stays strict.
        object aliasObject;
        if(manifest.TryGetValue("aliases",out aliasObject)){
            var aliases=aliasObject as Dictionary<string,object>;
            if(aliases==null)throw new IOException("Invalid bundled English aliases.");
            foreach(var alias in aliases){
                string source=Convert.ToString(alias.Value);
                if(result.ContainsKey(alias.Key)||!files.ContainsKey(alias.Key)||!files.ContainsKey(source)||
                   aliases.ContainsKey(source)||!result.ContainsKey(source)||!Object.Equals(files[alias.Key],files[source]))
                    throw new IOException("Invalid bundled English alias: "+alias.Key);
                result.Add(alias.Key,result[source]);
            }
        }
        var packs=files.Keys.Where(x=>x.StartsWith("English/")&&x.EndsWith("/manifest.json")&&
            !x.StartsWith("English/ImageLocalization/",StringComparison.Ordinal))
            .Select(x=>x.Split('/')[1]).ToArray();
        var pictures=files.Keys.Where(x=>x.StartsWith("English/ImageLocalization/",StringComparison.Ordinal)).ToArray();
        if(packs.Length==0||files.Count!=1+3*packs.Length+pictures.Length||
           packs.Any(id=>new[]{"manifest.json","dictionary.json","catalog.json"}.Any(name=>!files.ContainsKey("English/"+id+"/"+name)))||
           pictures.Length>0&&!files.ContainsKey("English/ImageLocalization/manifest.json"))
            throw new IOException("Incomplete bundled English release.");
        foreach(var file in files)if(!result.ContainsKey(file.Key)||Hash(result[file.Key])!=Convert.ToString(file.Value))throw new IOException("Bundled English release failed integrity verification: "+file.Key);
        return result;
    }
    static void RestoreDictionaryBytes(Dictionary<string,byte[]> data,Dictionary<string,object> files,object value){
        var splices=value as System.Collections.IList;
        if(splices==null)throw new IOException("Invalid bundled dictionary splices.");
        var restored=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in splices){
            var splice=entry as Dictionary<string,object>;
            if(splice==null)throw new IOException("Invalid bundled dictionary splice.");
            string file=Convert.ToString(splice["file"]),source=Convert.ToString(splice["base"]);
            int prefix=Convert.ToInt32(splice["prefix"]),suffix=Convert.ToInt32(splice["suffix"]);
            byte[] basis,middle;
            if(file==source||!file.StartsWith("English/",StringComparison.Ordinal)||
               !file.EndsWith("/dictionary.json",StringComparison.Ordinal)||
               !source.StartsWith("English/",StringComparison.Ordinal)||
               !source.EndsWith("/dictionary.json",StringComparison.Ordinal)||
               !files.ContainsKey(file)||!files.ContainsKey(source)||
               !data.TryGetValue(file,out middle)||!data.TryGetValue(source,out basis)||
               prefix<0||suffix<0||(long)prefix+suffix>basis.Length||
               (long)prefix+suffix+middle.Length>32*1024*1024||
               !restored.Add(file)||Hash(basis)!=Convert.ToString(files[source]))
                throw new IOException("Invalid shared dictionary bytes: "+file);
            var complete=new byte[prefix+middle.Length+suffix];
            Buffer.BlockCopy(basis,0,complete,0,prefix);
            Buffer.BlockCopy(middle,0,complete,prefix,middle.Length);
            Buffer.BlockCopy(basis,basis.Length-suffix,complete,prefix+middle.Length,suffix);
            data[file]=complete; // Load verifies the completed bytes against the manifest.
        }
    }
    public static byte[] Read(string id,string name){return bundled.Value["English/"+id+"/"+name];}
    public static byte[] Runtime(){return bundled.Value["EnglishRuntime.js"];}
    public static List<string> VersionIds(){return bundled.Value.Keys.Where(x=>x.StartsWith("English/")&&x.EndsWith("/manifest.json")&&!x.StartsWith("English/ImageLocalization/",StringComparison.Ordinal)).Select(x=>x.Split('/')[1]).ToList();}
    public static byte[] ArtManifest(){byte[] result;return bundled.Value.TryGetValue("English/ImageLocalization/manifest.json",out result)?result:null;}
    public static byte[] Art(string name){
        if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[\p{L}\p{N}_-]+\.png$"))
            throw new IOException("Unsupported localized picture name.");
        return bundled.Value["English/ImageLocalization/"+name];
    }
    public static List<string> LooseProblems(string id){
        var result=new List<string>();
        foreach(var name in new[]{"manifest.json","dictionary.json","catalog.json"}){
            string file=Store.Child(Store.Home,Path.Combine("English",id,name));
            if(!File.Exists(file)){result.Add("Missing: "+file);continue;}
            try{if(Store.Hash(file)!=Hash(Read(id,name)))result.Add("Different release or changed: "+file);}catch(IOException){result.Add("Unreadable: "+file);}
        }
        return result;
    }
    public static object Report(){
        var rows=new List<object>();
        foreach(string id in bundled.Value.Keys.Where(x=>x.StartsWith("English/")&&x.EndsWith("/manifest.json")&&
            !x.StartsWith("English/ImageLocalization/",StringComparison.Ordinal))
            .Select(x=>x.Split('/')[1]).OrderBy(x=>x)){
            var pack=Store.Json.Deserialize<EnglishManifest>(Encoding.UTF8.GetString(Read(id,"manifest.json")));
            if(Hash(Read(id,"dictionary.json"))!=pack.DictionaryHash||Hash(Read(id,"catalog.json"))!=pack.CatalogHash)throw new IOException("Bundled manifest does not match its pack: "+id);
            rows.Add(new{version=id,dictionaryHash=pack.DictionaryHash,catalogHash=pack.CatalogHash,availableTexts=pack.TranslatedTexts,looseProblems=LooseProblems(id)});
        }
        return new{status="PASS",packSource="verified embedded release",runtimeHash=Hash(Runtime()),variants=rows};
    }
}
