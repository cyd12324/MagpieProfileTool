using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MagpieProfileTool {
    public static partial class Tests {
        static int count; static string output;
        static void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);count++;Console.WriteLine("PASS: "+label);}
        static void Reject(Action action,string label){bool rejected=false;try{action();}catch{rejected=true;}Check(rejected,label);}
        public static string Fixture(int n) {
            var b=new StringBuilder("{\r\n  \"future\":{\"precise\":123456789012345678901234567890,\"fraction\":1.234567890123456789e-99},\r\n  \"profiles\":[{\"scalingMode\":0}");
            for(int i=1;i<=n;i++)b.Append(",\r\n {\"name\":\"应用"+i+"\",\"packaged\":false,\"pathRule\":\"D:\\\\Games\\\\Game"+i+".exe\",\"classNameRule\":\"window\",\"scalingMode\":3,\"future\":{\"text\":\"braces []{} \\\"quotes\\\"\",\"float\":1.234567890123456789e-88}}");
            return b+"] ,\r\n \"tail\":{\"profiles\":[true,null]},\"language\":0}\r\n";
        }
        static string NewConfig(string name,string text){string path=Path.Combine(output,name,"config.json");Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text,new UTF8Encoding(true));return path;}
        static void Preserved(ConfigDocument a,ConfigDocument b){
            Check(a.Entries[0].Raw==b.Entries[0].Raw,"default profile raw text preserved");
            Check(a.Entries.Skip(1).Select(p=>p.Raw).OrderBy(s=>s).SequenceEqual(b.Entries.Skip(1).Select(p=>p.Raw).OrderBy(s=>s)),"all profile objects preserved exactly");
            Check(a.Text.Substring(0,a.ArrayStart)==b.Text.Substring(0,b.ArrayStart)&&a.Text.Substring(a.ArrayEnd)==b.Text.Substring(b.ArrayEnd),"non-profile JSON unchanged including precision");
        }
        sealed class FakeHost : IRestartHost {
            public bool Alive=true,StopFails,StartFails;public int Starts,Stops;public Action OnStop;public bool Running{get{return Alive;}}
            public void Validate(){}
            public Task Stop(){Stops++;if(StopFails)throw new TimeoutException("test timeout");if(OnStop!=null)OnStop();Alive=false;return Task.FromResult(0);}
            public Task Start(){Starts++;if(StartFails)throw new IOException("test start failure");Alive=true;return Task.FromResult(0);}
        }
        static void CoreTests(){
            string path=NewConfig("scenario",Fixture(9));string root=Path.Combine(output,"state");
            var session=new EditSession(root,path);var original=session.Current.Order.ToArray();
            session.Edit(l=>l.Drop(new[]{original[8]},original[0]));Check(session.Current.Order[0]==original[8],"scenario: application 9 dragged to first");
            string penultimate=session.Current.Order[7];session.Edit(l=>l.Pin(new[]{penultimate},true));
            Check(session.Current.Order[0]==penultimate&&session.Current.Order[1]==original[8],"scenario: penultimate application pinned ahead of application 9");
            var host=new FakeHost {Alive=false};
            string firstBackup=RestartCoordinator.Run(session,host,delegate{}).GetAwaiter().GetResult();
            Check(host.Starts==1&&host.Stops==0&&!session.Dirty,"scenario: save and start when stopped");
            var doc=ConfigDocument.Read(path);var tenth=ConfigDocument.Parse(Fixture(10)).Entries[10];
            string withNew=doc.Text.Insert(doc.ArrayEnd-1,","+tenth.Raw);
            File.WriteAllBytes(path,doc.Encode(withNew));
            var summary=session.Sync(ConfigDocument.Read(path));
            Check(summary.Added==1&&session.Current.Order.Count==10&&session.Current.Order.Last()==tenth.Key,"scenario: running Magpie adds application 10 and auto-sync appends it");
            session.Edit(l=>l.Drop(new[]{tenth.Key},session.Current.Order[0]));
            Check(session.Current.Order[0]==tenth.Key&&session.Current.Pins.Contains(tenth.Key)&&session.Current.Pins.Contains(penultimate),"scenario: application 10 dragged above fixed item becomes pinned");
            host.OnStop=delegate{string latest=File.ReadAllText(path,Encoding.UTF8).Replace("\"language\":0","\"language\":7").Replace("\"scalingMode\":3","\"scalingMode\":6");File.WriteAllText(path,latest,new UTF8Encoding(true));};
            RestartCoordinator.Run(session,host,delegate{}).GetAwaiter().GetResult();
            var final=ConfigDocument.Read(path);
            Check(host.Stops==1&&host.Starts==2&&final.Entries[1].Key==tenth.Key,"scenario: save and restart completes desired final order");
            Check(final.Text.Contains("\"language\":7")&&final.Entries.Skip(1).All(p=>p.Raw.Contains("\"scalingMode\":6")),"restart rereads final exit-time writes before saving");
            Check(Storage.LoadLayout(root,final).Pins.Count==2,"both pinned identities persist");
            var failing=new FakeHost{StopFails=true};byte[] before=File.ReadAllBytes(path);session.Edit(l=>l.Pin(new[]{original[1]},true));
            Reject(delegate{RestartCoordinator.Run(session,failing,delegate{}).GetAwaiter().GetResult();},"stop timeout prevents save/start");
            Check(File.ReadAllBytes(path).SequenceEqual(before)&&session.Dirty&&failing.Starts==0,"stop failure keeps file and preview intact");
            var startFail=new FakeHost{Alive=false,StartFails=true};
            Reject(delegate{RestartCoordinator.Run(session,startFail,delegate{}).GetAwaiter().GetResult();},"start failure reported after successful save");
            Check(!session.Dirty&&ConfigDocument.Read(path).Entries[1].Key==original[1],"start failure retains successfully saved configuration");

            path=NewConfig("large",Fixture(120));var large=new EditSession(root,path);var keys=large.Current.Order.ToArray();
            large.Edit(l=>l.Pin(new[]{keys[80],keys[60]},true));Check(large.Current.Order[0]==keys[60]&&large.Current.Order[1]==keys[80],"multi-pin preserves original relative order");
            large.Edit(l=>l.AbsoluteEdge(new[]{keys[60],keys[80]},true));Check(large.Current.Pins.SetEquals(new[]{keys[60],keys[80]}),"moving entire pinned block to absolute top never unpins it");
            var fullBefore=large.Current.Clone();large.Edit(l=>l.AbsoluteEdge(l.Order.ToArray(),true));Check(large.Current.Pins.SetEquals(fullBefore.Pins)&&large.Current.Order.SequenceEqual(fullBefore.Order),"select-all move-to-top is a no-op");
            large.Edit(l=>l.Step(new[]{keys[0]},-1));Check(large.Current.Order[2]==keys[0],"up/down cannot accidentally cross pin boundary");
            large.Edit(l=>l.Place(new[]{keys[80]},keys[1],true,false));Check(!large.Current.Pins.Contains(keys[80])&&large.Current.Order.IndexOf(keys[80])==large.Current.Order.IndexOf(keys[1])+1,"drag out of fixed area unpins and places after target");
            var unchanged=large.Current.Clone();large.Edit(l=>l.Place(new[]{keys[1],keys[80]},keys[1],false,true));Check(large.Current.Order.SequenceEqual(unchanged.Order)&&large.Current.Pins.SetEquals(unchanged.Pins),"drop onto selected item is no-op");
            large.Edit(l=>l.Place(new[]{keys[2],keys[3]},keys[60],true,true));Check(large.Current.Pins.Contains(keys[2])&&large.Current.Order[1]==keys[2]&&large.Current.Order[2]==keys[3],"batch cross-zone drag pins in original order");
            large.Edit(l=>l.AbsoluteEdge(new[]{keys[2],keys[3]},false));Check(large.Current.Order.Skip(118).SequenceEqual(new[]{keys[2],keys[3]})&&!large.Current.Pins.Contains(keys[2]),"move to absolute bottom unpins selected items");
            large.Undo();large.Redo();Check(large.Current.Order.Last()==keys[3],"undo/redo preserves batch movement");
            large.Edit(l=>l.Sort(large.Document,false));Check(large.Current.Order[0]==keys[60]&&large.Current.Order[1]==keys[0]&&large.Current.Order[2]==keys[1],"natural name sort excludes pinned block");
            var oldDoc=large.Document;string backup=large.Save(delegate{return false;});var saved=ConfigDocument.Read(path);Preserved(oldDoc,saved);
            Check(saved.Bom&&File.ReadAllBytes(backup).SequenceEqual(oldDoc.Encode(oldDoc.Text)),"UTF-8 BOM and exact backup preserved");
            large.Edit(l=>l.Pin(new[]{keys[110]},true));
            string newest=Fixture(121).Replace("应用61","重命名后的应用61").Replace("\"scalingMode\":3","\"scalingMode\":5");File.WriteAllText(path,newest,new UTF8Encoding(false));
            var changes=large.Sync(ConfigDocument.Read(path));Check(changes.Added==1&&large.Current.Order[0]==keys[110]&&large.Current.Order.Count==121,"external additions merge into unsaved reordering");
            Check(large.Document.Entries.Any(p=>p.Name=="重命名后的应用61")&&large.Current.Pins.Contains(keys[60]),"rename updates display while retaining pin identity");
            large.Undo();Check(large.Current.Order.Count==121,"undo never discards externally added profiles");
            File.WriteAllText(path,Fixture(20));large.Sync(ConfigDocument.Read(path));large.Undo();Check(large.Current.Order.Count==20&&!large.Current.Order.Contains(keys[60]),"undo never resurrects externally removed profiles");
            var stable=large.Document;var snapshot=large.Current.Clone();File.WriteAllText(path,"{\"profiles\":[");Reject(delegate{large.Sync(ConfigDocument.Read(path));},"partial external JSON rejected");
            Check(large.Document==stable&&large.Current.Order.SequenceEqual(snapshot.Order),"partial writes leave valid list and pending edits intact");
            File.WriteAllBytes(path,stable.Encode(stable.Text));
            large.RestoreOrder(firstBackup);Check(large.Current.Order.Count==20,"restore old order preserves newly added applications");
            string state=Storage.StatePath(root,path);PortableFiles.Write(state,"{\"pins\":[]}");
            Reject(delegate{large.Save(delegate{return false;});},"concurrent pin metadata change prevents overwrite");
            string race=NewConfig("race",Fixture(3));var raceDoc=ConfigDocument.Read(race);var raceLayout=new Layout();raceLayout.Merge(raceDoc);
            File.AppendAllText(race," ");Reject(delegate{Storage.SaveChecked(root,raceDoc,raceLayout,delegate{return false;});},"concurrent config write prevents replacement");
            Reject(delegate{Storage.SaveChecked(root,ConfigDocument.Read(race),raceLayout,delegate{return true;});},"running-process guard blocks save");
            Reject(delegate{ConfigDocument.Parse("{\"profiles\":[]}");},"empty profiles array rejected");
            Reject(delegate{ConfigDocument.Parse("{\"profiles\":[{\"name\":\"wrong default\"}]}");},"default profile identity verified");
            Reject(delegate{ConfigDocument.Parse("{\"profiles\":[{}],\"profiles\":[{}]}");},"duplicate profiles keys rejected");
            Reject(delegate{ConfigDocument.Parse("{\"profiles\":[{},"+oldDoc.Entries[1].Raw+","+oldDoc.Entries[1].Raw+"]}");},"duplicate identities rejected");
            var empty=ConfigDocument.Parse("{\"profiles\":[{}]}");Check(ConfigDocument.Parse(empty.Render(new List<string>())).Entries.Count==1,"no application profiles supported");
            var watch=Stopwatch.StartNew();var thousand=ConfigDocument.Parse(Fixture(1000));var many=new Layout();many.Merge(thousand);many.Pin(many.Order.Skip(500).Take(80).ToArray(),true);many.Sort(thousand,true);ConfigDocument.Parse(thousand.Render(many.Order));watch.Stop();
            Check(many.Order.Count==1000&&many.Pins.Count==80,"1000 application sort/pin/render: "+watch.ElapsedMilliseconds+" ms");

            string migration=Path.Combine(output,"migration");string legacy=Path.Combine(migration,"MagpieProfileTool"),v2=Path.Combine(migration,"MagpieProfileToolV2");
            string cfg=NewConfig("migration-config",Fixture(3));var mdoc=ConfigDocument.Read(cfg);var mkeys=mdoc.Entries.Skip(1).Select(p=>p.Key).ToArray();
            PortableFiles.Write(Storage.StatePath(legacy,cfg),ConfigDocument.Json().Serialize(new{config=cfg,pins=new[]{mkeys[2]}}));
            var migrated=new EditSession(v2,cfg);Check(migrated.Current.Pins.Contains(mkeys[2])&&migrated.Current.Order[0]==mkeys[2],"V1 fixed records migrate automatically without editing source metadata");
            var pref=new Preferences{Exe=Path.Combine(v2,"Magpie.exe"),Config=Path.Combine(v2,"config","config.json")};pref.Save(v2);var loaded=Preferences.Read(v2);
            Check(loaded.Exe==pref.Exe&&File.ReadAllText(Path.Combine(v2,"settings.json")).Contains("Magpie.exe"),"portable preferences resolve relative local paths");
        }
        static void UiTests(){
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            string name="这是一个非常长的应用名称用于验证列表列宽变化时自动换行并保持全部文字可见";
            string path=NewConfig("ui",Fixture(120).Replace("应用1\"",name+"\"").Replace("Game1.exe","VeryLongFolderNameWithoutSpacesThatMustWrapAutomaticallyToTheNextLine_012345678901234567890123456789012345678901234567890.exe"));
            using(var controller=new MainController(Path.Combine(output,"ui-state"),"",path,true)){
                var content=(FrameworkElement)controller.Window.Content;
                Action render=delegate{content.Measure(new Size(1100,720));content.Arrange(new Rect(0,0,1100,720));content.UpdateLayout();};
                render();var grid=controller.Find<DataGrid>("Profiles");
                Check(grid.Items.Count==20&&controller.Session.Current.Order.Count==120,"WPF grid pages 120 profiles, default page has 20");
                var first=(DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);Check(first!=null&&first.ActualHeight>65,"long application name and path wrap with automatic row height");
                var search=controller.Find<TextBox>("Search");search.Text="应用12";
                typeof(MainController).GetMethod("Filter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);
                Check(grid.Items.Count==2,"search matches application12/application120");
                grid.SelectedItems.Add(grid.Items[0]);var key=((RowModel)grid.Items[0]).Key;
                controller.Edit(l=>l.AbsoluteEdge(new[]{key},false));Check(controller.Session.Current.Order.Count==120&&controller.Session.Current.Order.Last()==key,"filtered movement keeps hidden profiles intact");
                search.Clear();typeof(MainController).GetMethod("Filter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);
                controller.Session.Undo();controller.RefreshRows(false);
                string firstKey=controller.Session.Current.Order[0];controller.Edit(l=>l.Pin(new[]{firstKey},true));
                grid.ScrollIntoView(grid.Items[0]);render();
                var bitmap=new RenderTargetBitmap(1100,720,96,96,PixelFormats.Pbgra32);bitmap.Render(content);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(output,"ui-preview.png")))encoder.Save(stream);
                byte[] pixels=new byte[1100*720*4];bitmap.CopyPixels(pixels,1100*4,0);var colors=new HashSet<int>();for(int i=0;i<pixels.Length-4;i+=56)colors.Add(BitConverter.ToInt32(pixels,i));
                Check(colors.Count>100,"offscreen WPF window renders actual controls");
                grid.ScrollIntoView(grid.Items[0]);content.Measure(new Size(850,540));content.Arrange(new Rect(0,0,850,540));content.UpdateLayout();
                var smaller=(DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);Check(smaller!=null&&smaller.ActualHeight>65,"narrow window retains wrapped row contents");
                Check(controller.Find<Button>("SaveRestart").Content.ToString()=="保存并启动 Magpie","idle primary action clearly indicates start");
                DeletionUiTests(controller,content,grid);
            }
            V4UiTests();V5UiTests();V6UiTests();
            app.Shutdown();
        }
        static void Sample(string source){
            byte[] bytes=File.ReadAllBytes(source);string path=NewConfig("actual-config-copy",Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));File.WriteAllBytes(path,bytes);
            var doc=ConfigDocument.Read(path);var session=new EditSession(Path.Combine(output,"copy-state"),path);
            session.Edit(l=>l.Order.Reverse());session.Save(delegate{return false;});Preserved(doc,ConfigDocument.Read(path));
            Check(File.ReadAllBytes(source).SequenceEqual(bytes),"real installed config remains unchanged; only test copy modified");
        }
        [STAThread]
        public static int Main(string[] args){
            output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"output",DateTime.Now.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
            try{legacyAppearanceRoot=args.Length>1?args[1]:null;CoreTests();DeletionTests();if(args.Length>0)Sample(args[0]);UiTests();string report=count+" checks passed. Output: "+output;Console.WriteLine(report);File.WriteAllText(Path.Combine(output,"report.txt"),report);return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);File.WriteAllText(Path.Combine(output,"failure.txt"),ex.ToString());return 1;}
        }
    }
}
