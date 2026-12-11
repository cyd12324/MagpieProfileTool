using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MagpieProfileTool {
    public static partial class Tests {
        static void FilterNow(MainController controller,string query) {
            controller.Find<TextBox>("Search").Text=query;
            typeof(MainController).GetMethod("Filter",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(controller,null);
        }
        static void SetPrivate(MainController controller,string name,object value) {
            typeof(MainController).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(controller,value);
        }
        static void Pump() {
            var frame=new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{frame.Continue=false;}));
            Dispatcher.PushFrame(frame);
        }
        static void V4UiTests() {
            string probeFolder=Path.Combine(output,"中文 启动测试");Directory.CreateDirectory(probeFolder);
            string probe=Path.Combine(probeFolder,"Probe app.exe");
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LaunchProbe.exe"),probe);
            string json=Fixture(123).Replace(ConfigDocument.Json().Serialize(@"D:\Games\Game1.exe"),ConfigDocument.Json().Serialize(probe));
            string config=NewConfig("v4-ui",json),state=Path.Combine(output,"v4-state");
            byte[] original=File.ReadAllBytes(config);
            using(var c=new MainController(state,"",config,true)) {
                var grid=c.Find<DataGrid>("Profiles");var content=(FrameworkElement)c.Window.Content;
                var launch=c.Find<Button>("Launch");var firstKey=c.Session.Current.Order[0];
                Check(c.Window.Title.Contains("V6")&&grid.Columns.Count==6&&c.IsPathColumn(grid.Columns[5])&&!c.IsPathColumn(grid.Columns[4]),"V4 has leading icon column and stable path-column identity");
                Check(!launch.IsEnabled&&c.PageIndex==0&&c.PageCount==7&&grid.Items.Count==20,"initial page and launch state");
                int requests=0;c.LaunchSelected(info=>requests++);Check(requests==0,"zero selection cannot launch even through handler");
                grid.SelectedItems.Add(grid.Items[0]);Check(launch.IsEnabled,"single valid EXE enables launch");
                c.Edit(l=>l.Pin(new[]{firstKey},true));
                c.LaunchSelected(info=>{
                    requests++;Check(info.FileName==probe&&info.WorkingDirectory==probeFolder&&info.UseShellExecute,"launch passes exact Unicode/space path and executable directory");
                    using(var process=Process.Start(info)){if(process!=null)Check(process.WaitForExit(5000)&&process.ExitCode==0,"controlled EXE starts and exits successfully");}
                });
                Check(requests==1&&File.Exists(Path.Combine(probeFolder,"launched.txt"))&&File.ReadAllText(Path.Combine(probeFolder,"launched.txt"))==probeFolder,"real launched program observes correct working directory");
                Check(c.Session.Dirty&&File.ReadAllBytes(config).SequenceEqual(original),"launch preserves unsaved pin and original config bytes");
                grid.SelectedItems.Add(grid.Items[1]);Check(!launch.IsEnabled,"multiple selection disables launch");
                c.LaunchSelected(info=>requests++);Check(requests==1,"handler rejects multiple selection");
                grid.SelectedItems.Clear();grid.SelectedItems.Add(grid.Items[1]);Check(!launch.IsEnabled&&launch.ToolTip.ToString().Contains("不存在"),"missing file disables launch with reason");
                Reject(()=>c.LaunchSelected(info=>requests++),"missing EXE is revalidated at invocation");
                var good=new ProfileEntry {Path=probe};
                foreach(var bad in new[]{new ProfileEntry {Path=probe,Packaged=true},new ProfileEntry {Path=@"D:\Games\*.exe"},new ProfileEntry {Path="relative.exe"},new ProfileEntry {Path=@"C:relative.exe"},new ProfileEntry {Path=@"\rooted.exe"},new ProfileEntry {Path="https://example.com/app.exe"},new ProfileEntry {Path=probe+" --option"}})
                    Check(ApplicationLauncher.Unavailable(bad)!=null,"unsupported launch target rejected: "+bad.Path);
                string renamed=probe+".moved";File.Move(probe,renamed);
                Reject(()=>ApplicationLauncher.Prepare(good),"removed executable is rejected after initial validation");File.Move(renamed,probe);

                foreach(int size in new[]{10,20,50,100}) {
                    c.SetPageSize(size);Check(grid.Items.Count==size&&c.PageCount==(123+size-1)/size&&c.PageIndex==0,"page size "+size+" shows correct count");
                    c.GoPage(c.PageCount-1);Check(grid.Items.Count==123%size&&((RowModel)grid.Items[0]).Number==123-123%size+1,"last page keeps global numbering at size "+size);
                    Check(!c.Find<Button>("NextPage").IsEnabled&&!c.Find<Button>("LastPage").IsEnabled,"last page disables forward navigation at size "+size);
                }
                c.SetPageSize(10);grid.SelectedItems.Add(grid.Items[0]);c.GoPage(1);
                Check(grid.SelectedItems.Count==0&&!launch.IsEnabled&&((RowModel)grid.Items[0]).Number==11,"manual page change clears selection and uses global numbering");
                grid.SelectAll();Check(grid.SelectedItems.Count==10,"select all is restricted to the current page");
                c.GoPage(12);FilterNow(c,"应用12");Check(c.PageIndex==0&&c.PageCount==1&&grid.Items.Count==5,"search filters entire list before pagination and resets page");
                FilterNow(c,"no-match");Check(grid.Items.Count==0&&c.Find<TextBlock>("PageLabel").Text=="第 0 / 0 页"&&!c.Find<Button>("NextPage").IsEnabled,"empty result has no phantom pages");
                FilterNow(c,"");c.GoPage(12);grid.SelectAll();
                c.DeleteSelected(true,entries=>entries.Count==3);
                Check(c.PageIndex==11&&c.PageCount==12&&grid.Items.Count==10&&c.Session.Current.Deleted.Count==3,"deleting last-page items retreats to valid page");
                c.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(c.Session.Current.Order.Count==123&&c.PageCount==13,"undo restores deleted final page");
                c.Find<Button>("Redo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(c.Session.Current.Order.Count==120,"redo restores page deletion");
                c.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                c.GoPage(3);grid.SelectedItems.Add(grid.Items[0]);string moved=((RowModel)grid.Items[0]).Key;
                c.Edit(l=>l.AbsoluteEdge(new[]{moved},true));
                Check(c.PageIndex==0&&c.Selected().Contains(moved)&&c.Session.Current.Pins.Contains(moved),"cross-page move to top follows selected row and preserves automatic pinning");
                c.Edit(l=>l.AbsoluteEdge(new[]{moved},false));
                Check(c.PageIndex==12&&c.Selected().Contains(moved)&&!c.Session.Current.Pins.Contains(moved)&&c.Session.Current.Order.Last()==moved,"cross-page move to bottom follows row and unpins");
                c.Edit(l=>l.Sort(c.Session.Document,true));
                Check(c.Session.Current.Order[0]==firstKey&&c.Session.Current.Order[1]==c.Session.Document.Entries[123].Key,"sorting still covers all pages while preserving pinned region");
                c.GoPage(2);var pending=c.Session.Current.Order.ToArray();
                File.WriteAllText(config,Fixture(124).Replace(ConfigDocument.Json().Serialize(@"D:\Games\Game1.exe"),ConfigDocument.Json().Serialize(probe)));
                var task=c.SyncAsync();while(!task.IsCompleted){Pump();Thread.Sleep(10);}task.GetAwaiter().GetResult();
                Check(c.PageIndex==2&&c.Session.Current.Order.Count==124&&c.Session.Current.Order.Take(123).SequenceEqual(pending),"external addition preserves current page and unsaved global order");
                c.GoPage(0);var dragKeys=new List<string>{((RowModel)grid.Items[1]).Key,((RowModel)grid.Items[2]).Key};
                SetPrivate(c,"dragging",true);SetPrivate(c,"dragSelection",dragKeys);
                var now=DateTime.UtcNow;
                Check(!c.AdvanceDragEdge(1,true,now)&&!c.AdvanceDragEdge(1,true,now.AddMilliseconds(500)),"drag edge requires deliberate dwell");
                Check(c.AdvanceDragEdge(1,true,now.AddMilliseconds(800))&&c.PageIndex==1,"drag edge flips to next page after dwell");
                string target=((RowModel)grid.Items[2]).Key;c.Edit(l=>l.Place(dragKeys,target,false,false));
                int targetIndex=c.Session.Current.Order.IndexOf(target);
                Check(c.Session.Current.Order.Skip(targetIndex-2).Take(2).SequenceEqual(dragKeys),"cross-page batch drag preserves source identities and relative order");
                c.AdvanceDragEdge(-1,true,now.AddSeconds(2));Check(c.AdvanceDragEdge(-1,true,now.AddSeconds(3))&&c.PageIndex==0,"drag edge flips back to previous page");
                Check(!c.AdvanceDragEdge(-1,true,now.AddSeconds(5)),"drag edge never goes before first page");
                SetPrivate(c,"dragging",false);SetPrivate(c,"dragSelection",null);c.GoPage(0);
                var latest=ConfigDocument.Read(config);c.Session.Save(()=>false);Preserved(latest,ConfigDocument.Read(config));
                Check(!c.Session.Dirty&&c.Session.Current.Order.Count==124,"save writes entire data set rather than current page");
                c.RefreshRows(false);c.SetPageSize(20);
                var deadline=DateTime.UtcNow.AddSeconds(8);
                while(DateTime.UtcNow<deadline&&Object.ReferenceEquals(((RowModel)grid.Items[0]).Icon,ApplicationIcons.Fallback)){Pump();Thread.Sleep(20);}
                Check(((RowModel)grid.Items[0]).Icon!=null&&!Object.ReferenceEquals(((RowModel)grid.Items[0]).Icon,ApplicationIcons.Fallback),"actual EXE icon arrives asynchronously on visible row");
                Snapshot(content,1100,720,"v4-ui-preview.png");Snapshot(content,840,520,"v4-ui-narrow.png");
                foreach(string control in new[]{"Launch","ChooseConfig","Sort","Pin","Move","Delete","BatchDelete","Undo","Redo","More","PageSize","NextPage","SaveRestart"}) {
                    var element=c.Find<FrameworkElement>(control);var point=element.TranslatePoint(new Point(0,0),content);
                    Check(point.X>=0&&point.X+element.ActualWidth<=840&&point.Y>=0&&point.Y+element.ActualHeight<=520,"minimum layout keeps control visible: "+control);
                }
                Check(File.Exists(probe),"deletion tests never remove application executable");
            }
            using(var icons=new ApplicationIcons()) {
                var icon=icons.Load(probe,false).GetAwaiter().GetResult();
                Check(icon!=ApplicationIcons.Fallback&&icon.IsFrozen,"shell EXE icon is frozen for safe cross-thread binding");
                Check(Object.ReferenceEquals(icon,icons.Load(probe,false).GetAwaiter().GetResult()),"unchanged EXE reuses cached icon");
                Check(icons.Load(probe+".missing",false).GetAwaiter().GetResult()==ApplicationIcons.Fallback,"missing path falls back to default icon");
                Check(icons.Load("Missing.Package!App",true).GetAwaiter().GetResult()==ApplicationIcons.Fallback,"unknown packaged application falls back to default icon");
            }
            var prefs=new Preferences {PageSize=50};prefs.Save(state);Check(Preferences.Read(state).PageSize==50,"page-size preference round trips");
            prefs.PageSize=17;prefs.Save(state);Check(Preferences.Read(state).PageSize==20,"invalid page-size preference falls back to 20");
            File.WriteAllText(Path.Combine(state,"settings.json"),"{\"Width\":1140,\"Height\":780}");Check(Preferences.Read(state).PageSize==20,"legacy settings use default page size");
            string migration=Path.Combine(output,"v4-migration"),v3=Path.Combine(migration,"MagpieProfileToolV3"),v4=Path.Combine(migration,"MagpieProfileToolV4"),v2=Path.Combine(migration,"MagpieProfileToolV2");
            var doc=ConfigDocument.Read(config);string key=doc.Entries[1].Key;
            PortableFiles.Write(Storage.StatePath(v3,config),ConfigDocument.Json().Serialize(new{pins=new[]{key}}));
            PortableFiles.Write(Storage.StatePath(v2,config),ConfigDocument.Json().Serialize(new{pins=new[]{doc.Entries[2].Key}}));
            string before=PortableFiles.Hash(Storage.StatePath(v3,config));var session=new EditSession(v4,config);
            Check(session.Current.Pins.SetEquals(new[]{key})&&PortableFiles.Hash(Storage.StatePath(v3,config))==before,"V4 inherits V3 pins ahead of V2 without altering source");
            using(var empty=new MainController(Path.Combine(output,"empty-state"),"",NewConfig("empty-v4",Fixture(0)),true)) {
                Check(empty.Find<DataGrid>("Profiles").Items.Count==0&&!empty.Find<Button>("Launch").IsEnabled&&empty.Find<TextBlock>("PageLabel").Text=="第 0 / 0 页","empty application list retains default config and disabled actions");
            }
        }
    }
}
