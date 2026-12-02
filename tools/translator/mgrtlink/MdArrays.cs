// Multidimensional arrays (T[,], T[,,]): IL2C only translates vectors (T[]). This pass, which
// runs before monomorphization, rewrites the game's multidimensional arrays into the mini
// BCL's System.Runtime.CompilerServices.MgrtArray2<T> / MgrtArray3<T> (framework/bcl):
//
//   - every type reference T[,] (fields, signatures, locals, generic arguments, operands)
//     becomes MgrtArray2<T>;
//   - the CLR's array methods newobj T[,]::.ctor(int, int), call T[,]::Get/Set/Address become
//     calls of the same members of MgrtArray2<T>;
//   - System.Array members called on such an array (Length, LongLength, Rank, GetLength,
//     GetUpperBound, GetLowerBound) become calls of MgrtArray2<T>'s members. The receiver's
//     type is found by walking back over the instructions that push the call's arguments
//     (straight-line code; the C# compiler puts receiver and arguments right before the call).
//     The same System.Array members on vectors (T[]) become ldlen (IL2C has no System.Array
//     methods), e.g. GetLength(0) -> pop; ldlen; conv.i4.
//
// Monomorphization then copies MgrtArray2<Tile> like any other generic BCL type.

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Mgrt.Link
{
    internal sealed class MdArrays
    {
        private readonly ModuleDefinition module;
        private readonly Dictionary<int, TypeDefinition> defs = new Dictionary<int, TypeDefinition>();
        private readonly Dictionary<int, TypeReference> imported = new Dictionary<int, TypeReference>();
        public int Rewritten { get; private set; }

        private static readonly HashSet<string> ArrayMembers = new HashSet<string>
        {
            "get_Length", "get_LongLength", "get_Rank", "GetLength", "GetUpperBound", "GetLowerBound", "GetLongLength",
        };

        public MdArrays(ModuleDefinition module, IEnumerable<ModuleDefinition> libs)
        {
            this.module = module;
            foreach (var lib in libs)
                foreach (var t in lib.Types)
                    for (int rank = 2; rank <= 3; rank++)
                        if (t.FullName == "System.Runtime.CompilerServices.MgrtArray" + rank + "`1")
                            defs[rank] = t;
        }

        public void Run()
        {
            foreach (var type in module.GetTypes().ToList())
                foreach (var m in type.Methods.Where(m => m.HasBody))
                    RewriteArrayMemberCalls(m);

            foreach (var type in module.GetTypes().ToList())
            {
                if (type.BaseType != null) type.BaseType = Lower(type.BaseType);
                foreach (var f in type.Fields) f.FieldType = Lower(f.FieldType);
                foreach (var p in type.Properties) p.PropertyType = Lower(p.PropertyType);
                foreach (var m in type.Methods)
                {
                    m.ReturnType = Lower(m.ReturnType);
                    foreach (var p in m.Parameters) p.ParameterType = Lower(p.ParameterType);
                    if (!m.HasBody) continue;
                    foreach (var v in m.Body.Variables) v.VariableType = Lower(v.VariableType);
                    foreach (var ins in m.Body.Instructions)
                    {
                        switch (ins.Operand)
                        {
                            case MethodReference mr when mr.DeclaringType is ArrayType at && !at.IsVector:
                                ins.Operand = ArrayMethod(mr, at);
                                Rewritten++;
                                break;
                            case MethodReference mr:
                                ins.Operand = LowerMethod(mr);
                                break;
                            case FieldReference fr when !(fr is FieldDefinition):
                                if (NeedsLowering(fr.FieldType) || NeedsLowering(fr.DeclaringType))
                                    ins.Operand = new FieldReference(fr.Name, Lower(fr.FieldType), Lower(fr.DeclaringType));
                                break;
                            case TypeReference tr:
                                ins.Operand = Lower(tr);
                                break;
                        }
                    }
                }
            }
        }

        // --- types -------------------------------------------------------------------------

        private TypeReference Imported(int rank)
        {
            if (!defs.TryGetValue(rank, out var def))
                throw new LinkException($"Arrays of rank {rank} are not supported (no MgrtArray{rank}<T> in the libraries)");
            if (!imported.TryGetValue(rank, out var r))
                imported[rank] = r = module.ImportReference(def);
            return r;
        }

        private static bool NeedsLowering(TypeReference t)
        {
            switch (t)
            {
                case ArrayType at: return !at.IsVector || NeedsLowering(at.ElementType);
                case GenericInstanceType git: return git.GenericArguments.Any(NeedsLowering);
                case TypeSpecification ts: return NeedsLowering(ts.ElementType);
                default: return false;
            }
        }

        private TypeReference Lower(TypeReference t)
        {
            if (t == null || !NeedsLowering(t)) return t;
            switch (t)
            {
                case ArrayType at when !at.IsVector:
                {
                    var git = new GenericInstanceType(Imported(at.Rank));
                    git.GenericArguments.Add(Lower(at.ElementType));
                    return git;
                }
                case ArrayType at: return new ArrayType(Lower(at.ElementType));
                case ByReferenceType br: return new ByReferenceType(Lower(br.ElementType));
                case PointerType pt: return new PointerType(Lower(pt.ElementType));
                case PinnedType pin: return new PinnedType(Lower(pin.ElementType));
                case GenericInstanceType git:
                {
                    var copy = new GenericInstanceType(git.ElementType);
                    foreach (var a in git.GenericArguments) copy.GenericArguments.Add(Lower(a));
                    return copy;
                }
                default:
                    throw new LinkException("Multidimensional array inside an unsupported type: " + t.FullName);
            }
        }

        private MethodReference LowerMethod(MethodReference mr)
        {
            if (mr is GenericInstanceMethod gim)
            {
                var element = LowerMethod(gim.ElementMethod);
                if (element == gim.ElementMethod && !gim.GenericArguments.Any(NeedsLowering)) return mr;
                var copy = new GenericInstanceMethod(element);
                foreach (var a in gim.GenericArguments) copy.GenericArguments.Add(Lower(a));
                return copy;
            }
            if (mr is MethodDefinition) return mr;   // signature lowered with its type
            if (!NeedsLowering(mr.DeclaringType) && !NeedsLowering(mr.ReturnType) &&
                !mr.Parameters.Any(p => NeedsLowering(p.ParameterType)))
                return mr;
            var result = new MethodReference(mr.Name, Lower(mr.ReturnType), Lower(mr.DeclaringType))
            {
                HasThis = mr.HasThis,
                ExplicitThis = mr.ExplicitThis,
                CallingConvention = mr.CallingConvention,
            };
            foreach (var gp in mr.GenericParameters) result.GenericParameters.Add(new GenericParameter(gp.Name, result));
            foreach (var p in mr.Parameters) result.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, Lower(p.ParameterType)));
            return result;
        }

        // A member of MgrtArrayN<elem> with the name and parameter count of the CLR method.
        private MethodReference MgrtMember(ArrayType at, string name, int parameters)
        {
            var def = defs.TryGetValue(at.Rank, out var d) ? d : null;
            var declaring = (GenericInstanceType)Lower(at);
            if (def == null) Imported(at.Rank);   // throws
            var target = def.Methods.SingleOrDefault(m => m.Name == name && m.Parameters.Count == parameters)
                ?? throw new LinkException($"MgrtArray{at.Rank}<T> has no {name} with {parameters} parameters");
            var open = declaring.ElementType;
            var result = new MethodReference(target.Name, ImportSig(target.ReturnType, open), declaring)
            {
                HasThis = target.HasThis,
                ExplicitThis = target.ExplicitThis,
                CallingConvention = target.CallingConvention,
            };
            foreach (var p in target.Parameters)
                result.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, ImportSig(p.ParameterType, open)));
            return result;
        }

        // A signature type of MgrtArrayN's members in this module: T is the open type's own
        // generic parameter (!0), everything else is imported.
        private TypeReference ImportSig(TypeReference t, TypeReference open)
        {
            switch (t)
            {
                case GenericParameter gp: return open.GenericParameters[gp.Position];
                case ByReferenceType br: return new ByReferenceType(ImportSig(br.ElementType, open));
                case ArrayType at: return new ArrayType(ImportSig(at.ElementType, open));
                default: return module.ImportReference(t);
            }
        }

        private MethodReference ArrayMethod(MethodReference mr, ArrayType at)
        {
            switch (mr.Name)
            {
                case ".ctor":
                    if (mr.Parameters.Count != at.Rank)
                        throw new LinkException($"Array constructor with lower bounds is not supported: {mr.FullName}");
                    return MgrtMember(at, ".ctor", at.Rank);
                case "Get": return MgrtMember(at, "Get", at.Rank);
                case "Set": return MgrtMember(at, "Set", at.Rank + 1);
                case "Address": return MgrtMember(at, "Address", at.Rank);
                default: throw new LinkException("Unsupported array method: " + mr.FullName);
            }
        }

        // --- System.Array members on arrays ------------------------------------------------

        private void RewriteArrayMemberCalls(MethodDefinition method)
        {
            var body = method.Body;
            body.SimplifyMacros();
            var il = body.GetILProcessor();
            var code = body.Instructions;
            for (int i = 0; i < code.Count; i++)
            {
                var ins = code[i];
                if ((ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt) || !(ins.Operand is MethodReference mr) ||
                    mr.DeclaringType.FullName != "System.Array" || !ArrayMembers.Contains(mr.Name) || !mr.HasThis)
                    continue;
                var receiver = ReceiverType(method, i, mr.Parameters.Count);
                if (receiver is ArrayType at && !at.IsVector)
                {
                    var target = mr.Name == "GetLongLength" ? "GetLongLength" : mr.Name;
                    ins.OpCode = OpCodes.Call;
                    ins.Operand = MgrtMember(at, target, mr.Parameters.Count);
                    Rewritten++;
                }
                else if (receiver is ArrayType vec && vec.IsVector)
                {
                    // [array, (dimension)] -> the vector's length
                    var replacement = new List<Instruction>();
                    if (mr.Parameters.Count == 1) replacement.Add(il.Create(OpCodes.Pop));
                    switch (mr.Name)
                    {
                        case "get_Rank":
                            replacement.Add(il.Create(OpCodes.Pop));
                            replacement.Add(il.Create(OpCodes.Ldc_I4, 1));
                            break;
                        case "GetLowerBound":
                            replacement.Add(il.Create(OpCodes.Pop));
                            replacement.Add(il.Create(OpCodes.Ldc_I4, 0));
                            break;
                        case "get_LongLength":
                        case "GetLongLength":
                            replacement.Add(il.Create(OpCodes.Ldlen));
                            replacement.Add(il.Create(OpCodes.Conv_I8));
                            break;
                        default:   // Length, GetLength, GetUpperBound
                            replacement.Add(il.Create(OpCodes.Ldlen));
                            replacement.Add(il.Create(OpCodes.Conv_I4));
                            if (mr.Name == "GetUpperBound")
                            {
                                replacement.Add(il.Create(OpCodes.Ldc_I4, 1));
                                replacement.Add(il.Create(OpCodes.Sub));
                            }
                            break;
                    }
                    // Keep the call instruction itself as the first one (branches may target it).
                    ins.OpCode = replacement[0].OpCode;
                    ins.Operand = replacement[0].Operand;
                    for (int k = replacement.Count - 1; k >= 1; k--) il.InsertAfter(ins, replacement[k]);
                    i += replacement.Count - 1;
                    Rewritten++;
                }
            }
            body.OptimizeMacros();
        }

        // The static type of the value `depth` slots below the arguments of the instruction at
        // `index` (depth 0 = the receiver of a call with `args` arguments), or null.
        private static TypeReference ReceiverType(MethodDefinition method, int index, int args)
        {
            var code = method.Body.Instructions;
            var targets = new HashSet<Instruction>(code.SelectMany(BranchTargets));
            int k = args;   // slot of the receiver, counted from the top of the stack
            for (int i = index - 1; i >= 0; i--)
            {
                var ins = code[i];
                if (targets.Contains(code[i + 1]) || IsUnconditional(ins)) return null;
                int push = Pushes(ins), pop = Pops(ins, method);
                if (push < 0 || pop < 0) return null;
                if (k < push) return k == 0 ? ProducedType(ins, method) : null;
                k = k - push + pop;
            }
            return null;
        }

        private static IEnumerable<Instruction> BranchTargets(Instruction ins)
        {
            if (ins.Operand is Instruction t) yield return t;
            if (ins.Operand is Instruction[] ts) foreach (var x in ts) yield return x;
        }

        private static bool IsUnconditional(Instruction ins)
        {
            var f = ins.OpCode.FlowControl;
            return f == FlowControl.Branch || f == FlowControl.Return || f == FlowControl.Throw;
        }

        private static int Pushes(Instruction ins)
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
                    return ins.Operand is MethodReference mr && mr.ReturnType.MetadataType != MetadataType.Void ? 1 : 0;
                default: return -1;
            }
        }

        private static int Pops(Instruction ins, MethodDefinition method)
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
                    if (ins.OpCode == OpCodes.Ret) return method.ReturnType.MetadataType == MetadataType.Void ? 0 : 1;
                    if (ins.Operand is MethodReference mr)
                        return mr.Parameters.Count + (mr.HasThis && ins.OpCode != OpCodes.Newobj ? 1 : 0);
                    return -1;
                case StackBehaviour.PopAll: return -1;
                default: return -1;
            }
        }

        private static TypeReference ProducedType(Instruction ins, MethodDefinition method)
        {
            switch (ins.OpCode.Code)
            {
                case Code.Ldfld:
                case Code.Ldsfld: return ((FieldReference)ins.Operand).FieldType;
                case Code.Ldloc: return ((VariableDefinition)ins.Operand).VariableType;
                case Code.Ldarg:
                    return ((ParameterDefinition)ins.Operand).ParameterType;
                case Code.Call:
                case Code.Callvirt: return ((MethodReference)ins.Operand).ReturnType;
                case Code.Castclass:
                case Code.Isinst: return (TypeReference)ins.Operand;
                case Code.Newobj: return ((MethodReference)ins.Operand).DeclaringType;
                case Code.Newarr: return new ArrayType((TypeReference)ins.Operand);
                default: return null;
            }
        }
    }
}
