// Manifest entries generated from the implementation itself, so manifest and implementation
// cannot drift apart:
// - the public API of a C# assembly (our mini BCL, later the XNA framework assembly)
// - the functions declared in the IL2C runtime headers (runtime/third_party/il2c/include),
//   whose names follow IL2C's mangling: System_String_Substring__System_Int32_System_Int32

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;

namespace Mgrt.Scanner
{
    internal static class ManifestSources
    {
        public static IEnumerable<string> FromAssembly(string assemblyPath)
        {
            var asm = AssemblyDefinition.ReadAssembly(assemblyPath);
            foreach (var t in asm.MainModule.GetTypes().Where(IsVisible).OrderBy(t => t.FullName))
            {
                yield return "T:" + DocId.TypeName(t);
                // [MgrtRedirect("System.Array")]: its static methods stand in for the target's.
                var redirect = t.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "MgrtRedirectAttribute");
                if (redirect != null)
                {
                    var from = DocId.TypeName(t) + ".";
                    var to = (string)redirect.ConstructorArguments[0].Value + ".";
                    foreach (var id in Members(t))
                        if (id.Length > 2 && id.Substring(2).StartsWith(from))
                            yield return id.Substring(0, 2) + to + id.Substring(2 + from.Length);
                }
                // The parameterless constructor of a struct (default value) always exists.
                if (t.IsValueType && !t.IsEnum) yield return "M:" + DocId.TypeName(t) + ".#ctor";
                foreach (var id in Members(t)) yield return id;
                // Members inherited from base classes in the same assembly are members of the
                // derived type too (StreamReader.ReadLine is TextReader.ReadLine here; .NET
                // overrides it, so games call StreamReader.ReadLine).
                for (var b = t.BaseType?.Resolve(); b != null && b.Module == t.Module; b = b.BaseType?.Resolve())
                {
                    var from = DocId.TypeName(b) + ".";
                    var to = DocId.TypeName(t) + ".";
                    foreach (var id in Members(b))
                        if (id.Length > 2 && id.Substring(2).StartsWith(from) && !id.Contains(".#ctor"))
                            yield return id.Substring(0, 2) + to + id.Substring(2 + from.Length);
                }
            }
        }

        private static IEnumerable<string> Members(TypeDefinition t)
        {
            {
                foreach (var m in t.Methods.Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly))
                {
                    if (m.IsGetter || m.IsSetter || m.IsAddOn || m.IsRemoveOn) continue;
                    yield return DocId.Member(m, x => x as TypeDefinition);
                }
                foreach (var p in t.Properties.Where(p => (p.GetMethod ?? p.SetMethod) is { } a && (a.IsPublic || a.IsFamily)))
                    yield return "P:" + DocId.TypeName(t) + "." + p.Name +
                        (p.HasParameters ? "(" + string.Join(",", p.Parameters.Select(x => DocId.ParamType(x.ParameterType))) + ")" : "");
                foreach (var f in t.Fields.Where(f => f.IsPublic || f.IsFamily))
                    yield return "F:" + DocId.TypeName(t) + "." + f.Name;
                foreach (var e in t.Events.Where(e => e.AddMethod != null && (e.AddMethod.IsPublic || e.AddMethod.IsFamily)))
                    yield return "E:" + DocId.TypeName(t) + "." + e.Name;
            }
        }

        private static bool IsVisible(TypeDefinition t)
        {
            for (var x = t; x != null; x = x.DeclaringType)
                if (!(x.IsPublic || x.IsNestedPublic || x.IsNestedFamily)) return false;
            return true;
        }

        // extern declarations and static inline definitions (exception constructors)
        private static readonly Regex Function = new Regex(@"^\s*(?:extern|static\s+inline)\s+(?:/\*[^*]*\*/\s*)*[\w\s\*\(\)]*?\b(System_\w+)\s*\(", RegexOptions.Multiline);
        private static readonly Regex Field = new Regex(@"^\s*extern\s+[\w\s\*]*?\b(System_\w+?)_REF__\s*;", RegexOptions.Multiline);

        public static IEnumerable<string> FromIl2cHeaders(string includeDir)
        {
            foreach (var header in Directory.GetFiles(Path.Combine(includeDir, "System"), "*.h", SearchOption.AllDirectories).OrderBy(h => h))
            {
                var rel = Path.GetRelativePath(includeDir, header);
                var typeName = Path.ChangeExtension(rel, null).Replace('/', '.').Replace('\\', '.');   // System.IO.IOException
                var prefix = typeName.Replace('.', '_') + "_";
                var text = File.ReadAllText(header);
                yield return "T:" + typeName;

                foreach (Match m in Function.Matches(text))
                {
                    var fn = m.Groups[1].Value;
                    if (!fn.StartsWith(prefix) || fn.EndsWith("__")) continue;   // helpers like ..._MarkHandler__
                    var id = MemberId(typeName, fn.Substring(prefix.Length));
                    if (id != null) yield return id;
                }
                foreach (Match m in Field.Matches(text))
                {
                    var name = m.Groups[1].Value;
                    if (name.StartsWith(prefix)) yield return "F:" + typeName + "." + name.Substring(prefix.Length);
                }
            }
        }

        // "Substring__System_Int32_System_Int32" -> M:System.String.Substring(System.Int32,System.Int32)
        private static string MemberId(string typeName, string mangled)
        {
            var sep = mangled.IndexOf("__");
            var name = sep >= 0 ? mangled.Substring(0, sep) : mangled;
            var pars = sep >= 0 ? mangled.Substring(sep + 2) : "";
            if (typeName == "System.Array" && name == "getLength") return "P:System.Array.Length";
            if (name == "_ctor") name = "#ctor";
            else if (name == "" && pars.StartsWith("ctor")) { name = "#ctor"; pars = pars.Substring(4).TrimStart('_'); }

            var types = new List<string>();
            if (pars.Length > 0)
            {
                // parameters are "System_X" separated by '_' before the next "System_"
                // "System_Array__X" is an array of X; protect it before splitting at "_System_".
                foreach (var p in Regex.Split(pars.Replace("System_Array__", "ARRAY~"), @"_(?=System_|ARRAY~)"))
                {
                    var t = p;
                    var suffix = "";
                    if (t.EndsWith("_REF")) { t = t.Substring(0, t.Length - 4); suffix = "@"; }
                    if (t.StartsWith("ARRAY~")) { t = t.Substring("ARRAY~".Length); suffix = "[]" + suffix; }
                    types.Add(t.Replace('_', '.') + suffix);
                }
            }

            if (name.StartsWith("get_") || name.StartsWith("set_"))
            {
                var prop = name.Substring(4);
                if (prop == "Chars") return "P:" + typeName + ".Chars(" + string.Join(",", types) + ")";
                return "P:" + typeName + "." + prop + (types.Count > (name.StartsWith("set_") ? 1 : 0) && name.StartsWith("get_") ? "(" + string.Join(",", types) + ")" : "");
            }
            if (name.StartsWith("add_") || name.StartsWith("remove_"))
                return "E:" + typeName + "." + name.Substring(name.IndexOf('_') + 1);
            return "M:" + typeName + "." + name + (types.Count > 0 ? "(" + string.Join(",", types) + ")" : "");
        }
    }
}
