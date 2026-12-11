using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MagpieProfileTool {
    public static class Integration {
        public static int Main(string[] args){
            string fixture=Path.GetFullPath(args[0]),exe=Path.Combine(fixture,"Magpie.exe"),config=Path.Combine(fixture,"config","config.json");
            try{Run(fixture,exe,config).GetAwaiter().GetResult();return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{foreach(var target in ProcessControl.Find(exe)){try{ProcessControl.RequestExit(target);}catch{}}}
        }
        static async Task Run(string fixture,string exe,string config){
            var session=new EditSession(Path.Combine(fixture,"tool-state"),config);string last=session.Current.Order.Last();session.Edit(l=>l.Pin(new[]{last},true));
            await ProcessControl.StartAsync(exe,false);var before=ProcessControl.Find(exe).Single();
            Console.WriteLine("PASS: isolated process starts and executable identity resolves");
            string actual=ProcessControl.ResolveConfig(exe);if(actual!=config)throw new Exception("Configuration binding failed");
            Console.WriteLine("PASS: selected process binds to its portable configuration");
            string text=File.ReadAllText(config,Encoding.UTF8).Replace("\"language\":0","\"language\":9");
            File.WriteAllText(Path.Combine(fixture,"exit-write.json"),text,new UTF8Encoding(false));
            await RestartCoordinator.Run(session,new MagpieHost(exe,config,Console.WriteLine),Console.WriteLine);
            var after=ProcessControl.Find(exe).Single();var result=ConfigDocument.Read(config);
            if(after.Id==before.Id||result.Entries[1].Key!=last||!result.Text.Contains("\"language\":9"))throw new Exception("Restart result mismatch");
            Console.WriteLine("PASS: real Windows quit message exits process; final write merged; replacement process started");
            if(!File.ReadAllText(Path.Combine(fixture,"lifecycle.log")).Contains("normal quit"))throw new Exception("No graceful quit");
            string deleted=session.Current.Order[1];session.Edit(l=>l.Delete(new[]{deleted}));
            await RestartCoordinator.Run(session,new MagpieHost(exe,config,Console.WriteLine),Console.WriteLine);
            result=ConfigDocument.Read(config);
            if(result.Entries.Any(p=>p.Key==deleted)||result.Entries[1].Key!=last||result.Entries.Count!=9||!result.Text.Contains("\"language\":9"))throw new Exception("Deletion restart mismatch");
            Console.WriteLine("PASS: deletion survives actual exit-time rewrite, restart and pinned-order merge");
            File.Delete(Path.Combine(fixture,"exit-write.json"));
            await ProcessControl.StopAsync(exe,Console.WriteLine);
            if(ProcessControl.Find(exe).Count!=0)throw new Exception("Cleanup failed");
            Console.WriteLine("PASS: isolated test process closed gracefully; original Magpie untouched");
        }
    }
}
