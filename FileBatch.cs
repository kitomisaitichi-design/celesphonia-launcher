using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

// A durable list of intended replacements. Only launcher assets or individual
// game saves may be restored. Never trust an absolute path from a journal.
internal sealed class FileBatch {
    public sealed class Change {
        public string Name, Before, After;
    }
    public string Backup;
    public List<Change> Changes=new List<Change>();

    static string Digest(string path) {
        try { return Store.Hash(path); }
        catch(FileNotFoundException) { return null; }
        catch(DirectoryNotFoundException) { return null; }
    }

    static string Resolve(string root,string name) {
        var file=Store.Child(root,name.Replace('/',Path.DirectorySeparatorChar));
        var end=Path.GetFullPath(root).TrimEnd('\\','/');
        for(string p=file;p!=null&&!String.Equals(p,end,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p)) {
            if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("A linked path cannot be replaced: "+name);
        }
        return file;
    }

    static void Replace(string source,string dest,string before,string after) {
        if(after==null) {
            if(Digest(dest)!=before)throw new IOException("File changed during replacement: "+Path.GetFileName(dest));
            File.Delete(dest);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        string temp=dest+".tmp-"+Guid.NewGuid().ToString("N").Substring(0,12);
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var input=File.OpenRead(source)) { input.CopyTo(output); output.Flush(true); }
            if(Digest(temp)!=after||Digest(dest)!=before)throw new IOException("File changed during replacement: "+Path.GetFileName(dest));
            if(before!=null)File.Replace(temp,dest,null);else File.Move(temp,dest);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }

    // For saves an independently verified backup already exists. For updates
    // copy only changed files. A retried stage may reuse an identical backup.
    internal static FileBatch Prepare(string root,string journal,string backupRoot,string backup,
            IEnumerable<KeyValuePair<string,string>> targets,bool saves) {
        if(File.Exists(journal))throw new IOException("Another replacement is pending recovery.");
        var batch=new FileBatch{Backup=backup};
        var originals=Resolve(backupRoot,backup);
        foreach(var item in targets) {
            string dest=Resolve(root,item.Key),saved=Resolve(originals,item.Key);
            string before=Digest(dest);
            if(saves && before!=Digest(saved))throw new IOException("Saves changed after backup. Please retry.");
            if(before==item.Value)continue;
            if(before!=null) {
                var prior=Digest(saved);
                if(prior==null&&!saves)Replace(dest,saved,null,before);
                if(Digest(saved)!=before)throw new IOException("Backup differs from the original: "+item.Key);
            }
            batch.Changes.Add(new Change{Name=item.Key,Before=before,After=item.Value});
        }
        if(batch.Changes.Count==0)return batch;
        Directory.CreateDirectory(Path.GetDirectoryName(journal));
        string temp=journal+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            byte[] bytes=Encoding.UTF8.GetBytes(Store.Json.Serialize(batch));
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            File.Move(temp,journal);
        } finally { if(File.Exists(temp))File.Delete(temp); }
        return batch;
    }

    internal void Commit(string root,string journal,string source) {
        if(Changes.Count==0)return;
        foreach(var item in Changes) {
            string dest=Resolve(root,item.Name);
            Replace(Resolve(source,item.Name),dest,item.Before,item.After);
            if(Digest(dest)!=item.After)throw new IOException("Installed file differs: "+item.Name);
        }
        File.Delete(journal);
    }

    internal static void Recover(string root,string journal,string backupRoot,bool saves,bool forceRollback=false) {
        if(!File.Exists(journal))return;
        var b=Store.Json.Deserialize<FileBatch>(File.ReadAllText(journal,Encoding.UTF8));
        if(b==null||string.IsNullOrEmpty(b.Backup)||b.Changes==null||b.Changes.Count==0||
           Path.IsPathRooted(b.Backup)||b.Backup.Split('\\','/').Any(x=>x==""||x=="."||x==".."))
            throw new IOException("Invalid recovery record. Backups preserved.");
        var originals=Resolve(backupRoot,b.Backup);
        foreach(var item in b.Changes) {
            if(item==null||string.IsNullOrEmpty(item.Name)||(item.Before==null&&item.After==null))
                throw new IOException("Invalid recovery entry.");
            if(saves) {
                if(Path.GetFileName(item.Name)!=item.Name||!Store.IsSave(item.Name))
                    throw new IOException("Invalid save recovery path.");
            } else LauncherUpdate.SafeRelative(item.Name);
        }
        // Power loss after the last rename but before journal removal.
        if(!forceRollback&&b.Changes.All(x=>Digest(Resolve(root,x.Name))==x.After)) {
            File.Delete(journal);
            return;
        }
        var errors=new List<string>();
        foreach(var item in b.Changes.AsEnumerable().Reverse())try {
            var dest=Resolve(root,item.Name);
            string current=Digest(dest);
            if(current==item.Before)continue;
            if(current!=item.After)throw new IOException("File changed outside the launcher. Preserved both copies.");
            Replace(Resolve(originals,item.Name),dest,current,item.Before);
            if(Digest(dest)!=item.Before)throw new IOException("Restored file differs.");
        } catch(Exception e) { errors.Add(item.Name+" — "+e.Message); }
        if(errors.Count>0)throw new IOException("Recovery incomplete. Close the game and retry. Backups kept at "+originals+"\r\n"+string.Join("\r\n",errors));
        File.Delete(journal);
    }
}
