// Scans a compiled library without sources (e.g. Farseer) on the IL level with Cecil and
// records the external members it uses, with the same documentation comment IDs Roslyn
// produces, so source and IL results can be compared against one manifest.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Scanner
{
    internal sealed class IlScanner
    {
        private readonly ScanResult result;
        private readonly HashSet<string> translatedAssemblies;
        private readonly DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
        private readonly HashSet<string> seen = new HashSet<string>();

        // translated: names of all assemblies that are translated with the game (their members
        // are not external APIs).
        public IlScanner(ScanResult result, IEnumerable<string> translated, IEnumerable<string> searchDirs)
        {
            this.result = result;
            this.translatedAssemblies = new HashSet<string>(translated);
            foreach (var d in searchDirs) resolver.AddSearchDirectory(d);
        }

        // Scans the libraries, but only the code reachable from `rootIds` (the members of these
        // libraries that the game's sources use): calls, newobj, ldftn, static constructors of
        // used types and every virtual method of a type that is instantiated (conservative).
        public void ScanReachable(IEnumerable<string> assemblyPaths, IEnumerable<string> rootIds, out int reachable, out int total)
        {
            var asms = assemblyPaths.Select(p => AssemblyDefinition.ReadAssembly(p, new ReaderParameters { AssemblyResolver = resolver })).ToList();
            var byId = new Dictionary<string, List<MethodDefinition>>();
            var typeById = new Dictionary<string, TypeDefinition>();
            foreach (var asm in asms)
            foreach (var type in asm.MainModule.GetTypes())
            {
                typeById["T:" + DocId.TypeName(type)] = type;
                foreach (var m in type.Methods)
                {
                    var id = DocId.Member(m, x => x as TypeDefinition);
                    if (!byId.TryGetValue(id, out var list)) byId[id] = list = new List<MethodDefinition>();
                    list.Add(m);
                }
            }
            total = byId.Values.Sum(l => l.Count);

            var done = new HashSet<MethodDefinition>();
            var instantiated = new HashSet<TypeDefinition>();
            var initialized = new HashSet<TypeDefinition>();
            var work = new Queue<MethodDefinition>();
            void AddMethod(MethodDefinition m) { if (m != null && done.Add(m)) { work.Enqueue(m); AddType(m.DeclaringType, false); } }
            void AddType(TypeDefinition t, bool instance)
            {
                if (t == null) return;
                if (initialized.Add(t)) AddMethod(t.Methods.FirstOrDefault(x => x.IsConstructor && x.IsStatic));
                if (instance)
                    for (var x = t; x != null && x.Module.Assembly != null && asms.Contains(x.Module.Assembly); x = TryResolve(x.BaseType))
                    {
                        if (!instantiated.Add(x)) break;
                        foreach (var v in x.Methods.Where(v => v.IsVirtual)) AddMethod(v);
                        if (x.BaseType == null) break;
                    }
            }
            MethodDefinition Local(MethodReference mr)
            {
                if (mr is GenericInstanceMethod g) mr = g.ElementMethod;
                var declaring = mr.DeclaringType is TypeSpecification ts ? ts.ElementType : mr.DeclaringType;
                if (declaring == null || !IsTranslated(declaring)) return null;
                try { return mr.Resolve(); } catch (AssemblyResolutionException) { return null; }
            }

            foreach (var id in rootIds)
            {
                if (byId.TryGetValue(id, out var ms)) foreach (var m in ms) AddMethod(m);
                else if (id.StartsWith("P:") || id.StartsWith("E:"))
                {
                    // property / event: its accessors
                    var type = id.Substring(2, id.LastIndexOf('.') - 2);
                    var name = id.Substring(id.LastIndexOf('.') + 1).Split('(')[0];
                    if (typeById.TryGetValue("T:" + type, out var td))
                        foreach (var m in td.Methods.Where(m => m.IsSpecialName && m.Name.Length > name.Length && m.Name.EndsWith("_" + name)))
                            AddMethod(m);
                }
                else if (typeById.TryGetValue(id, out var t)) AddType(t, false);
            }

            while (work.Count > 0)
            {
                var m = work.Dequeue();
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    switch (ins.Operand)
                    {
                        case MethodReference mr:
                        {
                            var target = Local(mr);
                            if (target == null) break;
                            AddMethod(target);
                            if (ins.OpCode.Code == Code.Newobj) AddType(target.DeclaringType, true);
                            break;
                        }
                        case FieldReference fr when fr.DeclaringType != null && IsTranslated(fr.DeclaringType):
                            AddType(TryResolve(fr.DeclaringType), false);
                            break;
                        case TypeReference tr when ins.OpCode.Code == Code.Initobj || ins.OpCode.Code == Code.Box:
                            if (IsTranslated(tr)) AddType(TryResolve(tr), true);
                            break;
                    }
                }
            }
            reachable = done.Count;

            foreach (var m in done.OrderBy(x => x.FullName))
                ScanMethod(m, Path.GetFileName(m.Module.FileName));
        }

        private void ScanMethod(MethodDefinition m, string file)
        {
            // Asynchronous delegate invocation is never called (and not supported); skip it.
            if (m.IsRuntime && (m.Name == "BeginInvoke" || m.Name == "EndInvoke")) return;

            var type = m.DeclaringType;
            var typeLoc = file + "!" + type.FullName;
            RecordType(type.BaseType, typeLoc);
            foreach (var i in type.Interfaces) RecordType(i.InterfaceType, typeLoc);
            foreach (var f in type.Fields) RecordType(f.FieldType, typeLoc);

            var loc = file + "!" + type.FullName + "::" + m.Name;
            RecordType(m.ReturnType, loc);
            foreach (var p in m.Parameters) RecordType(p.ParameterType, loc);
            foreach (var o in m.Overrides) RecordMember(o, loc);
            if (m.IsVirtual && !m.IsNewSlot && type.BaseType != null) RecordOverride(type, m, loc);
            if (m.Name == "Finalize" && m.IsVirtual && !m.HasParameters) Feature("finalizer", true, loc);
            if (m.IsPInvokeImpl) Feature("P/Invoke into a native library", true, loc + " (" + m.PInvokeInfo?.Module?.Name + ")");
            if (!m.HasBody) return;

            foreach (var v in m.Body.Variables) RecordType(v.VariableType, loc);
            foreach (var h in m.Body.ExceptionHandlers)
                if (h.HandlerType == ExceptionHandlerType.Filter) Feature("exception filter (catch ... when)", false, loc);

            foreach (var ins in m.Body.Instructions)
            {
                switch (ins.Operand)
                {
                    case MemberReference mr when !(mr is TypeReference):
                        RecordMember(mr, loc);
                        break;
                    case TypeReference tr:
                        RecordType(tr, loc);
                        break;
                }
                if (ins.OpCode.Code == Code.Localloc) Feature("stackalloc", true, loc);
                else if (ins.OpCode.Code == Code.Calli) Feature("calli (function pointers)", true, loc);
            }
        }

        // A virtual method without newslot overrides a base method; if the base is external
        // the runtime has to provide it (and call it).
        private void RecordOverride(TypeDefinition type, MethodDefinition m, string loc)
        {
            var baseRef = type.BaseType;
            while (baseRef != null)
            {
                if (IsTranslated(baseRef))
                {
                    var baseDef = TryResolve(baseRef);
                    if (baseDef == null) return;
                    baseRef = baseDef.BaseType;
                    continue;
                }
                var bd = TryResolve(baseRef);
                var match = bd?.Methods.FirstOrDefault(x => x.Name == m.Name && x.IsVirtual &&
                    x.Parameters.Count == m.Parameters.Count &&
                    x.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(m.Parameters.Select(p => p.ParameterType.FullName)));
                if (match != null) { RecordMember(match, loc); return; }
                baseRef = bd?.BaseType;
            }
        }

        private void RecordType(TypeReference t, string loc)
        {
            while (t is TypeSpecification ts)
            {
                if (t is GenericInstanceType git)
                    foreach (var a in git.GenericArguments) RecordType(a, loc);
                t = ts.ElementType;
            }
            if (t == null || t is GenericParameter || IsTranslated(t)) return;
            Add("T:" + DocId.TypeName(t), t, loc);
        }

        private void RecordMember(MemberReference mr, string loc)
        {
            var declaring = mr.DeclaringType;
            RecordType(declaring, loc);
            if (mr is GenericInstanceMethod gim)
            {
                foreach (var a in gim.GenericArguments) RecordType(a, loc);
                mr = gim.ElementMethod;
            }
            if (declaring == null || IsTranslated(declaring)) return;
            var id = DocId.Member(mr, TryResolve);
            if (id != null) Add(id, declaring, loc);
        }

        private void Add(string id, TypeReference type, string loc)
        {
            if (!seen.Add(id + "|" + loc)) return;
            var ns = DocId.Namespace(type);
            result.Apis.Add(new ApiUse { Id = id, Area = SourceScanner.AreaOf(ns, AssemblyName(type)), Location = loc });
            if (ns == "System.Reflection" || ns.StartsWith("System.Reflection.")) Feature("reflection", true, loc + " (" + id + ")");
            else if (FeatureRules.IsThreading(ns, id))
                Feature("threads/tasks", true, loc + " (" + id + ")");
        }

        private bool IsTranslated(TypeReference t)
        {
            var name = AssemblyName(t);
            return name != null && translatedAssemblies.Contains(name);
        }

        private static string AssemblyName(TypeReference t)
        {
            while (t is TypeSpecification ts) t = ts.ElementType;
            while (t?.DeclaringType != null) t = t.DeclaringType;
            switch (t?.Scope)
            {
                case AssemblyNameReference a: return a.Name;
                case ModuleDefinition md: return md.Assembly.Name.Name;
                default: return null;
            }
        }

        private TypeDefinition TryResolve(TypeReference t)
        {
            try { return t.Resolve(); } catch (AssemblyResolutionException) { return null; }
        }

        private void Feature(string feature, bool blocking, string loc)
        {
            if (seen.Add("feature|" + feature + "|" + loc))
                result.Features.Add(new FeatureUse { Feature = feature, Blocking = blocking, Location = loc });
        }
    }

    // Documentation comment IDs (C# language specification, annex "Documentation comments",
    // "ID string format") for Cecil references.
    internal static class DocId
    {
        public static string Namespace(TypeReference t)
        {
            while (t is TypeSpecification ts) t = ts.ElementType;
            while (t.DeclaringType != null) t = t.DeclaringType;
            return t.Namespace;
        }

        // Type name as in "T:" IDs: Namespace.Outer`1.Inner
        public static string TypeName(TypeReference t)
        {
            if (t.DeclaringType != null) return TypeName(t.DeclaringType) + "." + t.Name;
            return string.IsNullOrEmpty(t.Namespace) ? t.Name : t.Namespace + "." + t.Name;
        }

        // Type as used in parameter lists: generic instances as Name{Args}, `0 / ``0, [], @, *
        public static string ParamType(TypeReference t)
        {
            switch (t)
            {
                case GenericParameter gp:
                    return (gp.Type == GenericParameterType.Method ? "``" : "`") + gp.Position;
                case ByReferenceType br: return ParamType(br.ElementType) + "@";
                case PointerType pt: return ParamType(pt.ElementType) + "*";
                case ArrayType at:
                    return ParamType(at.ElementType) + (at.IsVector ? "[]" : "[" + string.Join(",", Enumerable.Repeat("0:", at.Rank)) + "]");
                case RequiredModifierType rm: return ParamType(rm.ElementType);
                case OptionalModifierType om: return ParamType(om.ElementType);
                case PinnedType pn: return ParamType(pn.ElementType);
                case GenericInstanceType git:
                {
                    var name = TypeName(git.ElementType);
                    var tick = name.LastIndexOf('`');
                    if (tick >= 0) name = name.Substring(0, tick);
                    return name + "{" + string.Join(",", git.GenericArguments.Select(ParamType)) + "}";
                }
                default: return TypeName(t);
            }
        }

        public static string Member(MemberReference mr, System.Func<TypeReference, TypeDefinition> resolve)
        {
            var type = TypeName(mr.DeclaringType is TypeSpecification ts ? ts.ElementType : mr.DeclaringType);
            switch (mr)
            {
                case FieldReference f:
                    return "F:" + type + "." + f.Name;
                case MethodReference m:
                {
                    var name = m.Name;
                    // Accessors are reported as their property or event, like Roslyn does.
                    if (name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("add_") || name.StartsWith("remove_"))
                    {
                        var def = resolve(m.DeclaringType)?.Methods.FirstOrDefault(x => x.Name == m.Name && x.IsSpecialName);
                        if (def != null)
                        {
                            var prop = def.DeclaringType.Properties.FirstOrDefault(p => p.GetMethod == def || p.SetMethod == def);
                            if (prop != null)
                                return "P:" + type + "." + prop.Name + (prop.HasParameters ? "(" + string.Join(",", prop.Parameters.Select(p => ParamType(p.ParameterType))) + ")" : "");
                            var ev = def.DeclaringType.Events.FirstOrDefault(e => e.AddMethod == def || e.RemoveMethod == def);
                            if (ev != null) return "E:" + type + "." + ev.Name;
                        }
                    }
                    name = name == ".ctor" ? "#ctor" : name == ".cctor" ? "#cctor" : name;
                    if (m.HasGenericParameters) name += "``" + m.GenericParameters.Count;
                    var id = "M:" + type + "." + name;
                    if (m.HasParameters) id += "(" + string.Join(",", m.Parameters.Select(p => ParamType(p.ParameterType))) + ")";
                    if (m.Name == "op_Implicit" || m.Name == "op_Explicit") id += "~" + ParamType(m.ReturnType);
                    return id;
                }
                default:
                    return null;
            }
        }
    }
}
