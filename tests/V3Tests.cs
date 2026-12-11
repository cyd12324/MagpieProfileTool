using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MagpieProfileTool {
    public static partial class Tests {
        static void DeletionTests(){
            string path=NewConfig("delete",Fixture(6)),root=Path.Combine(output,"delete-state");
            var session=new EditSession(root,path);var original=session.Document;var keys=session.Current.Order.ToArray();
            Reject(()=>session.Edit(l=>l.Delete(new[]{"__default__"})),"default deletion blocked by model");
            Reject(()=>session.Edit(l=>l.Delete(new[]{keys[0],"unknown"})),"invalid mixed deletion rejected atomically");
            Check(!session.Dirty&&session.Current.Order.Count==6,"rejected deletion leaves session unchanged");
            session.Edit(l=>l.Pin(new[]{keys[1]},true));session.Save(()=>false);
            var pinnedOrder=session.Current.Order.ToArray();
            session.Edit(l=>l.Delete(new[]{keys[1]}));
            Check(session.Dirty&&session.Current.Deleted.SetEquals(new[]{keys[1]})&&!session.Current.Pins.Contains(keys[1]),"single deletion records intent and removes pin");
            Check(ConfigDocument.Read(path).Entries.Count==7,"deletion preview does not write config");
            session.Undo();Check(session.Current.Order.SequenceEqual(pinnedOrder)&&session.Current.Pins.Contains(keys[1])&&!session.Dirty,"undo restores exact order and pin state");
            session.Redo();Check(!session.Current.Order.Contains(keys[1])&&session.Current.Deleted.Count==1,"redo reapplies deletion");
            session.Edit(l=>l.Delete(new[]{keys[3],keys[4]}));
            Check(session.Current.Order.SequenceEqual(new[]{keys[0],keys[2],keys[5]}),"batch deletion retains relative order of survivors");
            session.Undo();Check(session.Current.Order.Contains(keys[3])&&!session.Current.Order.Contains(keys[1]),"batch deletion is one undo step");session.Redo();
            var latest=Fixture(7).Replace("应用2","改名应用2").Replace("\"scalingMode\":3","\"scalingMode\":8");
            File.WriteAllText(path,latest,new UTF8Encoding(true));session.Sync(ConfigDocument.Read(path));
            Check(session.Current.Order.Count==4&&!session.Current.Order.Contains(keys[1])&&session.Current.Order.Last()==ConfigDocument.Parse(latest).Entries.Last().Key,"external addition and rename do not resurrect pending deletions");
            Check(session.Document.Entries.Skip(1).All(p=>p.Raw.Contains("\"scalingMode\":8")),"external parameter edits survive deletion preview");
            var beforeSave=ConfigDocument.Read(path);var expected=session.Current.Order.ToArray();var deleted=session.Current.Deleted.ToArray();
            Reject(()=>beforeSave.Render(expected),"ordinary reorder render still rejects accidental missing profiles");
            Reject(()=>beforeSave.Render(expected,new HashSet<string>(new[]{"__default__"})),"render rejects default deletion");
            Reject(()=>beforeSave.Render(expected,new HashSet<string>(deleted.Concat(new[]{expected[0]}))),"render rejects overlapping kept and deleted identities");
            string backup=session.Save(()=>false);var saved=ConfigDocument.Read(path);
            Check(saved.Entries.Skip(1).Select(p=>p.Key).SequenceEqual(expected)&&!session.Dirty&&session.Current.Deleted.Count==0,"saving persists exactly selected deletions and clears pending state");
            Check(saved.Entries[0].Raw==original.Entries[0].Raw&&saved.Bom,"deletion preserves default profile and BOM");
            Check(saved.Entries.Skip(1).All(p=>p.Raw==beforeSave.Entries.Single(b=>b.Key==p.Key).Raw),"surviving profile raw JSON is byte-for-byte unchanged");
            Check(saved.Text.Substring(0,saved.ArrayStart)==beforeSave.Text.Substring(0,beforeSave.ArrayStart)&&saved.Text.Substring(saved.ArrayEnd)==beforeSave.Text.Substring(beforeSave.ArrayEnd),"deletion preserves all non-profile JSON including precise numbers");
            Check(File.ReadAllBytes(backup).SequenceEqual(beforeSave.Encode(beforeSave.Text))&&File.Exists(backup+".pins"),"deletion backup includes original complete config and pins");
            Check(!Storage.LoadLayout(root,saved).Pins.Contains(keys[1]),"saved pins exclude deleted application");
            session.RestoreOrder(backup);Check(session.Current.Order.Count==4,"restore-order keeps original scope and never resurrects saved deletions");
            session.Edit(l=>l.Delete(new[]{expected[0]}));session.RestoreOrder(backup);
            Check(!session.Current.Order.Contains(expected[0])&&session.Current.Deleted.Contains(expected[0]),"restore-order preserves pending deletion intent");
            session.Discard();Check(session.Current.Order.Count==4&&session.Current.Deleted.Count==0&&!session.Dirty,"discard restores saved config and clears deletions");
            session.Edit(l=>l.Delete(l.Order.ToArray()));
            Check(session.Current.Order.Count==0&&session.Current.Deleted.Count==4,"all applications can be marked for deletion");
            session.Save(()=>false);Check(ConfigDocument.Read(path).Entries.Count==1,"delete-all retains sole default profile");

            path=NewConfig("delete-restart",Fixture(4));session=new EditSession(root,path);keys=session.Current.Order.ToArray();
            session.Edit(l=>l.Delete(new[]{keys[0],keys[2]}));
            var host=new FakeHost {OnStop=delegate{File.WriteAllText(path,Fixture(5).Replace("\"scalingMode\":3","\"scalingMode\":9"));}};
            RestartCoordinator.Run(session,host,delegate{}).GetAwaiter().GetResult();saved=ConfigDocument.Read(path);
            Check(host.Stops==1&&host.Starts==1&&saved.Entries.Count==4&&!saved.Entries.Any(p=>p.Key==keys[0]||p.Key==keys[2])&&saved.Entries.Skip(1).All(p=>p.Raw.Contains("\"scalingMode\":9")),"restart merges exit-time writes and additions while retaining deletions");
            session.Edit(l=>l.Delete(new[]{keys[1]}));var originalBytes=File.ReadAllBytes(path);
            Reject(()=>RestartCoordinator.Run(session,new FakeHost{StopFails=true},delegate{}).GetAwaiter().GetResult(),"failed stop blocks deletion save");
            Check(session.Dirty&&session.Current.Deleted.Contains(keys[1])&&File.ReadAllBytes(path).SequenceEqual(originalBytes),"failed restart preserves pending deletion and disk config");
            Reject(()=>session.Save(()=>true),"running guard blocks deletion save");
            Check(File.ReadAllBytes(path).SequenceEqual(originalBytes),"blocked deletion save leaves file intact");

            path=NewConfig("delete-external",Fixture(3));session=new EditSession(root,path);keys=session.Current.Order.ToArray();
            session.Edit(l=>l.Delete(new[]{keys[2]}));session.Undo();
            File.WriteAllText(path,Fixture(2));session.Sync(ConfigDocument.Read(path));
            File.WriteAllText(path,Fixture(3));session.Sync(ConfigDocument.Read(path));session.Redo();
            Check(session.Current.Order.Count==3&&session.Current.Deleted.Count==0,"external removal retires old deletion history before same identity is recreated");
            session.Edit(l=>l.Delete(new[]{keys[0]}));File.WriteAllText(path,Fixture(3).Replace("Game1.exe","RenamedRule.exe"));session.Sync(ConfigDocument.Read(path));
            Check(session.Current.Order.Count==3&&session.Current.Deleted.Count==0,"changed identity is treated as new application, never accidentally deleted");

            string migration=Path.Combine(output,"v3-migration"),v2=Path.Combine(migration,"MagpieProfileToolV2"),v3=Path.Combine(migration,"MagpieProfileToolV3");
            string source=Storage.StatePath(v2,path);PortableFiles.Write(source,ConfigDocument.Json().Serialize(new{config=path,pins=new[]{keys[1]}}));
            string oldHash=PortableFiles.Hash(source);var migrated=new EditSession(v3,path);
            Check(migrated.Current.Pins.Contains(keys[1])&&PortableFiles.Hash(source)==oldHash,"V3 inherits V2 pins without modifying V2");
        }
        static void Snapshot(FrameworkElement content,int width,int height,string name){
            content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();Pump();content.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245,247,251)),null,new Rect(0,0,width,height));
            bitmap.Render(background);bitmap.Render(content);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(output,name)))encoder.Save(stream);
        }
        static void DeletionUiTests(MainController controller,FrameworkElement content,DataGrid grid){
            grid.SelectedItems.Clear();
            Check(!controller.Find<Button>("Delete").IsEnabled&&!controller.Find<Button>("BatchDelete").IsEnabled,"delete actions disabled with no selection");
            grid.SelectedItems.Add(grid.Items[0]);
            Check(controller.Find<Button>("Delete").IsEnabled&&!controller.Find<Button>("BatchDelete").IsEnabled,"single selection enables only delete");
            controller.DeleteSelected(false,items=>false);Check(controller.Session.Current.Deleted.Count==0,"cancelled confirmation does not delete");
            var selected=((RowModel)grid.Items[0]).Key;
            controller.DeleteSelected(false,items=>items.Count==1&&items[0].Key==selected);
            Check(controller.Session.Current.Deleted.Contains(selected)&&grid.Items.Count==20&&controller.Session.Current.Order.Count==119,"single deletion updates UI and session");
            controller.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(grid.Items.Count==20&&controller.Session.Current.Order.Count==120&&controller.Session.Current.Pins.Contains(selected),"UI undo restores deleted pinned row");
            controller.Find<Button>("Redo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(grid.Items.Count==20&&controller.Session.Current.Order.Count==119,"UI redo removes row again");
            controller.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var search=controller.Find<TextBox>("Search");search.Text="应用12";
            typeof(MainController).GetMethod("Filter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);grid.SelectAll();
            Check(grid.SelectedItems.Count==2&&!controller.Find<Button>("Delete").IsEnabled&&controller.Find<Button>("BatchDelete").IsEnabled,"filtered multiselection enables only batch delete");
            var entries=controller.Session.Document.Entries.Where(p=>controller.Selected().Contains(p.Key)).ToList();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("App.ico")){
                var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                Check(decoder.Frames.Count==9&&decoder.Frames.Any(f=>f.PixelWidth==16)&&decoder.Frames.Any(f=>f.PixelWidth==256),"embedded icon contains nine sizes including title-bar and high-DPI resolutions");
                controller.Window.Icon=decoder.Frames.Last();
            }
            new System.Windows.Interop.WindowInteropHelper(controller.Window).EnsureHandle();
            var dialog=Dialogs.CreateDeleteConfirmation(controller.Window,entries);
            Snapshot((FrameworkElement)dialog.Content,640,400,"delete-confirmation.png");
            Check(dialog.Icon==controller.Window.Icon&&MainController.Descendant<ListBox>((FrameworkElement)dialog.Content).Items.Count==2,"confirmation lists all targets and inherits supplied icon");
            Snapshot(content,850,540,"ui-narrow.png");
            foreach(string name in new[]{"Sort","Pin","Move","Delete","BatchDelete","Undo","Redo","More"}){
                var button=controller.Find<Button>(name);var point=button.TranslatePoint(new Point(0,0),content);
                Check(point.X>=0&&point.X+button.ActualWidth<=850&&button.ActualHeight>0,"narrow layout retains visible toolbar action: "+name);
            }
            int confirmations=0;controller.DeleteSelected(true,items=>{confirmations++;return items.Count==2;});
            Check(confirmations==1&&controller.Session.Current.Deleted.Count==2&&controller.Session.Current.Order.Count==118&&grid.Items.Count==0,"filtered batch delete affects exactly visible selected applications");
            Check(controller.Find<TextBlock>("Counts").Text.Contains("待删除 2"),"pending deletion count is visible");
            search.Clear();typeof(MainController).GetMethod("Filter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);
            Snapshot(content,1100,720,"v3-ui-preview.png");
            controller.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(grid.Items.Count==20&&controller.Session.Current.Order.Count==120,"batch deletion undoes as a single UI operation");
        }
    }
}
