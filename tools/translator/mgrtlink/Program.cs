// mgrtlink: IL-to-IL passes that prepare an assembly for IL2C.
//
//   mgrtlink <input.dll> <output.dll> [--lib library.dll]... [--entry] [--verbose]
//
//   --lib    a library to link in (mini BCL, XNA framework, ...); --bcl is the same
//   --entry  adds Mgrt.Entry.Run(), which calls Main (for the runtime's C main)
//   --assets <file>  writes the asset names the game loads (see ContentAssets.cs)
//
// Monomorphizes generics and links in the used parts of our mini BCL (see Monomorphizer.cs).
// Planned: merging further assemblies (framework, Farseer), removing unused code.

using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace Mgrt.Link
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            string input = null, output = null;
            var libPaths = new System.Collections.Generic.List<string>();
            bool verbose = false, entry = false;
            string assetsFile = null, readersFile = null;
            bool assetsOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--bcl" || args[i] == "--lib") && i + 1 < args.Length) libPaths.Add(args[++i]);
                else if (args[i] == "--verbose") verbose = true;
                else if (args[i] == "--entry") entry = true;
                else if (args[i] == "--assets" && i + 1 < args.Length) assetsFile = args[++i];
                else if (args[i] == "--readers" && i + 1 < args.Length) readersFile = args[++i];
                else if (args[i] == "--assets-only") assetsOnly = true;
                else if (input == null) input = args[i];
                else if (output == null) output = args[i];
                else { input = null; break; }
            }
            if (input == null || output == null)
            {
                Console.Error.WriteLine("usage: mgrtlink <input.dll> <output.dll> [--lib library.dll]... [--entry] [--verbose]");
                return 2;
            }

            input = Path.GetFullPath(input);
            output = Path.GetFullPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(input));
            foreach (var lib in libPaths) resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(lib)));
            // .NET's own assemblies, to look at base classes and interfaces of the BCL.
            resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
            var hasSymbols = File.Exists(Path.ChangeExtension(input, ".pdb"));

            try
            {
                // with their PDBs, where there are any: the source lines of the methods taken from them
                var libs = libPaths.Select(p => AssemblyDefinition.ReadAssembly(Path.GetFullPath(p),
                    new ReaderParameters { AssemblyResolver = resolver, InMemory = true,
                        ReadSymbols = File.Exists(Path.ChangeExtension(Path.GetFullPath(p), ".pdb")) })).ToList();
                using (var asm = AssemblyDefinition.ReadAssembly(input,
                    new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = hasSymbols, InMemory = true }))
                {
                    if (assetsFile != null) ContentAssets.Write(asm.MainModule, assetsFile);
                    if (assetsOnly) return 0;   // the content pipeline's list, before the content is built
                    if (entry)
                    {
                        Entry.Add(asm.MainModule);
                        // readers for the XNB content (xnapipe --readers-out), before unused code goes
                        ContentReaders.Add(asm.MainModule, libs.Select(l => l.MainModule),
                            readersFile != null && File.Exists(readersFile)
                                ? File.ReadAllLines(readersFile).Where(l => l.Trim().Length > 0).ToList()
                                : new System.Collections.Generic.List<string>());
                        var pruned = DeadCode.Prune(asm.MainModule);
                        if (verbose) Console.WriteLine($"mgrtlink: {pruned} unreachable game methods");
                    }
                    // String + char as .NET 8's compiler emits it (spans; SpanConcat.cs).
                    SpanConcat.Run(asm.MainModule);
                    foreach (var lib in libs) SpanConcat.Run(lib.MainModule);
                    new MdArrays(asm.MainModule, libs.Select(l => l.MainModule)).Run();
                    // Libraries (Farseer) have multidimensional arrays too.
                    foreach (var lib in libs)
                        new MdArrays(lib.MainModule, libs.Select(l => l.MainModule)).Run();
                    // T[] used as IEnumerable<T> / IList<T> (ArrayInterfaces.cs).
                    new ArrayInterfaces(asm.MainModule, libs.Select(l => l.MainModule)).Run();
                    foreach (var lib in libs)
                        new ArrayInterfaces(lib.MainModule, libs.Select(l => l.MainModule)).Run();
                    var mono = new Monomorphizer(asm.MainModule, libs.Select(l => l.MainModule));
                    mono.Run();
                    Normalizer.Run(asm.MainModule);

                    asm.Write(output, new WriterParameters { WriteSymbols = hasSymbols });

                    // The libraries must be fully copied in; a reference to one in the output is a
                    // bug in mgrtlink. (Checked on the written file: GetTypeReferences of the module
                    // in memory still lists the references of the input.)
                    var libNames = libs.Select(l => l.Name.Name).ToHashSet();
                    // MonoGame/XNA: their types are all mapped to framework/xna by name.
                    libNames.Add("MonoGame.Framework");
                    libNames.Add("Microsoft.Xna.Framework");
                    libNames.Add("Microsoft.Xna.Framework.Game");
                    libNames.Add("Microsoft.Xna.Framework.Graphics");
                    using (var written = AssemblyDefinition.ReadAssembly(output))
                    {
                        var leftover = written.MainModule.GetTypeReferences()
                            .FirstOrDefault(t => t.Scope is AssemblyNameReference a && libNames.Contains(a.Name));
                        if (leftover != null)
                            throw new LinkException($"Reference to a linked library left over: {leftover.FullName}" + FindUse(written.MainModule, libNames));
                    }
                    Console.WriteLine($"mgrtlink: {Path.GetFileName(input)}: {mono.GenericTypeCopies} generic type copies, " +
                        $"{mono.MethodCopies} generic method copies, {mono.BclTypeCopies} types from libraries");
                    if (verbose)
                    {
                        foreach (var n in mono.CopiedTypeNames) Console.WriteLine("  type   " + n);
                        foreach (var n in mono.CopiedMethodNames) Console.WriteLine("  method " + n);
                    }
                }
            }
            catch (LinkException ex)
            {
                Console.Error.WriteLine($"mgrtlink: error: {ex.Message}");
                return 1;
            }
            return 0;
        }

        // Where a left-over library reference is used (for the error message).
        private static string FindUse(ModuleDefinition module, System.Collections.Generic.HashSet<string> libNames)
        {
            bool Bad(TypeReference t)
            {
                while (t is TypeSpecification ts)
                {
                    if (t is GenericInstanceType git && git.GenericArguments.Any(Bad)) return true;
                if (t is IModifierType mt && Bad(mt.ModifierType)) return true;
                    t = ts.ElementType;
                }
                return t != null && t.Scope is AssemblyNameReference a && libNames.Contains(a.Name);
            }
            foreach (var a in module.Assembly.CustomAttributes.Concat(module.CustomAttributes))
                if (Bad(a.AttributeType)) return " (assembly attribute)";
            foreach (var type in module.GetTypes())
            {
                foreach (var a in type.CustomAttributes)
                    if (Bad(a.AttributeType) || a.ConstructorArguments.Any(c => c.Value is TypeReference ct && Bad(ct))) return $" (attribute on {type.FullName})";
                foreach (var gp in type.GenericParameters.Concat(type.Methods.SelectMany(mm => mm.GenericParameters)))
                    foreach (var c in gp.Constraints) if (Bad(c.ConstraintType)) return $" (constraint in {type.FullName})";
                foreach (var pr in type.Properties) if (Bad(pr.PropertyType)) return $" (property {pr.FullName})";
                foreach (var ev in type.Events) if (Bad(ev.EventType)) return $" (event {ev.FullName})";
                if (type.BaseType != null && Bad(type.BaseType)) return $" (base type of {type.FullName})";
                foreach (var i in type.Interfaces) if (Bad(i.InterfaceType)) return $" (interface of {type.FullName})";
                foreach (var f in type.Fields) if (Bad(f.FieldType)) return $" (field {f.FullName})";
                foreach (var m in type.Methods)
                {
                    if (Bad(m.ReturnType) || m.Parameters.Any(p => Bad(p.ParameterType))) return $" (signature of {m.FullName})";
                    if (m.Overrides.Any(o => Bad(o.DeclaringType))) return $" (override of {m.FullName})";
                    foreach (var a in m.CustomAttributes.Concat(m.Parameters.SelectMany(p => p.CustomAttributes)))
                        if (Bad(a.AttributeType) || a.ConstructorArguments.Any(c => c.Value is TypeReference ct && Bad(ct))) return $" (attribute on {m.FullName})";
                    if (!m.HasBody) continue;
                    foreach (var h in m.Body.ExceptionHandlers) if (h.CatchType != null && Bad(h.CatchType)) return $" (catch in {m.FullName})";
                    foreach (var v in m.Body.Variables) if (Bad(v.VariableType)) return $" (local of {m.FullName})";
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.Operand is TypeReference tr && Bad(tr)) return $" ({ins.OpCode} in {m.FullName})";
                        if (ins.Operand is MemberReference mr && mr.DeclaringType != null && Bad(mr.DeclaringType)) return $" ({ins.OpCode} {mr.FullName} in {m.FullName})";
                        if (ins.Operand is MethodReference mref && (Bad(mref.ReturnType) || mref.Parameters.Any(p => Bad(p.ParameterType)))) return $" ({ins.OpCode} {mref.FullName} in {m.FullName})";
                        if (ins.Operand is GenericInstanceMethod gim && gim.GenericArguments.Any(Bad)) return $" ({ins.OpCode} {gim.FullName} in {m.FullName})";
                        if (ins.Operand is MethodReference mr2 && mr2.GetElementMethod() is MethodReference em && em != mr2 && Bad(em.DeclaringType)) return $" ({ins.OpCode} {mr2.FullName} in {m.FullName})";
                        if (ins.Operand is FieldReference fref && Bad(fref.FieldType)) return $" ({ins.OpCode} {fref.FullName} in {m.FullName})";
                    }
                }
            }
            return "";
        }
    }
}
