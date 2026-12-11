using System;
using System.IO;
public static class LaunchProbe {
    public static void Main() {
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launched.txt"),Environment.CurrentDirectory);
    }
}
