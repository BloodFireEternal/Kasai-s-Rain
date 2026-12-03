using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

// Lists every type, field, property and method (with signatures) of the game's assemblies, so code can be
// checked against what really exists instead of from memory.
class Program
{
    static void Main(string[] args)
    {
        string libDir = args[0], outFile = args[1];
        var dlls = Directory.GetFiles(libDir, "*.dll", SearchOption.AllDirectories);
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
        var paths = dlls.Concat(Directory.GetFiles(runtimeDir, "*.dll")).ToList();
        using var mlc = new MetadataLoadContext(new PathAssemblyResolver(paths));
        var sb = new StringBuilder();
        string[] wanted = { "RoR2.dll", "R2API.Skills.dll", "R2API.ContentManagement.dll", "R2API.Prefab.dll", "R2API.Networking.dll", "R2API.RecalculateStats.dll", "R2API.Language.dll", "Assembly-CSharp.dll" };
        foreach (var dll in dlls.Where(d => wanted.Contains(Path.GetFileName(d))).OrderBy(d => d))
        {
            Assembly asm;
            try { asm = mlc.LoadFromAssemblyPath(dll); } catch (Exception e) { sb.AppendLine("## failed " + dll + ": " + e.Message); continue; }
            sb.AppendLine("######## " + Path.GetFileName(dll));
            Type[] types;
            try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (var t in types.OrderBy(t => t.FullName))
            {
                if (t.FullName == null || t.FullName.Contains("<") || t.FullName.Contains("+<")) continue;
                string ns = t.Namespace ?? "";
                if (!(ns.StartsWith("RoR2") || ns.StartsWith("EntityStates") || ns.StartsWith("R2API"))) continue;
                string bt = ""; try { bt = t.BaseType != null ? " : " + t.BaseType.Name : ""; } catch { }
                sb.AppendLine(t.FullName + bt);
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                try { foreach (var f in t.GetFields(F)) { if (f.Name.Contains("<")) continue; sb.AppendLine("    " + (f.IsStatic ? "static " : "") + Safe(() => f.FieldType.Name) + " " + f.Name); } } catch { }
                try { foreach (var p in t.GetProperties(F)) sb.AppendLine("    prop " + Safe(() => p.PropertyType.Name) + " " + p.Name); } catch { }
                try
                {
                    foreach (var m in t.GetMethods(F))
                    {
                        if (m.Name.Contains("<") || m.IsSpecialName) continue;
                        var ps = string.Join(", ", m.GetParameters().Select(p => Safe(() => p.ParameterType.Name) + " " + p.Name));
                        sb.AppendLine("    " + (m.IsStatic ? "static " : "") + (m.IsPublic ? "" : m.IsFamily ? "protected " : "private ") + Safe(() => m.ReturnType.Name) + " " + m.Name + "(" + ps + ")");
                    }
                    foreach (var c in t.GetConstructors(F).Where(c => !c.IsStatic))
                        sb.AppendLine("    ctor(" + string.Join(", ", c.GetParameters().Select(p => Safe(() => p.ParameterType.Name) + " " + p.Name)) + ")");
                } catch { }
            }
        }
        File.WriteAllText(outFile, sb.ToString());
        Console.WriteLine("wrote " + outFile + " (" + sb.Length + " chars)");
    }
    static string Safe(Func<string> f) { try { return f(); } catch { return "?"; } }
}
