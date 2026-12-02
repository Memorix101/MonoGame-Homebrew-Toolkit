// MonoGame Homebrew Toolkit additions: IL opcodes upstream IL2C does not translate.
//
//   neg, not, shl, shr, shr.un, div.un, rem.un, conv.r.un, switch, leave (long form),
//   stind.i1/i2/i8/r4/r8/i, unbox, readonly. and volatile. prefixes,
//   add/sub/mul.ovf(.un) and conv.ovf.*(.un) (fix 50, OverflowException; GCC builtins)
//
// Short/long form variants are normalized by mgrtlink (Cecil OptimizeMacros) before IL2C runs,
// and starg is rewritten there into a local, so these are not needed here.
// References: ECMA-335 partition III and the operand type tables in III.1.5.

using System.Linq;

using Mono.Cecil.Cil;

using IL2C.Metadata;
using IL2C.Translators;

namespace IL2C.ILConverters
{
    internal static class MgrtConverterUtilities
    {
        public static ITypeInformation IntegerStackType(ITypeInformation t, DecodeContext decodeContext)
        {
            var mc = decodeContext.PrepareContext.MetadataContext;
            if (t.IsInt32StackFriendlyType) return mc.Int32Type;
            if (t.IsInt64StackFriendlyType) return mc.Int64Type;
            if (t.IsIntPtrStackFriendlyType) return mc.IntPtrType;
            return null;
        }

        public static string UnsignedCast(ITypeInformation stackType, DecodeContext decodeContext)
        {
            var mc = decodeContext.PrepareContext.MetadataContext;
            if (stackType.Equals(mc.Int32Type)) return "uint32_t";
            if (stackType.Equals(mc.Int64Type)) return "uint64_t";
            return "uintptr_t";
        }

        public static string SignedCast(ITypeInformation stackType, DecodeContext decodeContext)
        {
            var mc = decodeContext.PrepareContext.MetadataContext;
            if (stackType.Equals(mc.Int32Type)) return "int32_t";
            if (stackType.Equals(mc.Int64Type)) return "int64_t";
            return "intptr_t";
        }

        public static ExpressionEmitter Unary(string oper, bool allowFloat, DecodeContext decodeContext)
        {
            var si = decodeContext.PopStack();
            var stackType = IntegerStackType(si.TargetType, decodeContext);
            if (stackType == null && allowFloat && si.TargetType.IsFloatStackFriendlyType)
                stackType = si.TargetType;
            if (stackType == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid unary operand: Location={0}, Op={1}, Type={2}",
                    decodeContext.CurrentCode.RawLocation, oper, si.TargetType.FriendlyName);
            }
            var result = decodeContext.PushStack(stackType);
            return (extractContext, _) => new[] { string.Format(
                "{0} = {1}{2}",
                extractContext.GetSymbolName(result), oper, extractContext.GetSymbolName(si)) };
        }

