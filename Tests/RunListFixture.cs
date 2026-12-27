using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

public static class RunListFixture {
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static void Check(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }
    static LocalRun MakeRun(string id, string root) {
        return new LocalRun {
            Id = id, Name = id, Root = root, GameKey = LocalTranslation.GameKey(root),
            Language = "fr", Scope = new[] { "Dialogue" }, State = "Paused",
            Updated = DateTime.UtcNow.ToString("o")
        };
    }
    static void WriteRun(LocalRun run) {
        Directory.CreateDirectory(LocalTranslation.RunFolder(run.Id));
        File.WriteAllText(LocalTranslation.RunFile(run.Id, "run.json"), LocalTranslation.Json.Serialize(run), Utf8);
    }
    public static int Main() {
        string parent = Path.GetFullPath(Path.GetTempPath());
        string temp = Path.Combine(parent, "celesphonia-run-list-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try {
            // Redirect before invoking any run or journal operations.
            string home = Path.Combine(temp, "home");
            typeof(LocalTranslation).GetField("Home", BindingFlags.Public | BindingFlags.Static).SetValue(null, home);
            Check(LocalTranslation.Home == home, "Temporary home was not installed.");
            string root = Path.Combine(temp, "game");
            Directory.CreateDirectory(root);
            var healthy = MakeRun(new string('a', 32), root);
            var locked = MakeRun(new string('b', 32), root);
            var corrupt = MakeRun(new string('c', 32), root);
            WriteRun(healthy); WriteRun(locked); WriteRun(corrupt);
            string corruptFile = LocalTranslation.RunFile(corrupt.Id, "run.json");
            File.WriteAllText(corruptFile, "{broken", Utf8);
            int unavailable;
            using (var lease = new FileStream(LocalTranslation.RunFile(locked.Id, "run.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                var rows = LocalTranslation.Runs(root, out unavailable);
                Check(rows.Count == 1 && rows[0].Id == healthy.Id && unavailable == 2,
                    "Locked and corrupt runs must be unavailable while the healthy run remains visible.");
            }
            var recovered = LocalTranslation.Runs(root, out unavailable);
            Check(recovered.Count == 2 && recovered.Any(r => r.Id == locked.Id) && unavailable == 1,
                "Unlocked run did not recover independently.");
            WriteRun(corrupt);
            recovered = LocalTranslation.Runs(root, out unavailable);
            Check(recovered.Count == 3 && unavailable == 0, "Repaired metadata did not recover.");

            string journal = LocalTranslation.RunFile(healthy.Id, "results.jsonl");
            var row = new LocalResult {
                Key = "one", Source = @"\C[2]%1 gains 100", Target = @"\C[2]%1 gagne 100",
                Category = "Dialogue"
            };
            string valid = LocalTranslation.Json.Serialize(row);
            File.WriteAllText(journal, valid, Utf8);
            LocalTranslation.RepairJournal(healthy.Id);
            Check(File.ReadAllText(journal, Utf8) == valid + "\n", "Complete valid tail was not retained.");
            string tail = "{\"Key\":\"interrupted";
            File.AppendAllText(journal, tail, Utf8);
            LocalTranslation.RepairJournal(healthy.Id);
            Check(File.ReadAllText(journal, Utf8) == valid + "\n", "Partial tail damaged the valid record.");
            Check(File.ReadAllText(LocalTranslation.RunFile(healthy.Id, "interrupted-tail.txt"), Utf8) == tail,
                "Partial tail was not preserved.");
            Check(LocalTranslation.Results(healthy.Id)["one"].Target == row.Target, "Valid control and number were lost.");
            Console.WriteLine("PASS: isolated run-list lock, corruption, recovery and journal repair");
            return 0;
        } finally {
            string resolved = Path.GetFullPath(temp);
            Check(Path.GetDirectoryName(resolved).Equals(parent.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(resolved).StartsWith("celesphonia-run-list-", StringComparison.Ordinal),
                "Refusing cleanup outside the isolated temporary directory.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
        }
    }
}
