using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MagpieProfileTool {
    // Keep the final command group aligned right when it fits; retain WrapPanel
    // behavior at small widths so every existing command stays reachable.
    internal sealed class CommandBar : WrapPanel {
        internal int RightStart;
        protected override Size ArrangeOverride(Size size){
            double total=Children.Cast<UIElement>().Sum(e=>e.DesiredSize.Width);
            if(total>size.Width)return base.ArrangeOverride(size);
            double tail=Children.Cast<UIElement>().Skip(RightStart).Sum(e=>e.DesiredSize.Width),x=0;
            for(int i=0;i<Children.Count;i++){
                if(i==RightStart)x=size.Width-tail;
                var child=Children[i];child.Arrange(new Rect(x,0,child.DesiredSize.Width,size.Height));x+=child.DesiredSize.Width;
            }
            return size;
        }
    }
    public sealed class BatchRows : ObservableCollection<RowModel> {
        bool batching;
        public void Begin(){batching=true;}
        public void End(){batching=false;OnPropertyChanged(new PropertyChangedEventArgs("Count"));OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));}
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e){if(!batching)base.OnCollectionChanged(e);}
        protected override void OnPropertyChanged(PropertyChangedEventArgs e){if(!batching)base.OnPropertyChanged(e);}
    }
    public sealed class RowModel : INotifyPropertyChanged {
        public string Key {get;set;}
        public bool Packaged {get;set;}
        public ImageSource Icon {get;set;}
        public string Name {get;set;} public string Path {get;set;} public int Number {get;set;} public bool Pinned {get;set;}
        public bool New {get;set;} public string Badge {get{return Pinned?"已固定":New?"新增":"";}}
        public event PropertyChangedEventHandler PropertyChanged;
        public void Notify(){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));}
    }
    public sealed class InsertionLine : Adorner {
        public double Y;
        public InsertionLine(UIElement element):base(element){IsHitTestVisible=false;}
        protected override void OnRender(DrawingContext dc) {
            var brush=(Brush)((FrameworkElement)AdornedElement).FindResource("AccentText");
            dc.DrawLine(new Pen(brush,2),new Point(5,Y),new Point(AdornedElement.RenderSize.Width-14,Y));
            dc.DrawEllipse(brush,null,new Point(7,Y),3,3);
        }
    }
    public sealed class MainController : IDisposable {
        public Window Window {get;private set;}
        public EditSession Session {get;private set;}
        readonly string root; readonly bool testMode; Preferences prefs;
        readonly AppearanceManager appearance;
        internal AppearanceOptions Appearance {get{return appearance.Current;}}
        internal void PreviewAppearance(AppearanceOptions value){appearance.Apply(value);}
        internal AppearanceOptions CommitAppearance(AppearanceOptions value){
            var next=value.Clone();next.Normalize();
            if(!String.IsNullOrEmpty(next.Background))next.Background=AppearanceManager.ImportImage(root,next.Background);
            var previous=prefs.Appearance;prefs.Appearance=next;
            try{CapturePreferences();prefs.Save(root);}catch{prefs.Appearance=previous;throw;}
            appearance.Apply(next);return next.Clone();
        }
        void ShowSettings(){if(busy||dragging||modal)return;modal=true;try{new AppearanceDialog(Window,prefs.Appearance,PreviewAppearance,CommitAppearance).Window.ShowDialog();}finally{modal=false;pollDue=DateTime.UtcNow;}}
        readonly DataGrid grid; readonly TextBox search;
        readonly BatchRows rows=new BatchRows();
        readonly ICollectionView view;
        readonly BatchRows pageRows=new BatchRows();
        readonly ApplicationIcons icons=new ApplicationIcons();
        int pageIndex,matchedCount,iconGeneration;
        string appliedQuery="";
        DateTime pageHoverSince=DateTime.MinValue; int pageHoverDirection;
        internal int PageIndex {get{return pageIndex;}}
        internal int PageCount {get{return Math.Max(1,(matchedCount+prefs.PageSize-1)/prefs.PageSize);}}
        readonly DispatcherTimer timer=new DispatcherTimer(),searchTimer=new DispatcherTimer(),dragTimer=new DispatcherTimer();
        FileSystemWatcher watcher;
        bool busy,dragging,syncing,modal,closed,configIssue,updating;
        DateTime pollDue=DateTime.MinValue,lastPoll=DateTime.MinValue,lastProcess=DateTime.MinValue;
        readonly Dictionary<string,DateTime> fresh=new Dictionary<string,DateTime>();
        string exe="",statusText="所有调整在保存后生效";
        bool targetRunning;
        Point mouseDown; string dragAnchor,collapseSelection;
        List<string> dragSelection; readonly string dragFormat="MagpieSorter/"+Guid.NewGuid().ToString("N");
        InsertionLine line; AdornerLayer adorners; Point dragPoint;
        public MainController(string directory,string explicitExe,string explicitConfig,bool testMode) {
            root=directory;this.testMode=testMode;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) Window=(Window)XamlReader.Load(stream);
            try{
                prefs=testMode?Preferences.Read(root):Preferences.ReadWithLegacy(root);
            }catch{prefs=new Preferences();statusText="上次的窗口设置无法读取，已使用默认设置。";}
            if(!testMode&&!File.Exists(Path.Combine(root,"settings.json"))&&!String.IsNullOrEmpty(prefs.Appearance.Background)){
                try{prefs.Appearance.Background=AppearanceManager.ImportImage(root,prefs.Appearance.Background);}catch(Exception ex){statusText="旧版背景未复制，使用纯色主题："+ex.Message;}
            }
            Window.Width=Math.Min(prefs.Width,SystemParameters.WorkArea.Width);Window.Height=Math.Min(prefs.Height,SystemParameters.WorkArea.Height);
            appearance=new AppearanceManager(Window,SetStatus);appearance.Apply(prefs.Appearance);
            AlignCommands("Toolbar",9);AlignCommands("Footer",2);
            grid=Find<DataGrid>("Profiles"); search=Find<TextBox>("Search");
            grid.ItemsSource=pageRows;view=CollectionViewSource.GetDefaultView(pageRows);
            var sizes=Find<ComboBox>("PageSize");sizes.ItemsSource=new[]{10,20,50,100};sizes.SelectedItem=prefs.PageSize;
            sizes.SelectionChanged+=delegate{if(sizes.SelectedItem!=null)SetPageSize((int)sizes.SelectedItem);};
            Click("FirstPage",delegate{GoPage(0);});Click("PreviousPage",delegate{GoPage(pageIndex-1);});
            Click("NextPage",delegate{GoPage(pageIndex+1);});Click("LastPage",delegate{GoPage(PageCount-1);});
            Click("Launch",delegate{LaunchSelected(info=>{using(var process=Process.Start(info)) { }});});
            Click("ChooseConfig",ChooseConfig);Click("ClearSearch",delegate{search.Clear();search.Focus();});
            Click("Pin",TogglePin);Click("Undo",Undo);Click("Redo",Redo);
            Click("Sort",ShowSort);Click("Move",ShowMove);Click("More",ShowMore);
            Click("Settings",ShowSettings);
            Click("Delete",delegate{DeleteSelected(false,items=>Dialogs.ConfirmDelete(Window,items));});
            Click("BatchDelete",delegate{DeleteSelected(true,items=>Dialogs.ConfirmDelete(Window,items));});
            Find<Button>("SaveOnly").Click+=async delegate{await Save(false);};
            Find<Button>("SaveRestart").Click+=async delegate{await Save(true);};
            search.TextChanged+=delegate{Find<TextBlock>("SearchHint").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;searchTimer.Stop();searchTimer.Start();};
            searchTimer.Interval=TimeSpan.FromMilliseconds(180);searchTimer.Tick+=delegate{searchTimer.Stop();Filter();};
            dragTimer.Interval=TimeSpan.FromMilliseconds(65);dragTimer.Tick+=delegate{AutoScrollDrag();};
            grid.SelectionChanged+=delegate{if(!updating)UpdateState();};
            grid.PreviewMouseLeftButtonDown+=MouseDown;grid.PreviewMouseLeftButtonUp+=MouseUp;grid.PreviewMouseMove+=MouseMove;
            grid.DragOver+=DragOver;grid.Drop+=Drop;grid.DragLeave+=delegate{if(line!=null)line.Visibility=Visibility.Hidden;pageHoverSince=DateTime.MinValue;pageHoverDirection=0;dragPoint=new Point(-1,-1);};
            grid.MouseDoubleClick+=DoubleClick;grid.PreviewMouseRightButtonDown+=RightClick;
            Window.PreviewKeyDown+=KeyDown;
            Window.Closing+=delegate(object sender,CancelEventArgs e) {
                if(busy){e.Cancel=true;SetStatus("操作进行中，请等待保存 / 重启完成。");return;}
                if(!ConfirmDiscard()){e.Cancel=true;return;}
                if(!testMode)SavePreferences();
            };
            Window.Closed+=delegate{Dispose();};
            exe=explicitExe ?? prefs.Exe;
            string path=explicitConfig ?? prefs.Config;
            if(!testMode) {
                try {
                    var running=ProcessControl.Find(null);
                    if(String.IsNullOrEmpty(explicitExe) && running.Count==1) {exe=running[0].Exe;path=ProcessControl.ResolveConfig(exe);}
                    if(!File.Exists(exe)) {
                        var adjacent=new[]{Path.Combine(root,"Magpie.exe"),Path.Combine(Path.GetDirectoryName(root.TrimEnd('\\')),"Magpie.exe")}.FirstOrDefault(File.Exists);
                        if(adjacent!=null){exe=adjacent;path=ProcessControl.ResolveConfig(exe);}
                    }
                    if(!File.Exists(exe)) FindLegacyTarget(ref exe,ref path);
                    if(explicitConfig==null && File.Exists(exe)) {string actual=ProcessControl.ResolveConfig(exe);if(actual!=null)path=actual;}
                }catch(Exception ex){statusText=ex.Message;}
            }
            if(File.Exists(path)) Guard(delegate{Open(exe,path);});
            timer.Interval=TimeSpan.FromMilliseconds(250);timer.Tick+=async delegate{await Tick();};
            if(!testMode)timer.Start();
            UpdateState();
        }
        void FindLegacyTarget(ref string program,ref string config) {
            string legacy=Path.Combine(Path.GetDirectoryName(root.TrimEnd('\\')),"MagpieProfileTool","data");
            if(!Directory.Exists(legacy))return;
            var candidates=new List<string>();
            foreach(string file in Directory.GetFiles(legacy,"pins.json",SearchOption.AllDirectories)) {
                try {
                    var obj=ConfigDocument.Json().DeserializeObject(File.ReadAllText(file)) as Dictionary<string,object>;
                    if(obj==null || !obj.ContainsKey("config"))continue;
                    string cfg=obj["config"] as string;
                    if(String.IsNullOrEmpty(cfg))continue;
                    string folder=Path.GetDirectoryName(cfg);
                    if(!String.Equals(Path.GetFileName(folder),"config",StringComparison.OrdinalIgnoreCase))continue;
                    string candidate=Path.Combine(Path.GetDirectoryName(folder),"Magpie.exe");if(File.Exists(candidate)&&File.Exists(cfg))candidates.Add(candidate);
                }catch { }
            }
            if(candidates.Distinct(StringComparer.OrdinalIgnoreCase).Count()==1){program=candidates[0];config=ProcessControl.ResolveConfig(program);}
        }
        public T Find<T>(string name) where T:FrameworkElement{return (T)Window.FindName(name);}
        void AlignCommands(string name,int rightStart){
            var old=Find<WrapPanel>(name);var parent=(Panel)old.Parent;int position=parent.Children.IndexOf(old);
            var bar=new CommandBar{RightStart=rightStart,Margin=old.Margin,VerticalAlignment=old.VerticalAlignment};Grid.SetRow(bar,Grid.GetRow(old));
            bar.SetResourceReference(Panel.BackgroundProperty,"ChromeSurface");
            var children=old.Children.Cast<UIElement>().ToArray();old.Children.Clear();foreach(var child in children)bar.Children.Add(child);
            parent.Children.RemoveAt(position);parent.Children.Insert(position,bar);Window.UnregisterName(name);Window.RegisterName(name,bar);
        }
        void Click(string name,Action action){Find<Button>(name).Click+=delegate{Guard(action);};}
        void Guard(Action action){try{action();}catch(Exception ex){Error(ex);}}
        void Error(Exception ex){if(testMode)throw new InvalidOperationException("UI test failure",ex);SetStatus(ex.Message);MessageBox.Show(Window,ex.Message,"操作未完成",MessageBoxButton.OK,MessageBoxImage.Warning);}
        void SetStatus(string text){statusText=text;Find<TextBlock>("Status").Text=text;Find<TextBlock>("Status").ToolTip=text;}
        void CapturePreferences(){prefs.Exe=exe;prefs.Config=Session==null?"":Session.Document.FilePath;var bounds=Window.RestoreBounds;prefs.Width=bounds.IsEmpty||Double.IsNaN(bounds.Width)?Window.Width:bounds.Width;prefs.Height=bounds.IsEmpty||Double.IsNaN(bounds.Height)?Window.Height:bounds.Height;}
        void SavePreferences(){try{CapturePreferences();prefs.Save(root);}catch(Exception ex){SetStatus("窗口设置未保存："+ex.Message);}}
        bool ConfirmDiscard(){return Session==null||!Session.Dirty||MessageBox.Show(Window,"有尚未保存的排序、固定状态或删除操作，是否放弃？","未保存更改",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;}
        void ChooseConfig(){if(busy||!ConfirmDiscard())return;modal=true;try{var result=Dialogs.ChooseConfig(Window,exe,Session==null?null:Session.Document.FilePath);if(result!=null){Open(result[0],result[1]);SavePreferences();}}finally{modal=false;}}
        public void Open(string program,string path) {
            var next=new EditSession(root,path);
            exe=program;Session=next;configIssue=false;fresh.Clear();rows.Clear();pageRows.Clear();pageIndex=0;appliedQuery="";search.Clear();
            Find<TextBlock>("ConfigLabel").Text="应用配置  /  "+(String.IsNullOrEmpty(exe)?"手动配置":new DirectoryInfo(Path.GetDirectoryName(exe)).Name);
            Find<TextBlock>("ConfigPath").Text=Session.Document.FilePath;Find<TextBlock>("ConfigPath").ToolTip=Session.Document.FilePath;
            Watch(path);RefreshRows(false);SetStatus(Session.Dirty?"已应用固定规则，保存后生效。":"已读取配置；默认配置保持第一位。");
            lastProcess=DateTime.MinValue;UpdateState();
        }
        void Watch(string path){
            if(watcher!=null)watcher.Dispose();
            watcher=new FileSystemWatcher(Path.GetDirectoryName(path),Path.GetFileName(path)){NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
            FileSystemEventHandler notify=delegate{ScheduleSync();};watcher.Changed+=notify;watcher.Created+=notify;watcher.Deleted+=notify;
            watcher.Renamed+=delegate{ScheduleSync();};watcher.Error+=delegate{ScheduleSync();};watcher.EnableRaisingEvents=true;
        }
        void ScheduleSync(){if(closed)return;try{Window.Dispatcher.BeginInvoke(new Action(delegate{pollDue=DateTime.UtcNow.AddMilliseconds(400);}));}catch(InvalidOperationException){}}
        async Task Tick(){
            if(closed||busy||dragging||modal)return;
            if((DateTime.UtcNow-lastProcess).TotalSeconds>2){lastProcess=DateTime.UtcNow;try{targetRunning=File.Exists(exe)&&ProcessControl.Find(exe).Count>0;}catch(Exception ex){SetStatus(ex.Message);}UpdateState();}
            if(Session!=null && !syncing && ((pollDue!=DateTime.MinValue&&DateTime.UtcNow>=pollDue)||(DateTime.UtcNow-lastPoll).TotalSeconds>2))await SyncAsync();
        }
        public async Task SyncAsync(){
            if(Session==null||syncing||busy||dragging)return;
            syncing=true;pollDue=DateTime.MinValue;lastPoll=DateTime.UtcNow;var captured=Session;
            try {
                var latest=await Task.Run(delegate{return ConfigDocument.Read(captured.Document.FilePath);});
                if(Session!=captured||busy||dragging||modal||closed)return;
                var changes=Session.Sync(latest);configIssue=false;
                Find<TextBlock>("SyncLabel").Text="● 自动同步";Find<TextBlock>("SyncLabel").SetResourceReference(TextBlock.ForegroundProperty,"Success");
                if(changes.Changed){foreach(string key in changes.NewKeys)fresh[key]=DateTime.UtcNow.AddSeconds(35);RefreshRows(false);SetStatus(changes.Added+changes.Removed>0?String.Format("已同步：新增 {0} 个，移除 {1} 个；保留当前调整。",changes.Added,changes.Removed):"已同步最新参数，当前排序已保留。");}
                else if(fresh.Any(p=>p.Value<DateTime.UtcNow)){foreach(var key in fresh.Where(p=>p.Value<DateTime.UtcNow).Select(p=>p.Key).ToList())fresh.Remove(key);RefreshRows(false);}
            } catch(Exception ex){configIssue=true;Find<TextBlock>("SyncLabel").Text="配置暂不可读 · 自动重试";Find<TextBlock>("SyncLabel").SetResourceReference(TextBlock.ForegroundProperty,"Warning");SetStatus("保留当前列表。"+ex.Message);}
            finally{syncing=false;UpdateState();}
        }
        bool Matches(RowModel row){return appliedQuery.Length==0||row.Name.IndexOf(appliedQuery,StringComparison.CurrentCultureIgnoreCase)>=0||row.Path.IndexOf(appliedQuery,StringComparison.OrdinalIgnoreCase)>=0;}
        public List<string> Selected(){return grid.SelectedItems.Cast<RowModel>().Select(r=>r.Key).ToList();}
        void Filter(){searchTimer.Stop();if(dragging)return;appliedQuery=search.Text.Trim();pageIndex=0;ApplyPage(null,false);}
        internal void SetPageSize(int size){
            if(!Preferences.ValidPageSize(size)||busy||dragging)return;
            prefs.PageSize=size;pageIndex=0;ApplyPage(null,false);
            if(!Equals(Find<ComboBox>("PageSize").SelectedItem,size))Find<ComboBox>("PageSize").SelectedItem=size;
            if(!testMode)SavePreferences();
        }
        internal void GoPage(int index){if(busy||dragging)return;pageIndex=Math.Max(0,Math.Min(PageCount-1,index));ApplyPage(null,false);}
        void ApplyPage(HashSet<string> selected,bool follow){
            var filtered=rows.Where(Matches).ToList();matchedCount=filtered.Count;
            if(follow&&selected!=null){int index=filtered.FindIndex(r=>selected.Contains(r.Key));if(index>=0)pageIndex=index/prefs.PageSize;}
            pageIndex=Math.Max(0,Math.Min(PageCount-1,pageIndex));
            updating=true;
            try{
                pageRows.Begin();try{pageRows.Clear();foreach(var row in filtered.Skip(pageIndex*prefs.PageSize).Take(prefs.PageSize))pageRows.Add(row);}finally{pageRows.End();}
                grid.SelectedItems.Clear();if(selected!=null)foreach(var row in pageRows)if(selected.Contains(row.Key))grid.SelectedItems.Add(row);
            }finally{updating=false;}
            var scroll=Descendant<ScrollViewer>(grid);if(scroll!=null)scroll.ScrollToTop();
            UpdateState();LoadPageIcons();
        }
        async void LoadPageIcons(){
            int generation=++iconGeneration;
            foreach(var row in pageRows.ToList()){
                if(closed||generation!=iconGeneration)return;
                var icon=await icons.Load(row.Path,row.Packaged).ConfigureAwait(false);
                if(closed||generation!=iconGeneration||Window.Dispatcher.HasShutdownStarted)return;
                await Window.Dispatcher.InvokeAsync(new Action(delegate{if(!closed&&generation==iconGeneration){row.Icon=icon;row.Notify();}})).Task.ConfigureAwait(false);
            }
        }
        ProfileEntry LaunchEntry(){return Session==null||grid.SelectedItems.Count!=1?null:Session.Document.Entries.FirstOrDefault(p=>p.Key==((RowModel)grid.SelectedItems[0]).Key);}
        internal void LaunchSelected(Action<ProcessStartInfo> start){
            if(busy||dragging||modal||grid.SelectedItems.Count!=1)return;
            var entry=LaunchEntry();var info=ApplicationLauncher.Prepare(entry);
            start(info);SetStatus("已请求启动："+entry.Name);UpdateState();
        }
        public void RefreshRows(bool ensureSelection){
            if(Session==null)return;
            var selected=new HashSet<string>(dragging&&dragSelection!=null?dragSelection:Selected());var scroll=Descendant<ScrollViewer>(grid);double offset=scroll==null?0:scroll.VerticalOffset;
            var profiles=Session.Document.Entries.Skip(1).ToDictionary(p=>p.Key);var existing=rows.ToDictionary(r=>r.Key);
            updating=true;
            try{
                rows.Begin();try{
                    var valid=new HashSet<string>(Session.Current.Order);
                    for(int i=rows.Count-1;i>=0;i--)if(!valid.Contains(rows[i].Key))rows.RemoveAt(i);
                    for(int i=0;i<Session.Current.Order.Count;i++){
                        string key=Session.Current.Order[i];RowModel row;
                        if(!existing.TryGetValue(key,out row)){row=new RowModel{Key=key};rows.Insert(i,row);}else{int old=rows.IndexOf(row);if(old!=i)rows.Move(old,i);}
                        var p=profiles[key];row.Name=p.Name;row.Path=p.Path;row.Packaged=p.Packaged;if(row.Icon==null)row.Icon=ApplicationIcons.Fallback;row.Number=i+1;row.Pinned=Session.Current.Pins.Contains(key);row.New=fresh.ContainsKey(key);row.Notify();
                    }
                }finally{rows.End();}
                ApplyPage(selected,ensureSelection);
            }finally{updating=false;}
            if(scroll!=null&&!ensureSelection)scroll.ScrollToVerticalOffset(offset);
            if(ensureSelection&&grid.SelectedItems.Count>0)grid.ScrollIntoView(grid.SelectedItems[0]);UpdateState();
        }
        void UpdateState(){
            Find<Button>("Settings").IsEnabled=!busy&&!dragging;
            bool ready=Session!=null&&!busy;int selected=grid.SelectedItems.Count;
            string launchReason=selected==1?ApplicationLauncher.Unavailable(LaunchEntry()):"请选择一个应用；多选时无法启动";
            Find<Button>("Launch").IsEnabled=ready&&!dragging&&launchReason==null;
            Find<Button>("Launch").ToolTip=launchReason??"启动选中应用的 EXE（不保存配置）";
            Find<Button>("FirstPage").IsEnabled=Find<Button>("PreviousPage").IsEnabled=ready&&!dragging&&pageIndex>0;
            Find<Button>("NextPage").IsEnabled=Find<Button>("LastPage").IsEnabled=ready&&!dragging&&pageIndex<PageCount-1;
            Find<ComboBox>("PageSize").IsEnabled=!busy&&!dragging;
            Find<TextBlock>("PageCounts").Text=appliedQuery.Length==0?"共 "+matchedCount+" 条":"匹配 "+matchedCount+" / 共 "+rows.Count+" 条";
            Find<TextBlock>("PageLabel").Text="第 "+(matchedCount==0?0:pageIndex+1)+" / "+(matchedCount==0?0:PageCount)+" 页";
            Find<Button>("Pin").IsEnabled=ready&&selected>0;Find<Button>("Move").IsEnabled=ready&&selected>0;
            Find<Button>("Delete").IsEnabled=ready&&selected==1;
            Find<Button>("BatchDelete").IsEnabled=ready&&selected>1;
            bool allPinned=ready&&selected>0&&Selected().All(Session.Current.Pins.Contains);
            Find<Button>("Pin").Content=allPinned?"取消固定":"固定";
            Find<Button>("Undo").IsEnabled=ready&&Session.CanUndo;Find<Button>("Redo").IsEnabled=ready&&Session.CanRedo;
            Find<Button>("Sort").IsEnabled=ready&&rows.Count>1;Find<Button>("ChooseConfig").IsEnabled=!busy;Find<Button>("More").IsEnabled=!busy;
            Find<Button>("SaveOnly").IsEnabled=ready&&!configIssue&&!targetRunning;
            Find<Button>("SaveOnly").ToolTip=targetRunning?"Magpie 正在运行，请使用右侧“保存并重启”。":"保存排序、固定状态和删除操作，不启动程序";
            Find<Button>("SaveRestart").IsEnabled=ready&&!configIssue&&File.Exists(exe);
            Find<Button>("SaveRestart").Content=busy?"正在处理…":targetRunning?"保存并重启 Magpie":"保存并启动 Magpie";
            grid.IsEnabled=!busy;search.IsEnabled=!busy;
            Find<TextBlock>("Counts").Text=Session==null?"默认配置始终保留":String.Format("已选 {0} · 固定 {1}",selected,Session.Current.Pins.Count)+(Session.Current.Deleted.Count>0?" · 待删除 "+Session.Current.Deleted.Count:"")+" · 显示 "+view.Cast<object>().Count();
            Find<TextBlock>("Empty").Visibility=grid.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
            Find<TextBlock>("Empty").Text=Session==null?"选择配置文件，开始整理应用":rows.Count==0?(Session.Current.Deleted.Count>0?"应用已全部标记删除；可撤销，保存后生效，默认配置保留":"还没有应用配置；在 Magpie 中添加后会自动出现"):"没有匹配的应用，试试其他名称或路径";
            Find<TextBlock>("Counts").ToolTip=Find<TextBlock>("Counts").Text;
            Window.Title="Magpie 配置管理 · V6"+(Session!=null&&Session.Dirty?"  • 未保存":"");
        }
        public void Edit(Action<Layout> action){if(Session==null||busy)return;if(Session.Edit(action)){RefreshRows(true);SetStatus("调整尚未保存。可撤销，或保存并启动 / 重启 Magpie。");}}
        void TogglePin(){var keys=Selected();if(keys.Count==0)return;bool pin=!keys.All(Session.Current.Pins.Contains);Edit(l=>l.Pin(keys,pin));}
        internal void DeleteSelected(bool batch,Func<IList<ProfileEntry>,bool> confirm){
            if(Session==null||busy||modal)return;
            var selected=new HashSet<string>(Selected());
            selected.IntersectWith(view.Cast<RowModel>().Select(r=>r.Key));
            var keys=Session.Current.Order.Where(selected.Contains).ToList();
            if(batch?keys.Count<2:keys.Count!=1)return;
            var entries=Session.Document.Entries.Skip(1).ToDictionary(p=>p.Key);
            modal=true;
            try{
                if(!confirm(keys.Select(k=>entries[k]).ToList()))return;
                Edit(l=>l.Delete(keys));
                SetStatus("已标记删除 "+keys.Count+" 个应用配置；保存后生效，可撤销。程序文件未删除。");
            }finally{modal=false;pollDue=DateTime.UtcNow;}
        }
        void Undo(){if(Session==null||busy)return;Session.Undo();RefreshRows(false);SetStatus("已撤销；新增应用和最新参数仍保留。");}
        void Redo(){if(Session==null||busy)return;Session.Redo();RefreshRows(false);SetStatus("已重做。");}
        void Menu(Button anchor,IEnumerable<MenuItem> items){var menu=new ContextMenu{Resources=Window.Resources};foreach(var item in items)menu.Items.Add(item);menu.PlacementTarget=anchor;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;}
        MenuItem Item(string title,Action action,bool enabled){var item=new MenuItem{Header=title,IsEnabled=enabled};item.Click+=delegate{Guard(action);};return item;}
        void ShowSort(){Menu(Find<Button>("Sort"),new[]{Item("普通应用：按名称升序",delegate{Sort(false);},true),Item("普通应用：按名称降序",delegate{Sort(true);},true)});}
        void Sort(bool descending){if(search.Text.Trim().Length>0&&MessageBox.Show(Window,"将整理全部普通应用，包括搜索隐藏项；固定区顺序不变。继续？","排序范围",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;Edit(l=>l.Sort(Session.Document,descending));}
        void ShowMove(){var keys=Selected();Menu(Find<Button>("Move"),new[]{
            Item("向上移动  Alt+↑",delegate{Edit(l=>l.Step(keys,-1));},true),Item("向下移动  Alt+↓",delegate{Edit(l=>l.Step(keys,1));},true),
            Item("移到整个列表顶部（需要时自动固定）",delegate{Edit(l=>l.AbsoluteEdge(keys,true));},true),
            Item("移到整个列表底部（取消固定）",delegate{Edit(l=>l.AbsoluteEdge(keys,false));},true),
            Item("移到指定应用之前…",delegate{modal=true;try{string target=Dialogs.ChooseTarget(Window,Session,keys);if(target!=null)Edit(l=>l.Drop(keys,target));}finally{modal=false;}},true)
        });}
        void ShowMore(){Menu(Find<Button>("More"),new[]{
            Item("立即同步最新配置",delegate{pollDue=DateTime.UtcNow;},Session!=null),
            Item("恢复备份中的顺序…",Restore,Session!=null),
            Item("放弃未保存的调整",delegate{if(ConfirmDiscard()){Session.Discard();RefreshRows(false);SetStatus("已恢复已保存的列表及固定状态，待删除操作已放弃。");}},Session!=null&&Session.Dirty),
            Item("打开备份文件夹",delegate{string path=Path.Combine(root,"data",Storage.Scope(Session.Document.FilePath),"backups");Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});},Session!=null),
            Item("启动 / 显示 Magpie（不保存）",delegate{if(File.Exists(exe))Process.Start(new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=true});},File.Exists(exe)),
            Item("使用说明",delegate{Process.Start(new ProcessStartInfo(Path.Combine(root,"使用说明.txt")){UseShellExecute=true});},File.Exists(Path.Combine(root,"使用说明.txt")))
        });}
        void Restore(){var dialog=new OpenFileDialog {Title="恢复顺序：保留当前参数和新应用",Filter="配置备份|*.json",InitialDirectory=Path.Combine(root,"data",Storage.Scope(Session.Document.FilePath),"backups")};modal=true;try{if(dialog.ShowDialog(Window)==true){Session.RestoreOrder(dialog.FileName);RefreshRows(false);SetStatus("备份顺序已载入预览；保存后生效，参数未回退。");}}finally{modal=false;}}
        public async Task Save(bool restart){
            if(Session==null||busy)return;
            busy=true;UpdateState();
            try{
                while(syncing)await Task.Delay(40);
                if(restart){var host=new MagpieHost(exe,Session.Document.FilePath,SetStatus);await RestartCoordinator.Run(Session,host,SetStatus);SetStatus("已保存并启动 Magpie，继续添加应用时此列表会自动同步。");}
                else{if(Storage.IsRunning())throw new InvalidOperationException("Magpie 正在运行，请使用“保存并重启 Magpie”。");Session.Save(Storage.IsRunning);SetStatus("排序、固定状态及删除操作已保存，备份已生成。");}
                configIssue=false;RefreshRows(false);SavePreferences();
            }catch(Exception ex){
                string extra="";
                try{if(restart&&ProcessControl.Find(exe).Count==0)extra=Session.Dirty?"\n\nMagpie 当前已退出，调整仍保留。可重试，或在“更多”中启动 Magpie。":"\n\n配置已经保存，Magpie 当前未运行。可在“更多”中重新启动。";}catch{}
                Error(new InvalidOperationException(ex.Message+extra,ex));RefreshRows(false);
            }
            finally{busy=false;lastProcess=DateTime.MinValue;try{targetRunning=File.Exists(exe)&&ProcessControl.Find(exe).Count>0;}catch{}UpdateState();}
        }
        static T Ancestor<T>(DependencyObject child) where T:DependencyObject {while(child!=null){var typed=child as T;if(typed!=null)return typed;child=VisualTreeHelper.GetParent(child);}return null;}
        public static T Descendant<T>(DependencyObject parent) where T:DependencyObject {for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=VisualTreeHelper.GetChild(parent,i);var t=child as T;if(t!=null)return t;var nested=Descendant<T>(child);if(nested!=null)return nested;}return null;}
        void RightClick(object sender,MouseButtonEventArgs e){var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);if(row==null)return;var model=(RowModel)row.Item;if(!grid.SelectedItems.Contains(model)){grid.SelectedItems.Clear();grid.SelectedItems.Add(model);}var menu=new ContextMenu{Resources=Window.Resources};menu.Items.Add(Item("固定 / 取消固定",TogglePin,true));menu.Items.Add(Item("移动到…",ShowMove,true));menu.Items.Add(Item("复制应用名称",delegate{Clipboard.SetText(String.Join(Environment.NewLine,grid.SelectedItems.Cast<RowModel>().Select(r=>r.Name)));},true));menu.Items.Add(Item("复制程序路径",delegate{Clipboard.SetText(String.Join(Environment.NewLine,grid.SelectedItems.Cast<RowModel>().Select(r=>r.Path)));},true));menu.Items.Add(Item("在资源管理器中定位",delegate{Reveal(model.Key);},true));grid.ContextMenu=menu;}
        internal bool IsPathColumn(DataGridColumn column){return Object.ReferenceEquals(column,Window.FindName("PathColumn"));}
        void DoubleClick(object sender,MouseButtonEventArgs e){var cell=Ancestor<DataGridCell>(e.OriginalSource as DependencyObject);var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);if(cell!=null&&row!=null&&IsPathColumn(cell.Column)){dragAnchor=null;Guard(delegate{Reveal(((RowModel)row.Item).Key);});e.Handled=true;}}
        void Reveal(string key){ProcessControl.Reveal(Session.Document.Entries.First(p=>p.Key==key));}
        void KeyDown(object sender,KeyEventArgs e){
            if(busy)return;bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0,alt=(Keyboard.Modifiers&ModifierKeys.Alt)!=0;
            if(ctrl&&e.Key==Key.F){search.Focus();search.SelectAll();e.Handled=true;return;}
            if(e.Key==Key.Escape&&!dragging){search.Clear();e.Handled=true;return;}
            if(search.IsKeyboardFocusWithin||Find<ComboBox>("PageSize").IsKeyboardFocusWithin)return;
            if(ctrl&&e.Key==Key.Z){Undo();e.Handled=true;}else if(ctrl&&e.Key==Key.Y){Redo();e.Handled=true;}
            else if(ctrl&&e.Key==Key.A){grid.SelectAll();e.Handled=true;}
            else if(alt&&(e.SystemKey==Key.Up||e.SystemKey==Key.Down)){var keys=Selected();Edit(l=>l.Step(keys,e.SystemKey==Key.Up?-1:1));e.Handled=true;}
        }
        void MouseDown(object sender,MouseButtonEventArgs e){
            dragAnchor=null;collapseSelection=null;if(busy||e.ClickCount!=1)return;
            var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);var cell=Ancestor<DataGridCell>(e.OriginalSource as DependencyObject);
            if(row==null||cell==null)return;var model=(RowModel)row.Item;
            mouseDown=e.GetPosition(grid);dragAnchor=model.Key;
            if(grid.SelectedItems.Contains(model)&&grid.SelectedItems.Count>1&&Keyboard.Modifiers==ModifierKeys.None){collapseSelection=model.Key;e.Handled=true;grid.Focus();}
        }
        void MouseUp(object sender,MouseButtonEventArgs e){if(collapseSelection!=null&&!dragging){var row=rows.FirstOrDefault(r=>r.Key==collapseSelection);grid.SelectedItems.Clear();if(row!=null)grid.SelectedItems.Add(row);}dragAnchor=null;collapseSelection=null;}
        void MouseMove(object sender,MouseEventArgs e){
            if(dragAnchor==null||e.LeftButton!=MouseButtonState.Pressed||dragging||busy)return;
            Point p=e.GetPosition(grid);if(Math.Abs(p.X-mouseDown.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-mouseDown.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            if(search.Text.Trim().Length>0){SetStatus("拖拽前请清空搜索；筛选状态仍可使用“移动到…”和固定功能。");dragAnchor=null;return;}
            dragSelection=Selected();if(!dragSelection.Contains(dragAnchor))dragSelection=new List<string>{dragAnchor};
            dragging=true;UpdateState();pageHoverSince=DateTime.MinValue;pageHoverDirection=0;dragPoint=p;dragTimer.Start();collapseSelection=null;adorners=AdornerLayer.GetAdornerLayer(grid);line=new InsertionLine(grid);if(adorners!=null)adorners.Add(line);
            Find<Border>("DragHint").Visibility=Visibility.Visible;Find<TextBlock>("InteractionHint").Text="拖到表头：整个列表最前 · 拖到其他行：在该行前后插入";
            try{DragDrop.DoDragDrop(grid,new DataObject(dragFormat,"move"),DragDropEffects.Move);}
            finally{Find<Border>("DragHint").Visibility=Visibility.Collapsed;dragTimer.Stop();if(adorners!=null&&line!=null)adorners.Remove(line);line=null;dragging=false;dragAnchor=null;dragSelection=null;UpdateState();Find<TextBlock>("InteractionHint").Text="拖动调整顺序 · Ctrl / Shift 多选 · 双击路径定位文件";pollDue=DateTime.UtcNow;}
        }
        sealed class DropTarget{public string Key;public bool After,Pin,AbsoluteTop;public double Y;}
        DropTarget Target(DragEventArgs e){
            Point point=e.GetPosition(grid);
            if(point.Y<36){
                string first=Session.Current.Order.FirstOrDefault(k=>!dragSelection.Contains(k));
                if(first==null)return null;
                return new DropTarget{Key=first,After=false,Pin=Session.Current.Pins.Count>0,Y=36,AbsoluteTop=true};
            }
            var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);
            if(row!=null){var model=row.Item as RowModel;if(model==null)return null;bool after=e.GetPosition(row).Y>row.ActualHeight/2;return new DropTarget{Key=model.Key,After=after,Pin=model.Pinned,Y=row.TranslatePoint(new Point(0,after?row.ActualHeight:0),grid).Y};}
            var last=pageRows.LastOrDefault();
            return new DropTarget{Key=pageIndex<PageCount-1&&last!=null?last.Key:null,After=true,Pin=pageIndex<PageCount-1&&last!=null&&last.Pinned,Y=Math.Min(grid.ActualHeight-3,e.GetPosition(grid).Y)};
        }
        void DragOver(object sender,DragEventArgs e){
            e.Handled=true;if(!dragging||!e.Data.GetDataPresent(dragFormat)){e.Effects=DragDropEffects.None;return;}
            var target=Target(e);if(target==null){e.Effects=DragDropEffects.None;return;}
            dragPoint=e.GetPosition(grid);e.Effects=DragDropEffects.Move;if(line!=null){line.Y=target.Y;line.Visibility=Visibility.Visible;line.InvalidateVisual();}
            bool pinChange=dragSelection.Any(k=>Session.Current.Pins.Contains(k)!=target.Pin);
            Find<TextBlock>("InteractionHint").Text=(target.Pin?"固定区":"普通区")+" · "+(target.AbsoluteTop?"整个列表最前":target.Key==null?"移到列表底部":(target.After?"放到目标之后":"放到目标之前"))+(pinChange?(target.Pin?" · 将自动固定所选应用":" · 将取消所选应用的固定"):"");
        }
        void AutoScrollDrag(){
            if(!dragging||dragPoint.X<0||dragPoint.X>grid.ActualWidth){pageHoverSince=DateTime.MinValue;return;}
            var scroll=Descendant<ScrollViewer>(grid);if(scroll==null)return;
            int direction=dragPoint.Y>=36&&dragPoint.Y<80?-1:dragPoint.Y>grid.ActualHeight-40&&dragPoint.Y<grid.ActualHeight?1:0;
            bool boundary=direction<0?scroll.VerticalOffset<=0.5:direction>0&&scroll.VerticalOffset>=scroll.ScrollableHeight-0.5;
            if(direction!=0&&!boundary)scroll.ScrollToVerticalOffset(scroll.VerticalOffset+direction*22);
            AdvanceDragEdge(direction,boundary,DateTime.UtcNow);
        }
        internal bool AdvanceDragEdge(int direction,bool boundary,DateTime now){
            if(!dragging||direction==0||!boundary||(direction<0?pageIndex==0:pageIndex>=PageCount-1)){
                pageHoverSince=DateTime.MinValue;pageHoverDirection=0;return false;
            }
            if(pageHoverDirection!=direction||pageHoverSince==DateTime.MinValue){pageHoverDirection=direction;pageHoverSince=now;return false;}
            if((now-pageHoverSince).TotalMilliseconds<750)return false;
            pageIndex+=direction;ApplyPage(new HashSet<string>(dragSelection),false);
            grid.UpdateLayout();var scroll=Descendant<ScrollViewer>(grid);if(scroll!=null){if(direction<0)scroll.ScrollToBottom();else scroll.ScrollToTop();}
            if(line!=null)line.Visibility=Visibility.Hidden;
            pageHoverSince=now;Find<TextBlock>("InteractionHint").Text="已翻到第 "+(pageIndex+1)+" 页 · 放到目标行前后 · 表头移到整个列表最前";
            return true;
        }
        void Drop(object sender,DragEventArgs e){e.Handled=true;if(!dragging||dragSelection==null||!e.Data.GetDataPresent(dragFormat))return;var target=Target(e);if(target==null)return;var selected=dragSelection.ToList();Guard(delegate{Edit(l=>{if(target.AbsoluteTop)l.AbsoluteEdge(selected,true);else l.Place(selected,target.Key,target.After,target.Pin);});});}
        public void Dispose(){if(closed)return;closed=true;timer.Stop();searchTimer.Stop();dragTimer.Stop();if(watcher!=null)watcher.Dispose();icons.Dispose();appearance.Dispose();}
    }
}