        // shl, shr, shr.un: the result has the type of the value, the amount is int32 or native int.
        public static ExpressionEmitter Shift(string oper, bool unsigned, DecodeContext decodeContext)
        {
            var siAmount = decodeContext.PopStack();
            var siValue = decodeContext.PopStack();
            var stackType = IntegerStackType(siValue.TargetType, decodeContext);
            if (stackType == null || IntegerStackType(siAmount.TargetType, decodeContext) == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid shift operands: Location={0}, Value={1}, Amount={2}",
                    decodeContext.CurrentCode.RawLocation, siValue.TargetType.FriendlyName, siAmount.TargetType.FriendlyName);
            }
            var result = decodeContext.PushStack(stackType);
            var signed = SignedCast(stackType, decodeContext);
            var castValue = unsigned ? UnsignedCast(stackType, decodeContext) : signed;
            return (extractContext, _) => new[] { string.Format(
                "{0} = ({1})(({2}){3} {4} (int32_t){5})",
                extractContext.GetSymbolName(result),
                signed,
                castValue,
                extractContext.GetSymbolName(siValue),
                oper,
                extractContext.GetSymbolName(siAmount)) };
        }

        // div.un, rem.un
        public static ExpressionEmitter UnsignedBinary(string oper, DecodeContext decodeContext)
        {
            var si1 = decodeContext.PopStack();
            var si0 = decodeContext.PopStack();
            var t0 = IntegerStackType(si0.TargetType, decodeContext);
            var t1 = IntegerStackType(si1.TargetType, decodeContext);
            if (t0 == null || t1 == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid unsigned operands: Location={0}, Op={1}, Type0={2}, Type1={3}",
                    decodeContext.CurrentCode.RawLocation, oper, si0.TargetType.FriendlyName, si1.TargetType.FriendlyName);
            }
            var mc = decodeContext.PrepareContext.MetadataContext;
            var stackType = (t0.Equals(mc.Int64Type) || t1.Equals(mc.Int64Type)) ? mc.Int64Type :
                (t0.Equals(mc.Int32Type) && t1.Equals(mc.Int32Type)) ? mc.Int32Type : mc.IntPtrType;
            var result = decodeContext.PushStack(stackType);
            var u = UnsignedCast(stackType, decodeContext);
            var s = SignedCast(stackType, decodeContext);
            return (extractContext, _) => new[] { string.Format(
                "{0} = ({1})(({2}){3} {4} ({2}){5})",
                extractContext.GetSymbolName(result), s, u,
                extractContext.GetSymbolName(si0), oper, extractContext.GetSymbolName(si1)) };
        }
    }

    // Checked arithmetic (fix 50): the result type of the operands' stack type; GCC's
    // __builtin_*_overflow on the signed or unsigned C type.
    internal static class OverflowUtilities
    {
        public static ExpressionEmitter Binary(string builtin, bool unsigned, DecodeContext decodeContext)
        {
            var si1 = decodeContext.PopStack();
            var si0 = decodeContext.PopStack();
            var stackType = MgrtConverterUtilities.IntegerStackType(si0.TargetType, decodeContext);
            var otherType = MgrtConverterUtilities.IntegerStackType(si1.TargetType, decodeContext);
            if (stackType == null || otherType == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid checked arithmetic operands: Location={0}, Left={1}, Right={2}",
                    decodeContext.CurrentCode.RawLocation, si0.TargetType.FriendlyName, si1.TargetType.FriendlyName);
            }
            // int32 op native int gives native int (ECMA-335 III.1.5)
            if (!stackType.Equals(otherType) && otherType.IsIntPtrStackFriendlyType) stackType = otherType;
            var result = decodeContext.PushStack(stackType);
            var ctype = unsigned ? MgrtConverterUtilities.UnsignedCast(stackType, decodeContext) : MgrtConverterUtilities.SignedCast(stackType, decodeContext);
            var rtype = MgrtConverterUtilities.SignedCast(stackType, decodeContext);
            return (extractContext, _) => new[] { string.Format(
                "{{ {0} ovf_r__; if ({1}(({0}){2}, ({0}){3}, &ovf_r__)) il2c_throw_overflowexception__(); {4} = ({5})ovf_r__; }}",
                ctype, builtin, extractContext.GetSymbolName(si0), extractContext.GetSymbolName(si1),
                extractContext.GetSymbolName(result), rtype) };
        }

        // conv.ovf.<target>[.un]: range check, then the conversion.
        public static ExpressionEmitter Convert(string target, bool sourceUnsigned, DecodeContext decodeContext)
        {
            var si = decodeContext.PopStack();
            var mc = decodeContext.PrepareContext.MetadataContext;
            string ctype, min, max;
            ITypeInformation stackType;
            switch (target)
            {
                case "i1": ctype = "int8_t"; min = "-128.0"; max = "127.0"; stackType = mc.Int32Type; break;
                case "u1": ctype = "uint8_t"; min = "0.0"; max = "255.0"; stackType = mc.Int32Type; break;
                case "i2": ctype = "int16_t"; min = "-32768.0"; max = "32767.0"; stackType = mc.Int32Type; break;
                case "u2": ctype = "uint16_t"; min = "0.0"; max = "65535.0"; stackType = mc.Int32Type; break;
                case "i4": ctype = "int32_t"; min = "-2147483648.0"; max = "2147483647.0"; stackType = mc.Int32Type; break;
                case "u4": ctype = "uint32_t"; min = "0.0"; max = "4294967295.0"; stackType = mc.Int32Type; break;
                case "i8": ctype = "int64_t"; min = "-9223372036854775808.0"; max = "9223372036854775807.0"; stackType = mc.Int64Type; break;
                case "u8": ctype = "uint64_t"; min = "0.0"; max = "18446744073709551615.0"; stackType = mc.Int64Type; break;
                case "i": ctype = "intptr_t"; min = "(double)INTPTR_MIN"; max = "(double)INTPTR_MAX"; stackType = mc.IntPtrType; break;
                default: ctype = "uintptr_t"; min = "0.0"; max = "(double)UINTPTR_MAX"; stackType = mc.IntPtrType; break;
            }
            var result = decodeContext.PushStack(stackType);
            var resultCast = MgrtConverterUtilities.SignedCast(stackType, decodeContext);
            if (si.TargetType.IsFloatStackFriendlyType)
            {
                // valid when the truncated value is in range: min - 1 < v < max + 1
                return (extractContext, _) => new[] { string.Format(
                    "{{ double ovf_v__ = (double){0}; if (!(ovf_v__ > {1} - 1.0 && ovf_v__ < {2} + 1.0)) il2c_throw_overflowexception__(); {3} = ({4})({5})ovf_v__; }}",
                    extractContext.GetSymbolName(si), min, max, extractContext.GetSymbolName(result), resultCast, ctype) };
            }
            var intType = MgrtConverterUtilities.IntegerStackType(si.TargetType, decodeContext);
            if (intType == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid conv.ovf operand: Location={0}, Type={1}",
                    decodeContext.CurrentCode.RawLocation, si.TargetType.FriendlyName);
            }
            var srcCast = sourceUnsigned ? MgrtConverterUtilities.UnsignedCast(intType, decodeContext) : MgrtConverterUtilities.SignedCast(intType, decodeContext);
            // compare in long double: exact for 64-bit integers on x86/SH4 gcc (long double >= 64-bit mantissa or exact power-of-two bounds)
            return (extractContext, _) => new[] { string.Format(
                "{{ {0} ovf_s__ = ({0}){1}; if ({6}) il2c_throw_overflowexception__(); {2} = ({3})({4})ovf_s__; }}",
                srcCast, extractContext.GetSymbolName(si), extractContext.GetSymbolName(result), resultCast, ctype, null,
                RangeCheck(srcCast, ctype)) };
        }

        // An integer range check without floating point: source C type -> target C type.
        private static string RangeCheck(string src, string dst)
        {
            bool srcUnsigned = src.StartsWith("u"), dstUnsigned = dst.StartsWith("u");
            string dstMax = MaxOf(dst), dstMin = MinOf(dst);
            if (srcUnsigned)
                return string.Format("(uint64_t)ovf_s__ > (uint64_t){0}", dstMax);
            if (dstUnsigned)
                return string.Format("ovf_s__ < 0 || (uint64_t)ovf_s__ > (uint64_t){0}", dstMax);
            return string.Format("(int64_t)ovf_s__ < (int64_t){0} || (int64_t)ovf_s__ > (int64_t){1}", dstMin, dstMax);
        }

        private static string MaxOf(string c)
        {
            switch (c)
            {
                case "int8_t": return "INT8_MAX";
                case "uint8_t": return "UINT8_MAX";
                case "int16_t": return "INT16_MAX";
                case "uint16_t": return "UINT16_MAX";
                case "int32_t": return "INT32_MAX";
                case "uint32_t": return "UINT32_MAX";
                case "int64_t": return "INT64_MAX";
                case "uint64_t": return "UINT64_MAX";
                case "intptr_t": return "INTPTR_MAX";
                default: return "UINTPTR_MAX";
            }
        }

        private static string MinOf(string c)
        {
            switch (c)
            {
                case "int8_t": return "INT8_MIN";
                case "int16_t": return "INT16_MIN";
                case "int32_t": return "INT32_MIN";
                case "int64_t": return "INT64_MIN";
                case "intptr_t": return "INTPTR_MIN";
                default: return "0";
            }
        }
    }

    internal sealed class Add_ovfConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Add_Ovf;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_add_overflow", false, d);
    }
    internal sealed class Add_ovf_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Add_Ovf_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_add_overflow", true, d);
    }
    internal sealed class Sub_ovfConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Sub_Ovf;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_sub_overflow", false, d);
    }
    internal sealed class Sub_ovf_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Sub_Ovf_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_sub_overflow", true, d);
    }
    internal sealed class Mul_ovfConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Mul_Ovf;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_mul_overflow", false, d);
    }
    internal sealed class Mul_ovf_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Mul_Ovf_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Binary("__builtin_mul_overflow", true, d);
    }

    internal sealed class Conv_ovf_i1Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I1;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i1", false, d);
    }
    internal sealed class Conv_ovf_i1_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I1_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i1", true, d);
    }
    internal sealed class Conv_ovf_u1Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U1;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u1", false, d);
    }
    internal sealed class Conv_ovf_u1_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U1_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u1", true, d);
    }
    internal sealed class Conv_ovf_i2Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I2;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i2", false, d);
    }
    internal sealed class Conv_ovf_i2_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I2_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i2", true, d);
    }
    internal sealed class Conv_ovf_u2Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U2;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u2", false, d);
    }
    internal sealed class Conv_ovf_u2_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U2_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u2", true, d);
    }
    internal sealed class Conv_ovf_i4Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I4;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i4", false, d);
    }
    internal sealed class Conv_ovf_i4_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I4_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i4", true, d);
    }
    internal sealed class Conv_ovf_u4Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U4;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u4", false, d);
    }
    internal sealed class Conv_ovf_u4_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U4_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u4", true, d);
    }
    internal sealed class Conv_ovf_i8Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I8;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i8", false, d);
    }
    internal sealed class Conv_ovf_i8_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I8_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i8", true, d);
    }
    internal sealed class Conv_ovf_u8Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U8;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u8", false, d);
    }
    internal sealed class Conv_ovf_u8_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U8_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u8", true, d);
    }
    internal sealed class Conv_ovf_iConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i", false, d);
    }
    internal sealed class Conv_ovf_i_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_I_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("i", true, d);
    }
    internal sealed class Conv_ovf_uConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u", false, d);
    }
    internal sealed class Conv_ovf_u_unConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_Ovf_U_Un;
        public override ExpressionEmitter Prepare(DecodeContext d) => OverflowUtilities.Convert("u", true, d);
    }

    internal sealed class NegConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Neg;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.Unary("-", true, decodeContext);
    }

    internal sealed class NotConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Not;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.Unary("~", false, decodeContext);
    }

    internal sealed class ShlConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Shl;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.Shift("<<", true, decodeContext);   // unsigned avoids C UB on overflow
    }

    internal sealed class ShrConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Shr;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.Shift(">>", false, decodeContext);  // arithmetic shift (gcc semantics)
    }

    internal sealed class Shr_UnConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Shr_Un;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.Shift(">>", true, decodeContext);
    }

    internal sealed class Div_UnConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Div_Un;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.UnsignedBinary("/", decodeContext);
    }

    internal sealed class Rem_UnConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Rem_Un;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) =>
            MgrtConverterUtilities.UnsignedBinary("%", decodeContext);
    }

    internal sealed class Conv_R_UnConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Conv_R_Un;

        public override ExpressionEmitter Prepare(DecodeContext decodeContext)
        {
            var si = decodeContext.PopStack();
            var stackType = MgrtConverterUtilities.IntegerStackType(si.TargetType, decodeContext);
            if (stackType == null)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid conv.r.un operand: Location={0}, Type={1}",
                    decodeContext.CurrentCode.RawLocation, si.TargetType.FriendlyName);
            }
            var result = decodeContext.PushStack(decodeContext.PrepareContext.MetadataContext.DoubleType);
            var u = MgrtConverterUtilities.UnsignedCast(stackType, decodeContext);
            return (extractContext, _) => new[] { string.Format(
                "{0} = (double)({1}){2}",
                extractContext.GetSymbolName(result), u, extractContext.GetSymbolName(si)) };
        }
    }

    // switch: a chain of conditional gotos; falls through to the next instruction.
    internal sealed class SwitchConverter : ILConverter<Instruction[]>
    {
        public override OpCode OpCode => OpCodes.Switch;

        public override ExpressionEmitter Prepare(Instruction[] targets, DecodeContext decodeContext)
        {
            var si = decodeContext.PopStack();
            if (!si.TargetType.IsInt32StackFriendlyType)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid switch value: Location={0}, Type={1}",
                    decodeContext.CurrentCode.RawLocation, si.TargetType.FriendlyName);
            }
            var labels = targets.Select(t => decodeContext.EnqueueNewPath(t.Offset)).ToArray();
            return (extractContext, _) => labels.Select((label, index) => string.Format(
                "if ((uint32_t){0} == {1}u) goto {2}",
                extractContext.GetSymbolName(si), index, label)).ToArray();
        }
    }

    // leave (long form): same as leave.s.
    internal sealed class LeaveConverter : InlineBrTargetConverter
    {
        public override OpCode OpCode => OpCodes.Leave;

        public override bool IsEndOfPath => true;

        public override ExpressionEmitter Prepare(ICodeInformation operand, DecodeContext decodeContext)
        {
            decodeContext.EnqueueNewPath(operand.Offset);
            var continuationIndex = decodeContext.RegisterLeaveContinuation(
                decodeContext.CurrentCode.Offset, operand.Offset);

            return (extractContext, _) => new[] { string.Format(
                "il2c_leave({0}, {1})",
                extractContext.GetExceptionNestedFrameIndexName(),
                continuationIndex) };
        }
    }

    internal sealed class Stind_i1Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_I1;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    internal sealed class Stind_i2Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_I2;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    internal sealed class Stind_i8Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_I8;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    internal sealed class Stind_r4Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_R4;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    internal sealed class Stind_r8Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_R8;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    internal sealed class Stind_iConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_I;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => StindConverter_Utilities.Prepare(decodeContext);
    }

    // unbox: pushes a managed pointer into the box (no copy), unlike unbox.any.
    internal sealed class UnboxConverter : InlineTypeConverter
    {
        public override OpCode OpCode => OpCodes.Unbox;

        public override ExpressionEmitter Prepare(ITypeInformation operand, DecodeContext decodeContext)
        {
            var si = decodeContext.PopStack();
            if (si.TargetType.IsValueType || si.TargetType.IsByReference || si.TargetType.IsPointer)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid type at stack: Location={0}, TokenType={1}, StackType={2}",
                    decodeContext.CurrentCode.RawLocation, operand.FriendlyName, si.TargetType.FriendlyName);
            }
            var symbol = decodeContext.PushStack(operand.MakeByReference());
            return (extractContext, _) => new[] { string.Format(
                "{0} = il2c_unbox({1}, {2})",
                extractContext.GetSymbolName(symbol),
                extractContext.GetSymbolName(si),
                operand.MangledUniqueName) };
        }
    }

    // readonly. (before ldelema) and volatile. only carry hints; nothing to emit.
    internal sealed class ReadonlyConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Readonly;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => emptyEmitter;
    }

    internal sealed class VolatileConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Volatile;
        public override ExpressionEmitter Prepare(DecodeContext decodeContext) => emptyEmitter;
    }
}
