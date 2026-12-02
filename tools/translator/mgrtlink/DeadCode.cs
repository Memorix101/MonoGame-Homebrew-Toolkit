// Unreachable code of the game: methods that no path from Main reaches (code only called under
// "#if DEBUG", helpers the game never uses) get a body that throws before linking, so what
// they reference (a debug overlay library, BCL members the runtime lacks) is not linked in and
// not translated. The new body throws InvalidOperationException naming the method, should the
// analysis ever be wrong.
//
// Conservative: roots are the entry point, every static constructor, every virtual method of
// the game's types (overrides of library methods such as Game.Update and interface
// implementations are called from library code), and every method whose address is taken
// (ldftn/ldvirtftn: delegates, events). From there calls, newobj and ldftn are followed
// within the game's module. Generic methods and methods of generic types are always kept.

using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal static class DeadCode
    {
        public static int Prune(ModuleDefinition module)
        {
            var all = module.GetTypes().SelectMany(t => t.Methods).ToList();
            var reached = new HashSet<MethodDefinition>();
            var work = new Stack<MethodDefinition>();

            void Reach(MethodDefinition m)
            {
                if (m != null && m.Module == module && reached.Add(m)) work.Push(m);
            }

            Reach(module.EntryPoint);
            foreach (var m in all)
            {
                if (m.IsConstructor && m.IsStatic) Reach(m);
                else if (m.IsVirtual) Reach(m);
                else if (m.HasGenericParameters || m.DeclaringType.HasGenericParameters) Reach(m);
                else if (m.DeclaringType.Namespace == "Mgrt") Reach(m);   // Entry.Run
            }
            // Methods whose address is taken anywhere.
            foreach (var m in all.Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                    if ((ins.OpCode == OpCodes.Ldftn || ins.OpCode == OpCodes.Ldvirtftn) && ins.Operand is MethodReference r)
                        Reach(Resolve(r, module));

            while (work.Count > 0)
            {
                var m = work.Pop();
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.Operand is MethodReference r)
                    {
                        var target = Resolve(r, module);
                        Reach(target);
                        // A constructor reaches the field initializers' type constructors (kept as roots).
                    }
                }
            }

            var ctor = module.ImportReference(
                typeof(System.InvalidOperationException).GetConstructor(new[] { typeof(string) }));
            int pruned = 0;
            foreach (var m in all)
            {
                if (reached.Contains(m) || !m.HasBody || m.IsAbstract) continue;
                var body = m.Body;
                body.Instructions.Clear();
                body.ExceptionHandlers.Clear();
                body.Variables.Clear();
                var il = body.GetILProcessor();
                il.Emit(OpCodes.Ldstr, "mgrtlink: unreachable code called: " + m.FullName);
                il.Emit(OpCodes.Newobj, ctor);
                il.Emit(OpCodes.Throw);
                pruned++;
            }
            return pruned;
        }

        private static MethodDefinition Resolve(MethodReference r, ModuleDefinition module)
        {
            if (r is MethodDefinition d) return d;
            var element = r.GetElementMethod();
            if (element is MethodDefinition ed) return ed;
            if (element.DeclaringType.Scope != module && element.DeclaringType.Module != module) return null;
            try { return element.Resolve(); } catch (AssemblyResolutionException) { return null; }
        }
    }
}
