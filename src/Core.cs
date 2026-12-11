using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MagpieProfileTool {
    public sealed class ProfileEntry {
        public string Key, Name, Path, Raw;
        public bool Packaged;
    }
    // JSON values are validated, but never reserialized: profile parameters and
    // all text outside the profiles array remain byte-for-byte unchanged (UTF-8).
    public sealed class ConfigDocument {
        public string FilePath, Text, Hash;
        public bool Bom;
        public int ArrayStart, ArrayEnd;
        public List<ProfileEntry> Entries = new List<ProfileEntry>();
        public static JavaScriptSerializer Json() {
            return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 256 };
        }
        public static string Digest(byte[] data) {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
        public static ConfigDocument Read(string path) {
            byte[] bytes = File.ReadAllBytes(path);
            bool bom = bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191;
            string text = new UTF8Encoding(false, true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            var doc = Parse(text);
            doc.FilePath = System.IO.Path.GetFullPath(path); doc.Hash = Digest(bytes); doc.Bom = bom;
            return doc;
        }
        static void White(string s, ref int i) { while (i < s.Length && Char.IsWhiteSpace(s[i])) i++; }
        static int EndString(string s, int i) {
            i++;
            while (i < s.Length) { if (s[i] == '\\') i += 2; else if (s[i++] == '"') return i; }
            throw new InvalidDataException("JSON 字符串未闭合。");
        }
        static int EndValue(string s, int i) {
            if (s[i] == '"') return EndString(s, i);
            if (s[i] == '{' || s[i] == '[') {
                char close = s[i++] == '{' ? '}' : ']';
                while (i < s.Length) {
                    White(s, ref i);
                    if (s[i] == close) return i + 1;
                    if (s[i] == ',' || s[i] == ':') { i++; continue; }
                    i = EndValue(s, i);
                }
            } else {
                while (i < s.Length && !Char.IsWhiteSpace(s[i]) && ",]}:".IndexOf(s[i]) < 0) i++;
                return i;
            }
            throw new InvalidDataException("JSON 结构未闭合。");
        }
        static string Field(Dictionary<string, object> obj, string key) {
            object val; return obj.TryGetValue(key, out val) && val is string ? (string)val : "";
        }
        public static ConfigDocument Parse(string text) {
            var json = Json();
            var root = json.DeserializeObject(text) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("profiles") || !(root["profiles"] is object[]))
                throw new InvalidDataException("不兼容的配置：缺少 profiles 数组，未修改文件。");
            int i = 0, start = -1, end = -1, found = 0;
            White(text, ref i); i++;
            while (true) {
                White(text, ref i); if (text[i] == '}') break;
                int keyEnd = EndString(text, i);
                string key = json.Deserialize<string>(text.Substring(i, keyEnd - i));
                i = keyEnd; White(text, ref i); i++; White(text, ref i);
                int valueEnd = EndValue(text, i);
                if (key == "profiles") { start = i; end = valueEnd; found++; }
                i = valueEnd; White(text, ref i); if (text[i] == ',') i++;
            }
            if (found != 1) throw new InvalidDataException("profiles 键重复或缺失。");
            var result = new ConfigDocument { Text = text, ArrayStart = start, ArrayEnd = end };
            var keys = new HashSet<string>(StringComparer.Ordinal);
            i = start + 1;
            while (true) {
                White(text, ref i); if (text[i] == ']') break;
                int valueEnd = EndValue(text, i);
                string raw = text.Substring(i, valueEnd - i);
                var obj = json.DeserializeObject(raw) as Dictionary<string, object>;
                if (obj == null) throw new InvalidDataException("profiles 内含非对象项目。");
                string name = Field(obj, "name"), path = Field(obj, "pathRule"), cls = Field(obj, "classNameRule");
                string identity;
                if (result.Entries.Count == 0) {
                    if (name.Length != 0 || path.Length != 0 || cls.Length != 0)
                        throw new InvalidDataException("第一项不是默认配置，拒绝重排。");
                    identity = "__default__";
                } else {
                    object packaged;
                    if (name.Length == 0 || path.Length == 0 || cls.Length == 0 ||
                        !obj.TryGetValue("packaged", out packaged) || !(packaged is bool))
                        throw new InvalidDataException("应用配置身份字段缺失，拒绝重排。");
                    identity = json.Serialize(new object[] { packaged, path, cls });
                    if (!keys.Add(identity)) throw new InvalidDataException("存在重复应用规则，无法安全识别配置。");
                }
                result.Entries.Add(new ProfileEntry { Key = identity, Name = name, Path = path, Raw = raw,
                    Packaged = obj.ContainsKey("packaged") && obj["packaged"] is bool && (bool)obj["packaged"] });
                i = valueEnd; White(text, ref i); if (text[i] == ',') i++;
            }
            if (result.Entries.Count == 0) throw new InvalidDataException("没有默认配置，拒绝重排。");
            return result;
        }
        public string Render(IList<string> order) {
            return Render(order, new HashSet<string>(StringComparer.Ordinal));
        }
        public string Render(IList<string> order, ISet<string> deleted) {
            var apps = Entries.Skip(1).ToDictionary(p => p.Key);
            if (deleted.Any(k => !apps.ContainsKey(k)) || order.Any(deleted.Contains) ||
                order.Count + deleted.Count != apps.Count || order.Distinct().Count() != order.Count || order.Any(k => !apps.ContainsKey(k)))
                throw new InvalidDataException("排序列表、待删除项目与配置不一致，未写入文件。");
            string nl = Text.Contains("\r\n") ? "\r\n" : "\n";
            var body = new StringBuilder("[" + nl + "    " + Entries[0].Raw);
            foreach (string key in order) body.Append("," + nl + "    " + apps[key].Raw);
            return Text.Substring(0, ArrayStart) + body + nl + "  ]" + Text.Substring(ArrayEnd);
        }
        public byte[] Encode(string text) {
            byte[] body = new UTF8Encoding(false, true).GetBytes(text);
            return Bom ? new byte[] {239,187,191}.Concat(body).ToArray() : body;
        }
    }
    public sealed class Layout {
        public List<string> Order = new List<string>();
        public HashSet<string> Pins = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Deleted = new HashSet<string>(StringComparer.Ordinal);
        public Layout Clone() { return new Layout { Order = new List<string>(Order), Pins = new HashSet<string>(Pins, StringComparer.Ordinal), Deleted = new HashSet<string>(Deleted, StringComparer.Ordinal) }; }
        public void Merge(ConfigDocument doc) {
            var keys = new HashSet<string>(doc.Entries.Skip(1).Select(p => p.Key));
            Deleted.IntersectWith(keys);
            keys.ExceptWith(Deleted);
            Order = Order.Where(keys.Contains).Distinct().ToList();
            var present = new HashSet<string>(Order);
            Order.AddRange(doc.Entries.Skip(1).Select(p => p.Key).Where(k => keys.Contains(k) && !present.Contains(k)));
            Pins.IntersectWith(keys); Normalize();
        }
        public void Delete(IEnumerable<string> selection) {
            var selected = new HashSet<string>(selection, StringComparer.Ordinal);
            if (selected.Contains("__default__") || selected.Any(k => !Order.Contains(k)))
                throw new InvalidOperationException("只能删除当前列表中的应用配置；默认配置始终保留。");
            Deleted.UnionWith(selected); Order.RemoveAll(selected.Contains); Pins.ExceptWith(selected);
        }
        public void Normalize() { Order = Order.Where(Pins.Contains).Concat(Order.Where(k => !Pins.Contains(k))).ToList(); }
        public void Pin(IEnumerable<string> selection, bool pin) {
            var set = new HashSet<string>(selection);
            var chosen = Order.Where(set.Contains).ToList();
            if (pin) {
                foreach (string key in chosen) Pins.Add(key);
                Order = chosen.Concat(Order.Where(k => !set.Contains(k))).ToList();
            } else {
                foreach (string key in chosen) Pins.Remove(key);
                Order = Order.Where(Pins.Contains).Concat(chosen).Concat(Order.Where(k => !Pins.Contains(k) && !set.Contains(k))).ToList();
            }
            Normalize();
        }
        public void Step(IEnumerable<string> selection, int direction) {
            var set = new HashSet<string>(selection);
            if (direction < 0) {
                for (int i = 1; i < Order.Count; i++)
                    if (set.Contains(Order[i]) && !set.Contains(Order[i-1]) && Pins.Contains(Order[i]) == Pins.Contains(Order[i-1])) Swap(i, i-1);
            } else {
                for (int i = Order.Count - 2; i >= 0; i--)
                    if (set.Contains(Order[i]) && !set.Contains(Order[i+1]) && Pins.Contains(Order[i]) == Pins.Contains(Order[i+1])) Swap(i, i+1);
            }
        }
        void Swap(int a, int b) { string k = Order[a]; Order[a] = Order[b]; Order[b] = k; }
        public void Edge(IEnumerable<string> selection, bool first) {
            var set = new HashSet<string>(selection); var output = new List<string>();
            foreach (bool pin in new bool[] {true, false}) {
                var group = Order.Where(k => Pins.Contains(k) == pin).ToList();
                output.AddRange(first ? group.Where(set.Contains).Concat(group.Where(k => !set.Contains(k))) : group.Where(k => !set.Contains(k)).Concat(group.Where(set.Contains)));
            }
            Order = output;
        }
        public void Position(IEnumerable<string> selection, int oneBased) {
            var set = new HashSet<string>(selection); var chosen = Order.Where(set.Contains).ToList();
            if (chosen.Count == 0) return;
            bool pin = Pins.Contains(chosen[0]);
            if (chosen.Any(k => Pins.Contains(k) != pin)) throw new InvalidOperationException("指定位置时，请只选择固定项或只选择普通项。");
            var group = Order.Where(k => Pins.Contains(k) == pin && !set.Contains(k)).ToList();
            group.InsertRange(Math.Max(0, Math.Min(oneBased - 1, group.Count)), chosen);
            Order = pin ? group.Concat(Order.Where(k => !Pins.Contains(k))).ToList() : Order.Where(Pins.Contains).Concat(group).ToList();
        }
        public void Drop(IEnumerable<string> selection, string before) {
            Place(selection, before, false, before != null && Pins.Contains(before));
        }
        // The target zone controls pin state, including the gap between zones.
        public void Place(IEnumerable<string> selection, string target, bool after, bool pinnedZone) {
            var set = new HashSet<string>(selection);
            if (target != null && set.Contains(target)) return;
            if (target != null && !Order.Contains(target)) throw new InvalidOperationException("目标应用已移除，请重试。");
            var chosen = Order.Where(set.Contains).ToList();
            if (chosen.Count == 0) return;
            if (target != null && Pins.Contains(target) != pinnedZone) throw new InvalidOperationException("目标区域已变化，请重试。");
            Order.RemoveAll(set.Contains);
            foreach (var key in chosen) { if (pinnedZone) Pins.Add(key); else Pins.Remove(key); }
            int index = target == null ? (pinnedZone ? Order.Count(Pins.Contains) : Order.Count) : Order.IndexOf(target) + (after ? 1 : 0);
            Order.InsertRange(index, chosen); Normalize();
        }
        public void AbsoluteEdge(IEnumerable<string> selection, bool first) {
            var set = new HashSet<string>(selection);
            if (!first) { Place(selection, null, false, false); return; }
            var chosen = Order.Where(set.Contains).ToList();
            if (chosen.Count == 0 || chosen.Count == Order.Count) return;
            bool pinnedZone = Pins.Count > 0;
            if (pinnedZone) foreach (string key in chosen) Pins.Add(key);
            Order = chosen.Concat(Order.Where(k => !set.Contains(k))).ToList();
            Normalize();
        }
        public void Sort(ConfigDocument doc, bool descending) {
            var names = doc.Entries.Skip(1).ToDictionary(p => p.Key, p => p.Name);
            var comparer = Comparer<string>.Create(delegate(string a, string b) {
                int cmp = NaturalCompare(names[a], names[b]); return descending ? -cmp : cmp;
            });
            Order = Order.Where(Pins.Contains).Concat(Order.Where(k => !Pins.Contains(k)).OrderBy(k => k, comparer)).ToList();
        }
        public static int NaturalCompare(string a, string b) {
            var aa = Regex.Split(a, "([0-9]+)"); var bb = Regex.Split(b, "([0-9]+)");
            for (int i = 0; i < Math.Min(aa.Length, bb.Length); i++) {
                int cmp;
                if (i % 2 == 1) {
                    string x = aa[i].TrimStart('0'), y = bb[i].TrimStart('0');
                    cmp = x.Length.CompareTo(y.Length); if (cmp == 0) cmp = String.CompareOrdinal(x, y);
                } else cmp = String.Compare(aa[i], bb[i], StringComparison.CurrentCultureIgnoreCase);
                if (cmp != 0) return cmp < 0 ? -1 : 1;
            }
            return aa.Length.CompareTo(bb.Length);
        }
    }
    public static class Storage {
        public static string Scope(string config) { return ConfigDocument.Digest(Encoding.UTF8.GetBytes(Path.GetFullPath(config).ToUpperInvariant())).Substring(0, 20); }
        public static string StatePath(string toolDir, string config) { return Path.Combine(toolDir, "data", Scope(config), "pins.json"); }
        public static Layout LoadLayout(string toolDir, ConfigDocument doc) {
            var layout = new Layout(); string state = StatePath(toolDir, doc.FilePath);
            if (File.Exists(state)) {
                var data = ConfigDocument.Json().DeserializeObject(File.ReadAllText(state, Encoding.UTF8)) as Dictionary<string, object>;
                if (data == null || !data.ContainsKey("pins") || !(data["pins"] is object[])) throw new InvalidDataException("固定记录损坏，请先检查：" + state);
                foreach (object key in (object[])data["pins"]) if (key is string) layout.Pins.Add((string)key);
            }
            layout.Merge(doc); return layout;
        }
        public static bool IsRunning() {
            var processes = Process.GetProcessesByName("Magpie");
            bool running = processes.Length != 0;
            foreach (var p in processes) p.Dispose();
            return running;
        }
        public static string Save(string toolDir, ConfigDocument latest, Layout layout, bool checkProcess) {
            return SaveChecked(toolDir, latest, layout, checkProcess ? (Func<bool>)IsRunning : delegate { return false; });
        }
        public static string SaveChecked(string toolDir, ConfigDocument latest, Layout layout, Func<bool> isRunning) {
            using (var mutex = new System.Threading.Mutex(false, "Local\\MagpieSorter-" + Scope(latest.FilePath))) {
                bool locked = false;
                try {
                    try { locked = mutex.WaitOne(0); } catch (System.Threading.AbandonedMutexException) { locked = true; }
                    if (!locked) throw new IOException("另一个整理窗口正在保存此配置，请稍后重试。");
                    return SaveLocked(toolDir, latest, layout, isRunning);
                } finally { if (locked) mutex.ReleaseMutex(); }
            }
        }
        static string SaveLocked(string toolDir, ConfigDocument latest, Layout layout, Func<bool> isRunning) {
            if (isRunning()) throw new InvalidOperationException("目标 Magpie 仍在运行，不能写入配置。");
            layout.Merge(latest);
            string output = latest.Render(layout.Order, layout.Deleted);
            ConfigDocument.Parse(output);
            string scopeDir = Path.GetDirectoryName(StatePath(toolDir, latest.FilePath));
            string backupDir = Path.Combine(scopeDir, "backups"); Directory.CreateDirectory(backupDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string backup = Path.Combine(backupDir, stamp + ".json");
            string temp = latest.FilePath + ".sort-" + Guid.NewGuid().ToString("N") + ".tmp";
            string statePath = StatePath(toolDir, latest.FilePath), stateTemp = statePath + "." + stamp + ".tmp";
            try {
                File.WriteAllText(stateTemp, ConfigDocument.Json().Serialize(new { config = latest.FilePath, pins = layout.Order.Where(layout.Pins.Contains).ToArray() }), new UTF8Encoding(false));
                File.WriteAllBytes(temp, latest.Encode(output));
                if (isRunning()) throw new InvalidOperationException("保存前检测到 Magpie 已启动，请退出后重试。");
                if (ConfigDocument.Read(latest.FilePath).Hash != latest.Hash) throw new IOException("配置刚刚被其他程序修改，请重新保存以合并最新内容。");
                File.Copy(latest.FilePath, backup, false);
                if (File.Exists(statePath)) File.Copy(statePath, backup + ".pins", false);
                if (isRunning() || ConfigDocument.Read(latest.FilePath).Hash != latest.Hash)
                    throw new IOException("备份后检测到程序启动或配置变化，已停止写入，请重试。");
                // Same-directory temporary file ensures atomic replacement on Windows.
                File.Replace(temp, latest.FilePath, null);
                try {
                    if (File.Exists(statePath)) File.Replace(stateTemp, statePath, null); else File.Move(stateTemp, statePath);
                } catch (Exception ex) { throw new IOException("列表顺序已保存，但固定记录保存失败。备份位于：" + backup, ex); }
                return backup;
            } finally {
                if (File.Exists(temp)) File.Delete(temp);
                if (File.Exists(stateTemp)) File.Delete(stateTemp);
            }
        }
    }
    public sealed class ConfigChoice {
        public string Path, Label;
        public override string ToString() { return Label + "  |  " + Path; }
    }
    public static class Discovery {
        public static string Warning;
        public static List<ConfigChoice> Find(string exe) {
            Warning = null;
            var list = new List<ConfigChoice>();
            string portable = String.IsNullOrEmpty(exe) ? "" : Path.Combine(Path.GetDirectoryName(exe), "config", "config.json");
            if (File.Exists(portable)) list.Add(new ConfigChoice {Path = portable, Label = "当前安装：便携配置（优先使用）"});
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Magpie", "config");
            try {
                if (Directory.Exists(root)) {
                    foreach (string path in Directory.GetFiles(root, "config.json", SearchOption.AllDirectories).OrderBy(p => p))
                        list.Add(new ConfigChoice {Path = path, Label = "用户目录：需核对版本 / 可能为旧配置"});
                }
            } catch (Exception ex) {
                if (!(ex is UnauthorizedAccessException) && !(ex is IOException)) throw;
                Warning = "用户目录未能枚举，可手动浏览配置：" + ex.Message;
            }
            return list;
        }
        public static string LoggedConfig(string exe) {
            if (String.IsNullOrEmpty(exe)) return null;
            string log = Path.Combine(Path.GetDirectoryName(exe), "logs", "magpie.log");
            if (!File.Exists(log)) return null;
            // Use only the latest initialization's path. Do not infer from timestamps.
            string last = null;
            using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8)) {
                string line;
                while ((line = reader.ReadLine()) != null) {
                    if (line.Contains("便携模式:")) last = null;
                    var match = Regex.Match(line, @"读取文本文件: (.+[\\/]config(?:[\\/]v\d+)?[\\/]config\.json)\s*$");
                    if (match.Success) last = match.Groups[1].Value.Trim();
                }
            }
            return last;
        }
    }
}
