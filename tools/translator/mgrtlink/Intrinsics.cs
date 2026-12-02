// Bodies of the BCL's [MgrtIntrinsic] methods (framework/bcl/.../RuntimeIntrinsics.cs) for
// primitive type arguments and enums, and for structs with their own CompareTo(T) /
// Equals(T) / GetHashCode() (called directly, no boxing). Primitives do not implement our copies of
// IComparable<T>/IEquatable<T>, and the generic C# body would box on every call.
//
// Semantics follow .NET for integers, bool and char. For float/double, Compare uses ordered
// comparisons (NaN compares equal to everything instead of being the smallest value) and
// GetHashCode falls back to the C# body; refine when a game needs it.

using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal static class Intrinsics
    {
        public static bool IsIntrinsic(MethodDefinition md) =>
            md.CustomAttributes.Any(a => a.AttributeType.Name == "MgrtIntrinsicAttribute");

        // Fills `m` with a generated body and returns true, or returns false to use the C# body.
        public static bool TryGenerate(MethodDefinition source, MethodDefinition m, TypeReference typeArg, ModuleDefinition module)
        {
            if (typeArg.FullName == "System.String" && source.Name == "Compare")
            {
                // Comparer<string>.Default: String.Compare (the runtime's strings implement no
                // IComparable<string>).
                var compare = module.ImportReference(typeof(string).GetMethod("Compare", new[] { typeof(string), typeof(string) }));
                var sil = m.Body.GetILProcessor();
                sil.Append(sil.Create(OpCodes.Ldarg_0));
                sil.Append(sil.Create(OpCodes.Ldarg_1));
                sil.Append(sil.Create(OpCodes.Call, compare));
                sil.Append(sil.Create(OpCodes.Ret));
                return true;
            }
            var prim = PrimitiveOf(typeArg);
            if (prim == null) return TryGenerateForStruct(source, m, typeArg, module);
            bool unsigned = prim == "System.Byte" || prim == "System.UInt16" || prim == "System.UInt32" ||
                            prim == "System.UInt64" || prim == "System.Char" || prim == "System.Boolean";
            bool isFloat = prim == "System.Single" || prim == "System.Double";
            bool is64 = prim == "System.Int64" || prim == "System.UInt64";

            var il = m.Body.GetILProcessor();
            switch (source.Name)
            {
                case "Compare":
                {
                    // x < y ? -1 : (x > y ? 1 : 0)
                    var notLess = il.Create(OpCodes.Ldarg_0);
                    il.Append(il.Create(OpCodes.Ldarg_0));
                    il.Append(il.Create(OpCodes.Ldarg_1));
                    il.Append(il.Create(unsigned ? OpCodes.Bge_Un : OpCodes.Bge, notLess));
                    il.Append(il.Create(OpCodes.Ldc_I4_M1));
                    il.Append(il.Create(OpCodes.Ret));
                    il.Append(notLess);
                    il.Append(il.Create(OpCodes.Ldarg_1));
                    il.Append(il.Create(unsigned ? OpCodes.Cgt_Un : OpCodes.Cgt));
                    il.Append(il.Create(OpCodes.Ret));
                    return true;
                }
                case "Equals":
                    il.Append(il.Create(OpCodes.Ldarg_0));
                    il.Append(il.Create(OpCodes.Ldarg_1));
                    il.Append(il.Create(OpCodes.Ceq));
                    il.Append(il.Create(OpCodes.Ret));
                    return true;
                case "GetHashCode":
                    if (isFloat) return false;
                    il.Append(il.Create(OpCodes.Ldarg_0));
                    if (is64)
                    {
                        // (int)value ^ (int)(value >> 32), like Int64.GetHashCode
                        il.Append(il.Create(OpCodes.Conv_I4));
                        il.Append(il.Create(OpCodes.Ldarg_0));
                        il.Append(il.Create(OpCodes.Ldc_I4, 32));
                        il.Append(il.Create(prim == "System.UInt64" ? OpCodes.Shr_Un : OpCodes.Shr));
                        il.Append(il.Create(OpCodes.Conv_I4));
                        il.Append(il.Create(OpCodes.Xor));
                    }
                    else
                    {
                        il.Append(il.Create(OpCodes.Conv_I4));
                    }
                    il.Append(il.Create(OpCodes.Ret));
                    return true;
                default:
                    throw new LinkException($"Unknown intrinsic: {source.FullName}");
            }
        }

        // Structs that implement IComparable<T> / IEquatable<T> (or override GetHashCode): call
        // the struct's own method on the argument's address, as .NET's specialized comparers do,
        // instead of boxing it into the interface. Other structs use the C# body.
        private static bool TryGenerateForStruct(MethodDefinition source, MethodDefinition m, TypeReference typeArg, ModuleDefinition module)
        {
            TypeDefinition def;
            try { def = typeArg as TypeDefinition ?? typeArg.Resolve(); } catch (AssemblyResolutionException) { return false; }
            if (def == null || !def.IsValueType || def.IsEnum) return false;

            MethodDefinition target;
            switch (source.Name)
            {
                case "Compare":
                    target = def.Methods.FirstOrDefault(x => x.Name == "CompareTo" && !x.IsStatic && x.Parameters.Count == 1 &&
                        x.Parameters[0].ParameterType.FullName == typeArg.FullName);
                    break;
                case "Equals":
                    target = def.Methods.FirstOrDefault(x => x.Name == "Equals" && !x.IsStatic && x.Parameters.Count == 1 &&
                        x.Parameters[0].ParameterType.FullName == typeArg.FullName);
                    break;
                case "GetHashCode":
                    target = def.Methods.FirstOrDefault(x => x.Name == "GetHashCode" && !x.IsStatic && x.Parameters.Count == 0);
                    break;
                default:
                    return false;
            }
            if (target == null) return false;

            var il = m.Body.GetILProcessor();
            il.Append(il.Create(OpCodes.Ldarga, m.Parameters[0]));
            if (source.Name != "GetHashCode") il.Append(il.Create(OpCodes.Ldarg_1));
            il.Append(il.Create(OpCodes.Call, target.Module == module ? (MethodReference)target : module.ImportReference(target)));
            il.Append(il.Create(OpCodes.Ret));
            return true;
        }

        // Full name of the primitive type behind a type argument (enums map to their underlying
        // type), or null.
        private static string PrimitiveOf(TypeReference t)
        {
            switch (t.FullName)
            {
                case "System.Boolean": case "System.Char":
                case "System.SByte": case "System.Byte": case "System.Int16": case "System.UInt16":
                case "System.Int32": case "System.UInt32": case "System.Int64": case "System.UInt64":
                case "System.Single": case "System.Double":
                    return t.FullName;
            }
            TypeDefinition def = t as TypeDefinition;
            if (def == null && !(t is TypeSpecification) && !(t is GenericParameter))
            {
                try { def = t.Resolve(); } catch (AssemblyResolutionException) { def = null; }
            }
            if (def != null && def.IsEnum)
                return def.Fields.First(f => !f.IsStatic).FieldType.FullName;
            return null;
        }
    }
}
