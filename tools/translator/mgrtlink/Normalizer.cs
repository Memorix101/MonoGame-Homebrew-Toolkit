// Normalizes method bodies for IL2C after monomorphization.
//
// - Parameters that are assigned to (starg) are replaced by a local initialized from the
//   parameter. IL2C keeps object references of locals in the GC frame but not parameters, so a
//   new object stored into a parameter would be invisible to the GC; IL2C also has no starg.
// - `box T` / `unbox.any T` / `initobj T` that became reference types through monomorphization
//   are rewritten as the CLR defines them (ECMA-335 III.4.1, III.4.33, III.4.5): box is a
//   no-op, unbox.any a castclass, initobj stores null.
// - `constrained. T callvirt M` where T became a reference type is lowered to what the CLR
//   does for it (ECMA-335 III.2.1): dereference the receiver pointer and callvirt. IL2C only
//   implements the value type case. The arguments are spilled to locals to reach the receiver.
// - Short and long forms are rewritten to the shortest form (Cecil OptimizeMacros). IL2C only
//   implements some long forms (ldloc, stloc, ldloca, ldarga for more than 255 locals or args).

using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Mgrt.Link
{
    internal static class Normalizer
    {
        public static void Run(ModuleDefinition module)
        {
            foreach (var type in module.GetTypes())
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    Normalize(method);
        }

        private static void Normalize(MethodDefinition method)
        {
            var body = method.Body;
            body.SimplifyMacros();   // every ldarg/starg/ldloc/... now has an operand

            foreach (var ins in body.Instructions)
            {
                if (ins.OpCode.Code == Code.Box && !IsValueType((TypeReference)ins.Operand))
                {
                    ins.OpCode = OpCodes.Nop;
                    ins.Operand = null;
                }
                else if (ins.OpCode.Code == Code.Unbox_Any && !IsValueType((TypeReference)ins.Operand))
                {
                    ins.OpCode = OpCodes.Castclass;
                }
                // The runtime's delegates have Object's vtable: GetInvocationList is a plain
                // function there (IL2C fix 43).
                else if (ins.OpCode.Code == Code.Callvirt && ins.Operand is MethodReference d &&
                         d.Name == "GetInvocationList" && d.DeclaringType.FullName == "System.Delegate")
                {
                    ins.OpCode = OpCodes.Call;
                }
            }

            // `initobj T` (default(T)) with a reference type T stores null (ECMA-335 III.4.5).
            var ilp = body.GetILProcessor();
            foreach (var ins in body.Instructions.ToList())
            {
                if (ins.OpCode.Code == Code.Initobj && !IsValueType((TypeReference)ins.Operand))
                {
                    ins.OpCode = OpCodes.Ldnull;
                    ins.Operand = null;
                    ilp.InsertAfter(ins, ilp.Create(OpCodes.Stind_Ref));
                }
            }

            var written = body.Instructions
                .Where(i => i.OpCode.Code == Code.Starg)
                .Select(i => (ParameterDefinition)i.Operand)
                .Distinct()
                .ToList();

            if (written.Count > 0)
            {
                var il = body.GetILProcessor();
                var first = body.Instructions[0];
                foreach (var p in written)
                {
                    var local = new VariableDefinition(p.ParameterType);
                    body.Variables.Add(local);
                    foreach (var ins in body.Instructions)
                    {
                        if (ins.Operand != p) continue;
                        switch (ins.OpCode.Code)
                        {
                            case Code.Ldarg: ins.OpCode = OpCodes.Ldloc; ins.Operand = local; break;
                            case Code.Ldarga: ins.OpCode = OpCodes.Ldloca; ins.Operand = local; break;
                            case Code.Starg: ins.OpCode = OpCodes.Stloc; ins.Operand = local; break;
                        }
                    }
                    il.InsertBefore(first, il.Create(OpCodes.Ldarg, p));
                    il.InsertBefore(first, il.Create(OpCodes.Stloc, local));
                }
                body.InitLocals = true;
            }

            LowerConstrainedOnReferenceTypes(body);

            body.OptimizeMacros();
        }

        private static void LowerConstrainedOnReferenceTypes(MethodBody body)
        {
            var il = body.GetILProcessor();
            foreach (var prefix in body.Instructions.ToList())
            {
                if (prefix.OpCode.Code != Code.Constrained || IsValueType((TypeReference)prefix.Operand))
                    continue;
                var call = prefix.Next;
                var callee = (MethodReference)call.Operand;

                var temps = callee.Parameters.Select(p =>
                {
                    if (p.ParameterType.ContainsGenericParameter)
                        throw new LinkException($"constrained call with generic parameter types not supported: {callee.FullName}");
                    var v = new VariableDefinition(p.ParameterType);
                    body.Variables.Add(v);
                    return v;
                }).ToList();

                // The prefix instruction becomes the first instruction of the sequence, so branch
                // targets that point at it stay valid.
                var seq = new List<Instruction>();
                for (int i = temps.Count - 1; i >= 0; i--) seq.Add(il.Create(OpCodes.Stloc, temps[i]));
                seq.Add(il.Create(OpCodes.Ldind_Ref));
                foreach (var t in temps) seq.Add(il.Create(OpCodes.Ldloc, t));

                prefix.OpCode = seq[0].OpCode;
                prefix.Operand = seq[0].Operand;
                var last = prefix;
                foreach (var ins in seq.Skip(1))
                {
                    il.InsertAfter(last, ins);
                    last = ins;
                }
            }
        }

        private static bool IsValueType(TypeReference t)
        {
            if (t is GenericParameter) return true; // not expected after monomorphization; keep the box
            if (t is ArrayType || t is ByReferenceType || t is PointerType) return false;   // Resolve() gives the element type
            if (t is TypeDefinition td) return td.IsValueType;
            if (t.IsValueType) return true;
            var resolved = t.Resolve();
            return resolved != null && resolved.IsValueType;
        }
    }
}
