using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// Run only with a copied launcher in an isolated directory containing this marker.
public static class RecoveryFixture {
    static void Require(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }
    static void ExpectIO(Action action, string message) {
        try { action(); } catch (IOException) { return; }
        throw new Exception(message);
    }
    static void Put(string path, string value) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, value);
    }
    static string Read(string path) { return File.ReadAllText(path); }
    static void SettingsRecovery() {
        string good = Store.Json.Serialize(new Settings { Profiles = new List<Profile>(), SelectedId = "synthetic" });
        Put(Store.Config, "{broken");
        Put(Store.Config + ".previous", good);
        using (File.Open(Store.Config, FileMode.Open, FileAccess.Read, FileShare.None))
            ExpectIO(Store.RecoverSettings, "Locked settings should fail without replacing the file.");
        Require(Read(Store.Config) == "{broken" && Read(Store.Config + ".previous") == good, "Lock damaged settings or backup.");
        Store.RecoverSettings();
        Store.RecoverSettings();
        Require(Read(Store.Config) == good && Read(Store.Config + ".previous") == good, "Settings did not recover idempotently.");
        Require(Directory.GetFiles(Store.Home, "profiles.json.damaged-*").Length == 1, "Damaged settings were not preserved once.");
        Console.WriteLine("PASS settings lock, malformed recovery and repeat");
    }
    static void SaveRecovery() {
        string source = Path.Combine(Store.Home, "synthetic-source"), dest = Path.Combine(Store.Home, "synthetic-destination");
        Put(Path.Combine(source, "slot1.rpgsave"), "new1");
        Put(Path.Combine(source, "slot2.rpgsave"), "new2");
        string[] slots = Store.SaveFiles(source).Select(Path.GetFileName).ToArray();
        foreach (string slot in slots) Put(Path.Combine(dest, slot), "old-" + slot);
        string sentinel = Path.Combine(dest, "unrelated.txt");
        Put(sentinel, "keep");
        var profile = new Profile { Id = "fixture", Name = "Fixture", SavePath = dest };
        using (File.Open(Path.Combine(dest, slots[1]), FileMode.Open, FileAccess.Read, FileShare.Read))
            ExpectIO(() => Store.ReplaceSaves(source, profile), "Locked second slot should fail.");
        foreach (string slot in slots) Require(Read(Path.Combine(dest, slot)) == "old-" + slot, "Rollback failed for " + slot);
        Require(Read(sentinel) == "keep", "Rollback changed unrelated file.");
        Store.ReplaceSaves(source, profile);
        Store.RecoverSaves(dest);
        foreach (string slot in slots) Require(Read(Path.Combine(dest, slot)) == Read(Path.Combine(source, slot)), "Retry failed for " + slot);
        Require(Read(sentinel) == "keep", "Retry changed unrelated file.");
        Console.WriteLine("PASS locked second save, rollback, retry and sentinel");
    }
    static void PendingUpdate() {
        string home = Store.Home, root = Path.Combine(home, "Staging", "LauncherUpdates");
        string journal = Path.Combine(root, "pending.json");
        string[] names = { "README.txt", "EnglishRuntime.js" };
        var targets = new Dictionary<string, string>();
        foreach (string name in names) {
            Put(Path.Combine(home, name), "old-" + name);
            string next = Path.Combine(home, "synthetic-payload", name);
            Put(next, "new-" + name);
            targets.Add(name, Store.Hash(next));
        }
        var assembly = typeof(Store).Assembly;
        var batch = assembly.GetType("FileBatch", true);
        var prepare = batch.GetMethod("Prepare", BindingFlags.Static | BindingFlags.NonPublic);
        var recover = typeof(LauncherUpdate).GetMethod("RecoverPending", BindingFlags.Static | BindingFlags.NonPublic);
        Require(prepare != null && recover != null, "Recovery methods missing.");
        prepare.Invoke(null, new object[] { home, journal, root, "candidate/rollback", targets, false });
        Require(File.Exists(journal), "Prepare did not persist the journal.");
        Put(Path.Combine(home, names[0]), "new-" + names[0]);
        recover.Invoke(null, new object[] { home });
        recover.Invoke(null, new object[] { home });
        foreach (string name in names) Require(Read(Path.Combine(home, name)) == "old-" + name, "Pending recovery failed for " + name);
        Require(!File.Exists(journal), "Recovered journal remains.");
        Console.WriteLine("PASS partial launcher update recovery and repeat");
    }
    static void ControlBranch() {
        string sourceRoot = Path.Combine(Store.Home, "synthetic-game");
        var source = new Profile { Id = "branch-source", Name = "Source", Root = sourceRoot, SavePath = Path.Combine(sourceRoot, "save") };
        var target = new Profile { Id = "branch-target", Name = "Target", Root = sourceRoot, SavePath = Path.Combine(Store.Home, "target-save") };
        string from = Path.Combine(Store.Home, "Control Sessions", source.Id), to = Path.Combine(Store.Home, "Control Sessions", target.Id);
        Put(Path.Combine(from, "seed.json"), Store.Json.Serialize(new { source = source.SavePath }));
        Put(Path.Combine(from, "save", "slot1.rpgsave"), "branch-save");
        Put(Path.Combine(from, "panel-settings.json"), "branch-preferences");
        RuntimeSupport.CarryForward(source, target, true);
        Require(Read(Path.Combine(to, "save", "slot1.rpgsave")) == "branch-save", "Control saves not carried.");
        Require(Read(Path.Combine(to, "panel-settings.json")) == "branch-preferences", "Control preferences not carried.");
        Put(Path.Combine(to, "save", "slot1.rpgsave"), "target-edit");
        ExpectIO(() => RuntimeSupport.CarryForward(source, target, true), "Existing control session should be preserved.");
        Require(Read(Path.Combine(from, "save", "slot1.rpgsave")) == "branch-save" && Read(Path.Combine(to, "save", "slot1.rpgsave")) == "target-edit", "Control branches were not independent.");
        Console.WriteLine("PASS control session carry and repeat protection");
    }
    public static int Main() {
        try {
            Require(File.Exists(Path.Combine(Store.Home, "disposable-recovery-fixture.marker")), "Refusing to run outside isolated fixture directory.");
            SettingsRecovery();
            SaveRecovery();
            PendingUpdate();
            ControlBranch();
            Console.WriteLine("PASS recovery fixture");
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
