// String concatenation with chars, as the C# compiler emits it for .NET 8:
//
//   "x" + c   ->   ldstr "x"; call ReadOnlySpan<char> String::op_Implicit(string)
//                  ldloca c; newobj ReadOnlySpan<char>::.ctor(ref char)
//                  call string String::Concat(ReadOnlySpan<char>, ReadOnlySpan<char>)
//
// The runtime has no spans. This pass, before monomorphization, rewrites it into the classic
// form: op_Implicit is dropped (the string stays), the span of one char becomes
// new string(c, 1), and Concat(ReadOnlySpan<char> x n) becomes Concat(string x n). Other uses
// of spans are left alone (they fail later with a clear error).

using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Mgrt.Link
{
    internal static class SpanConcat
    {
        private static bool IsCharSpan(TypeReference t) =>
            t is GenericInstanceType git && git.ElementType.FullName == "System.ReadOnlySpan`1" &&
            git.GenericArguments.Count == 1 && git.GenericArguments[0].MetadataType == MetadataType.Char;

        public static int Run(ModuleDefinition module)
        {
            int rewritten = 0;
            var ts = module.TypeSystem;
            MethodReference concat2 = null, concat3 = null, concat4 = null, stringCtor = null;

            foreach (var type in module.GetTypes())
            {
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    var body = method.Body;
                    bool changed = false;
                    foreach (var ins in body.Instructions.ToList())
                    {
                        if (!(ins.Operand is MethodReference mr)) continue;
                        if (ins.OpCode.Code == Code.Call && mr.Name == "op_Implicit" && mr.DeclaringType.FullName == "System.String" &&
                            IsCharSpan(mr.ReturnType))
                        {
                            ins.OpCode = OpCodes.Nop;
                            ins.Operand = null;
                            changed = true;
                        }
                        else if (ins.OpCode.Code == Code.Newobj && mr.Name == ".ctor" && IsCharSpan(mr.DeclaringType) &&
                                 mr.Parameters.Count == 1 && mr.Parameters[0].ParameterType is ByReferenceType)
                        {
                            // ref char -> new string(c, 1)
                            if (stringCtor == null)
                                stringCtor = module.ImportReference(typeof(string).GetConstructor(new[] { typeof(char), typeof(int) }));
                            var il = body.GetILProcessor();
                            ins.OpCode = OpCodes.Ldind_U2;
                            ins.Operand = null;
                            var one = il.Create(OpCodes.Ldc_I4_1);
                            il.InsertAfter(ins, one);
                            il.InsertAfter(one, il.Create(OpCodes.Newobj, stringCtor));
                            changed = true;
                        }
                        else if (ins.OpCode.Code == Code.Call && mr.Name == "Concat" && mr.DeclaringType.FullName == "System.String" &&
                                 mr.Parameters.Count >= 2 && mr.Parameters.All(p => IsCharSpan(p.ParameterType)))
                        {
                            switch (mr.Parameters.Count)
                            {
                                case 2:
                                    concat2 = concat2 ?? module.ImportReference(typeof(string).GetMethod("Concat", new[] { typeof(string), typeof(string) }));
                                    ins.Operand = concat2;
                                    break;
                                case 3:
                                    concat3 = concat3 ?? module.ImportReference(typeof(string).GetMethod("Concat", new[] { typeof(string), typeof(string), typeof(string) }));
                                    ins.Operand = concat3;
                                    break;
                                case 4:
                                    concat4 = concat4 ?? module.ImportReference(typeof(string).GetMethod("Concat", new[] { typeof(string), typeof(string), typeof(string), typeof(string) }));
                                    ins.Operand = concat4;
                                    break;
                                default:
                                    throw new LinkException($"String.Concat with {mr.Parameters.Count} spans in {method.FullName}");
                            }
                            changed = true;
                        }
                    }
                    if (changed) rewritten++;
                }
            }
            return rewritten;
        }
    }
}
