// Types on the evaluation stack: a forward data-flow over a method body (branches, exception
// handlers), giving for each instruction the stack before it. Each slot has a static type
// (as precise as the IL tells: field, local, parameter and return types with the generic
// arguments of the member reference substituted) and the instructions that produced the
// value (several where paths join).
//
// Only what the passes need: reference types precisely, primitives as int32/int64/float/
// native int markers (TypeSystem types). Unknown is null.

using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal sealed class StackSlot
    {
        public TypeReference Type;
        public readonly HashSet<(Instruction producer, int output)> Producers = new HashSet<(Instruction, int)>();

        public StackSlot Clone()
        {
            var s = new StackSlot { Type = Type };
            foreach (var p in Producers) s.Producers.Add(p);
            return s;
        }
    }

    internal sealed class StackTypes
    {
        private readonly MethodDefinition method;
        private readonly TypeSystem ts;
        public readonly Dictionary<Instruction, StackSlot[]> Before = new Dictionary<Instruction, StackSlot[]>();

        public StackTypes(MethodDefinition method)
        {
            this.method = method;
            ts = method.Module.TypeSystem;
            Run();
        }

        private void Run()
        {
            var body = method.Body;
            var work = new Stack<Instruction>();
            void Enter(Instruction at, StackSlot[] stack)
            {
                if (Before.TryGetValue(at, out var existing))
                {
                    if (existing.Length != stack.Length) return;   // invalid IL; ignore
                    bool changed = false;
                    for (int i = 0; i < stack.Length; i++)
                    {
                        foreach (var p in stack[i].Producers)
                            if (existing[i].Producers.Add(p)) changed = true;
                        if (existing[i].Type == null && stack[i].Type != null) { existing[i].Type = stack[i].Type; changed = true; }
                    }
                    if (changed) work.Push(at);
                    return;
                }
                Before[at] = stack.Select(s => s.Clone()).ToArray();
                work.Push(at);
            }

            if (body.Instructions.Count == 0) return;
            Enter(body.Instructions[0], new StackSlot[0]);
            foreach (var h in body.ExceptionHandlers)
            {
                if (h.HandlerType == ExceptionHandlerType.Catch)
                    Enter(h.HandlerStart, new[] { new StackSlot { Type = h.CatchType } });
                else if (h.HandlerType == ExceptionHandlerType.Filter)
                {
                    Enter(h.FilterStart, new[] { new StackSlot { Type = ts.Object } });
                    Enter(h.HandlerStart, new[] { new StackSlot { Type = ts.Object } });
                }
                else Enter(h.HandlerStart, new StackSlot[0]);
            }

            while (work.Count > 0)
            {
                var ins = work.Pop();
                var stack = new List<StackSlot>(Before[ins].Select(s => s.Clone()));
                if (!Step(ins, stack)) continue;
                var after = stack.ToArray();
                var flow = ins.OpCode.FlowControl;
                if (ins.Operand is Instruction target) Enter(target, after);
                if (ins.Operand is Instruction[] targets) foreach (var t in targets) Enter(t, after);
                if (ins.OpCode.Code == Code.Leave || ins.OpCode.Code == Code.Leave_S) continue;
                if (flow != FlowControl.Branch && flow != FlowControl.Return && flow != FlowControl.Throw && ins.Next != null)
                    Enter(ins.Next, after);
            }
        }

        // Applies an instruction to the stack; false if it cannot be modelled.
        private bool Step(Instruction ins, List<StackSlot> stack)
        {
            int pops = Pops(ins);
            if (pops < 0)
            {
                if (ins.OpCode.Code == Code.Leave || ins.OpCode.Code == Code.Leave_S || ins.OpCode.Code == Code.Endfinally ||
                    ins.OpCode.Code == Code.Endfilter || ins.OpCode.Code == Code.Throw || ins.OpCode.Code == Code.Rethrow)
                {
                    stack.Clear();
                    return true;
                }
                return false;
            }
            if (pops > stack.Count) return false;

            if (ins.OpCode.Code == Code.Dup)
            {
                var top = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                stack.Add(Produced(top.Type, ins, 0));
                stack.Add(Produced(top.Type, ins, 1));
                return true;
            }

            var popped = stack.Skip(stack.Count - pops).ToList();
            stack.RemoveRange(stack.Count - pops, pops);
            var type = PushedType(ins, popped);
            if (Pushes(ins) == 1) stack.Add(Produced(type, ins, 0));
            return true;
        }

        private static StackSlot Produced(TypeReference type, Instruction ins, int output)
        {
            var s = new StackSlot { Type = type };
            s.Producers.Add((ins, output));
            return s;
        }

        private TypeReference PushedType(Instruction ins, List<StackSlot> popped)
        {
            switch (ins.OpCode.Code)
            {
                case Code.Ldarg_0: return Arg(0);
                case Code.Ldarg_1: return Arg(1);
                case Code.Ldarg_2: return Arg(2);
                case Code.Ldarg_3: return Arg(3);
                case Code.Ldarg: case Code.Ldarg_S: return ParamType((ParameterDefinition)ins.Operand);
                case Code.Ldarga: case Code.Ldarga_S: return new ByReferenceType(ParamType((ParameterDefinition)ins.Operand));
                case Code.Ldloc_0: return method.Body.Variables[0].VariableType;
                case Code.Ldloc_1: return method.Body.Variables[1].VariableType;
                case Code.Ldloc_2: return method.Body.Variables[2].VariableType;
                case Code.Ldloc_3: return method.Body.Variables[3].VariableType;
                case Code.Ldloc: case Code.Ldloc_S: return ((VariableDefinition)ins.Operand).VariableType;
                case Code.Ldloca: case Code.Ldloca_S: return new ByReferenceType(((VariableDefinition)ins.Operand).VariableType);
                case Code.Ldfld: case Code.Ldsfld: return FieldType((FieldReference)ins.Operand);
                case Code.Ldflda: case Code.Ldsflda: return new ByReferenceType(FieldType((FieldReference)ins.Operand));
                case Code.Call: case Code.Callvirt: return ReturnType((MethodReference)ins.Operand);
                case Code.Newobj: return ((MethodReference)ins.Operand).DeclaringType;
                case Code.Newarr: return new ArrayType((TypeReference)ins.Operand);
                case Code.Ldstr: return ts.String;
                case Code.Ldnull: return null;
                case Code.Castclass: case Code.Isinst: case Code.Unbox_Any: case Code.Ldobj: return (TypeReference)ins.Operand;
                case Code.Box: return ts.Object;
                case Code.Ldelem_Ref:
                    return popped.Count > 0 && popped[0].Type is ArrayType at ? at.ElementType : null;
                case Code.Ldelem_Any: return (TypeReference)ins.Operand;
                case Code.Ldelema: return new ByReferenceType((TypeReference)ins.Operand);
                case Code.Ldind_Ref:
                    return popped.Count > 0 && popped[0].Type is ByReferenceType br ? br.ElementType : null;
                case Code.Ldc_I4: case Code.Ldc_I4_S: case Code.Ldc_I4_0: case Code.Ldc_I4_1: case Code.Ldc_I4_2:
                case Code.Ldc_I4_3: case Code.Ldc_I4_4: case Code.Ldc_I4_5: case Code.Ldc_I4_6: case Code.Ldc_I4_7:
                case Code.Ldc_I4_8: case Code.Ldc_I4_M1: return ts.Int32;
                case Code.Ldc_I8: return ts.Int64;
                case Code.Ldc_R4: return ts.Single;
                case Code.Ldc_R8: return ts.Double;
                case Code.Ldlen: return ts.IntPtr;
                default: return null;
            }
        }

        private TypeReference Arg(int index)
        {
            if (method.HasThis)
            {
                if (index == 0)
                {
                    TypeReference self = method.DeclaringType;
                    if (method.DeclaringType.HasGenericParameters)
                    {
                        var git = new GenericInstanceType(method.DeclaringType);
                        foreach (var gp in method.DeclaringType.GenericParameters) git.GenericArguments.Add(gp);
                        self = git;
                    }
                    return method.DeclaringType.IsValueType ? new ByReferenceType(self) : self;
                }
                index--;
            }
            return index < method.Parameters.Count ? method.Parameters[index].ParameterType : null;
        }

        private TypeReference ParamType(ParameterDefinition p)
        {
            if (p == method.Body.ThisParameter) return Arg(0);
            return p.ParameterType;
        }

        // --- member signatures with the reference's generic arguments --------------------

        public static TypeReference FieldType(FieldReference f) => Resolve(f.FieldType, f.DeclaringType as GenericInstanceType, null);

        public static TypeReference ReturnType(MethodReference m) =>
            Resolve(m.ReturnType, m.DeclaringType as GenericInstanceType, m as GenericInstanceMethod);

        public static TypeReference ParameterType(MethodReference m, int index) =>
            Resolve(m.Parameters[index].ParameterType, m.DeclaringType as GenericInstanceType, m as GenericInstanceMethod);

        public static TypeReference Resolve(TypeReference t, GenericInstanceType declaring, GenericInstanceMethod method)
        {
            switch (t)
            {
                case GenericParameter gp:
                    if (gp.Type == GenericParameterType.Type && declaring != null && gp.Position < declaring.GenericArguments.Count)
                        return declaring.GenericArguments[gp.Position];
                    if (gp.Type == GenericParameterType.Method && method != null && gp.Position < method.GenericArguments.Count)
                        return method.GenericArguments[gp.Position];
                    return gp;
                case ArrayType at:
                    return at.IsVector ? new ArrayType(Resolve(at.ElementType, declaring, method)) : new ArrayType(Resolve(at.ElementType, declaring, method), at.Rank);
                case ByReferenceType br: return new ByReferenceType(Resolve(br.ElementType, declaring, method));
                case GenericInstanceType git:
                {
                    var copy = new GenericInstanceType(git.ElementType);
                    foreach (var a in git.GenericArguments) copy.GenericArguments.Add(Resolve(a, declaring, method));
                    return copy;
                }
                default: return t;
            }
        }

        // --- stack effects ----------------------------------------------------------------

        public int Pops(Instruction ins)
        {
            switch (ins.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1:
                case StackBehaviour.Popi:
                case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1:
                case StackBehaviour.Popi_pop1:
                case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1:
                case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi:
                case StackBehaviour.Popref_popi_popi:
                case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8:
                case StackBehaviour.Popref_popi_popref: return 3;
                case StackBehaviour.Varpop:
                    if (ins.OpCode.Code == Code.Ret) return method.ReturnType.MetadataType == MetadataType.Void ? 0 : 1;
                    if (ins.Operand is MethodReference mr)
                    {
                        if (ins.OpCode.Code == Code.Calli) return -1;
                        return mr.Parameters.Count + (mr.HasThis && ins.OpCode.Code != Code.Newobj ? 1 : 0);
                    }
                    return -1;
                default: return -1;
            }
        }

        public static int Pushes(Instruction ins)
        {
            switch (ins.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1:
                case StackBehaviour.Pushi:
                case StackBehaviour.Pushi8:
                case StackBehaviour.Pushr4:
                case StackBehaviour.Pushr8:
                case StackBehaviour.Pushref: return 1;
                case StackBehaviour.Push1_push1: return 2;
                case StackBehaviour.Varpush:
                    if (ins.OpCode.Code == Code.Newobj) return 1;
                    return ins.Operand is MethodReference mr && mr.ReturnType.MetadataType != MetadataType.Void ? 1 : 0;
                default: return 0;
            }
        }
    }
}
