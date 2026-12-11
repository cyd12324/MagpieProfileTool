using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MagpieProfileTool {
    public static class PortableFiles {
        public static void Write(string path, string text) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public static void MigratePins(string root, string path) {
            string target = Storage.StatePath(root, path);
            if (File.Exists(target)) return;
            string parent = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar));
            string old = new[]{"MagpieProfileToolV5", "MagpieProfileToolV4", "MagpieProfileToolV3", "MagpieProfileToolV2", "MagpieProfileTool"}
                .Select(name => Storage.StatePath(Path.Combine(parent, name), path))
                .FirstOrDefault(file => !String.Equals(file, target, StringComparison.OrdinalIgnoreCase) && File.Exists(file));
            if (old == null) return;
            var parsed = ConfigDocument.Json().DeserializeObject(File.ReadAllText(old, Encoding.UTF8)) as Dictionary<string, object>;
            if (parsed == null || !parsed.ContainsKey("pins") || !(parsed["pins"] is object[])) throw new InvalidDataException("旧版固定记录损坏，未自动迁移。");
            Write(target, File.ReadAllText(old, Encoding.UTF8));
        }
        public static string Hash(string path) { return File.Exists(path) ? ConfigDocument.Digest(File.ReadAllBytes(path)) : "missing"; }
    }
    public sealed class AppearanceOptions {
        public string Theme = "Light", Background = "", Fit = "Fill", Density = "Standard";
        public double ImageOpacity = 1.0, ShadeOpacity = 0.20, ListOpacity = 0.30;
        public void UseWallpaperDefaults(){Fit="Fill";ImageOpacity=1.0;ShadeOpacity=0.20;ListOpacity=0.30;}
        public AppearanceOptions Clone(){return (AppearanceOptions)MemberwiseClone();}
        static double Clamp(double value,double fallback,double min){return Double.IsNaN(value)||Double.IsInfinity(value)?fallback:Math.Max(min,Math.Min(1,value));}
        public void Normalize(){
            if(Theme!="Light"&&Theme!="Dark"&&Theme!="System")Theme="Light";
            if(Fit!="Fill"&&Fit!="Fit"&&Fit!="Center")Fit="Fill";
            if(Density!="Standard"&&Density!="Compact")Density="Standard";
            Background=Background??"";ImageOpacity=Clamp(ImageOpacity,1,0);ShadeOpacity=Clamp(ShadeOpacity,0.20,0);ListOpacity=Clamp(ListOpacity,0.30,0);
        }
    }
    public sealed class Preferences {
        public string Exe = "", Config = "";
        public double Width = 1140, Height = 780;
        public int PageSize = 20;
        public AppearanceOptions Appearance = new AppearanceOptions();
        public int AppearanceVersion = 6;
        public static bool ValidPageSize(int size) { return size == 10 || size == 20 || size == 50 || size == 100; }
        public static Preferences Read(string root) {
            string path = Path.Combine(root, "settings.json");
            if (!File.Exists(path)) return new Preferences();
            string text=File.ReadAllText(path, Encoding.UTF8);
            var p = ConfigDocument.Json().Deserialize<Preferences>(text) ?? new Preferences();
            var fields=ConfigDocument.Json().DeserializeObject(text) as Dictionary<string,object>;
            if (!String.IsNullOrEmpty(p.Exe) && !Path.IsPathRooted(p.Exe)) p.Exe = Path.GetFullPath(Path.Combine(root, p.Exe));
            if (!String.IsNullOrEmpty(p.Config) && !Path.IsPathRooted(p.Config)) p.Config = Path.GetFullPath(Path.Combine(root, p.Config));
            p.Width = Math.Max(880, Math.Min(2200, p.Width)); p.Height = Math.Max(580, Math.Min(1500, p.Height));
            if (!ValidPageSize(p.PageSize)) p.PageSize = 20;
            p.Appearance=p.Appearance??new AppearanceOptions();p.Appearance.Normalize();
            // Only legacy files use the V5 opacity defaults. Once saved by V6,
            // every user-selected value (including zero or fully opaque) survives.
            if(fields!=null&&!fields.ContainsKey("AppearanceVersion")&&!String.IsNullOrEmpty(p.Appearance.Background))p.Appearance.UseWallpaperDefaults();
            p.AppearanceVersion=6;
            if(!String.IsNullOrEmpty(p.Appearance.Background)&&!Path.IsPathRooted(p.Appearance.Background))p.Appearance.Background=Path.GetFullPath(Path.Combine(root,p.Appearance.Background));
            return p;
        }
        public static Preferences ReadWithLegacy(string root){
            if(File.Exists(Path.Combine(root,"settings.json")))return Read(root);
            string parent=Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar));
            string legacy=new[]{"MagpieProfileToolV5","MagpieProfileToolV4","MagpieProfileToolV3","MagpieProfileToolV2","MagpieProfileTool"}.Select(n=>Path.Combine(parent,n)).FirstOrDefault(d=>File.Exists(Path.Combine(d,"settings.json")));
            return Read(legacy??root);
        }
        static string PortablePath(string root, string path) {
            if (String.IsNullOrEmpty(path)) return "";
            var baseUri = new Uri(Path.GetFullPath(root).TrimEnd('\\') + "\\");
            var uri = new Uri(Path.GetFullPath(path));
            if (baseUri.IsBaseOf(uri)) return Uri.UnescapeDataString(baseUri.MakeRelativeUri(uri).ToString()).Replace('/', '\\');
            return path;
        }
        public void Save(string root) {
            var appearance=(Appearance??new AppearanceOptions()).Clone();appearance.Normalize();appearance.Background=PortablePath(root,appearance.Background);
            PortableFiles.Write(Path.Combine(root, "settings.json"), ConfigDocument.Json().Serialize(new Preferences {
                Exe = PortablePath(root, Exe), Config = PortablePath(root, Config), Width = Width, Height = Height, PageSize = PageSize, Appearance = appearance
            }));
        }
    }
    public sealed class ChangeSummary {
        public int Added, Removed; public bool Changed;
        public List<string> NewKeys = new List<string>();
    }
    public sealed class EditSession {
        public readonly string Root;
        public ConfigDocument Document { get; private set; }
        public Layout Current { get; private set; }
        HashSet<string> savedPins;
        string pinHash;
        readonly Stack<Layout> undo = new Stack<Layout>(), redo = new Stack<Layout>();
        public EditSession(string root, string path) {
            Root = root; PortableFiles.MigratePins(root, path); Reload(path);
        }
        public bool Dirty { get { return !Current.Order.SequenceEqual(Document.Entries.Skip(1).Select(p => p.Key)) || !Current.Pins.SetEquals(savedPins); } }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        void Reload(string path) {
            var doc = ConfigDocument.Read(path); var model = Storage.LoadLayout(Root, doc);
            Document = doc; Current = model; savedPins = new HashSet<string>(model.Pins);
            pinHash = PortableFiles.Hash(Storage.StatePath(Root, doc.FilePath)); undo.Clear(); redo.Clear();
        }
        public void Discard() { Reload(Document.FilePath); }
        public bool Edit(Action<Layout> action) {
            var old = Current.Clone();
            try { action(Current); Current.Merge(Document); }
            catch { Current = old; throw; }
            if (Same(old, Current)) return false;
            undo.Push(old); redo.Clear(); return true;
        }
        static bool Same(Layout a, Layout b) { return a.Order.SequenceEqual(b.Order) && a.Pins.SetEquals(b.Pins) && a.Deleted.SetEquals(b.Deleted); }
        public void Undo() {
            if (undo.Count == 0) return; redo.Push(Current.Clone()); Current = undo.Pop(); Current.Merge(Document);
        }
        public void Redo() {
            if (redo.Count == 0) return; undo.Push(Current.Clone()); Current = redo.Pop(); Current.Merge(Document);
        }
        public ChangeSummary Sync(ConfigDocument latest) {
            if (!String.Equals(latest.FilePath, Document.FilePath, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("配置路径不匹配。");
            string currentPinHash = PortableFiles.Hash(Storage.StatePath(Root, Document.FilePath));
            if (latest.Hash == Document.Hash && currentPinHash == pinHash) return new ChangeSummary();
            bool dirty = Dirty;
            var oldKeys = new HashSet<string>(Document.Entries.Skip(1).Select(p => p.Key));
            var newKeys = new HashSet<string>(latest.Entries.Skip(1).Select(p => p.Key));
            var result = new ChangeSummary {Changed = true, Added = newKeys.Except(oldKeys).Count(), Removed = oldKeys.Except(newKeys).Count(), NewKeys = newKeys.Except(oldKeys).ToList()};
            // A deletion observed on disk completes that intent, including in history.
            // Re-creating the same application later must be treated as a new addition.
            foreach (var snapshot in undo.Concat(redo)) snapshot.Deleted.IntersectWith(newKeys);
            if (!dirty) {
                Current = Storage.LoadLayout(Root, latest); savedPins = new HashSet<string>(Current.Pins); pinHash = currentPinHash;
            } else Current.Merge(latest);
            Document = latest;
            savedPins.IntersectWith(newKeys);
            return result;
        }
        public void CheckPinsUnchanged() {
            if (PortableFiles.Hash(Storage.StatePath(Root, Document.FilePath)) != pinHash)
                throw new IOException("另一个整理窗口修改了固定记录。请先放弃本窗口更改并重新读取，避免覆盖另一窗口的结果。");
        }
        public string Save(Func<bool> guard) {
            CheckPinsUnchanged();
            var latest = ConfigDocument.Read(Document.FilePath); Sync(latest); CheckPinsUnchanged();
            string backup = Storage.SaveChecked(Root, latest, Current.Clone(), guard);
            Reload(latest.FilePath); return backup;
        }
        public void RestoreOrder(string backupPath) {
            var backup = ConfigDocument.Read(backupPath);
            var restored = new Layout {Order = backup.Entries.Skip(1).Select(p => p.Key).ToList()};
            if (File.Exists(backupPath + ".pins")) {
                var obj = ConfigDocument.Json().DeserializeObject(File.ReadAllText(backupPath + ".pins", Encoding.UTF8)) as Dictionary<string, object>;
                if (obj == null || !obj.ContainsKey("pins") || !(obj["pins"] is object[])) throw new InvalidDataException("备份的固定记录无效。");
                foreach (var key in (object[])obj["pins"]) if (key is string) restored.Pins.Add((string)key);
            }
            restored.Merge(Document);
            Edit(l => {l.Order = restored.Order; l.Pins = restored.Pins;});
        }
    }
}
