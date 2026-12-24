using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

class Program
{
    static string interopDir;

    static void Main(string[] args)
    {
        interopDir = args[0];
        string filter = args.Length > 1 ? args[1] : "";
        var dlls = args.Length > 2 ? args[2].Split(';') : new[] { "Assembly-CSharp.dll" };
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string n = new AssemblyName(e.Name).Name + ".dll";
            string p = Path.Combine(interopDir, n);
            if (!File.Exists(p)) p = Path.Combine(interopDir, "..", "core", n);
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        var rx = new Regex(filter, RegexOptions.IgnoreCase);
        foreach (var dll in dlls) ScanOne(dll, rx);
    }

    static void ScanOne(string dll, Regex rx)
    {
        Assembly asm;
        try { asm = Assembly.LoadFrom(Path.Combine(interopDir, dll)); }
        catch (Exception e) { Console.WriteLine($"SKIP {dll}: {e.Message}"); return; }
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
        foreach (var t in types.OrderBy(t => t.Name))
        {
            bool nameHit = rx.IsMatch(t.Name);
            string[] methods;
            try
            {
                methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Where(m => m.DeclaringType == t).Select(m => m.Name).Distinct().ToArray();
            }
            catch { continue; }
            bool methodHit = methods.Any(m => rx.IsMatch(m));
            if (!nameHit && !methodHit) continue;
            if (Environment.GetEnvironmentVariable("SIGS") == "1")
            {
                Console.WriteLine($"== [{dll}] {t.FullName}");
                foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(m => m.DeclaringType == t))
                {
                    var ps = m.GetParameters();
                    Console.WriteLine($"   {m.ReturnType.Name} {m.Name}({string.Join(", ", ps.Select(p => p.ParameterType.Name + " " + p.Name))})");
                }
                var props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                foreach (var p in props) Console.WriteLine($"   PROP {p.PropertyType.Name} {p.Name}");
                var fields = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(f => f.IsPublic || Environment.GetEnvironmentVariable("ALLFIELDS") == "1");
                foreach (var f in fields) Console.WriteLine($"   FIELD {f.FieldType.Name} {f.Name}");
            }
            else
            {
                Console.WriteLine($"== [{dll}] {t.FullName}");
                Console.WriteLine("   " + string.Join(", ", methods.Take(50)));
            }
        }
    }
}
