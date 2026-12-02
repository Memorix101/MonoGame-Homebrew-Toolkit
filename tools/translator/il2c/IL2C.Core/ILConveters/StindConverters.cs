////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

using System;

using Mono.Cecil.Cil;

using IL2C.Translators;

namespace IL2C.ILConverters
{
    internal static class StindConverter_Utilities
    {
        public static ExpressionEmitter Prepare(
            DecodeContext decodeContext)
        {
            // NOTE: This method's sharing for the stind opcode family.
            //   IL2C can recognize target type implicitly.
            //   Because IL2C can type inference at evaluation stack, so don't need stind's opcode attribute.

            var siValue = decodeContext.PopStack();
            var siReference = decodeContext.PopStack();

            if (siReference.TargetType.IsByReference)
            {
                var dereferencedType = siReference.TargetType.ElementType;
                // MonoGame Homebrew Toolkit: stind.r4/r8 store any F value (IL2C keeps float sums as
                // double on its stack), and stind.i1/i2/i4 store an int32 into smaller integers or
                // enums (ECMA-335 III.3.62: the value is converted to the type of the location).
                var convertible =
                    (dereferencedType.IsFloatStackFriendlyType && siValue.TargetType.IsFloatStackFriendlyType) ||
                    ((dereferencedType.IsInt32StackFriendlyType || dereferencedType.IsEnum) && siValue.TargetType.IsInt32StackFriendlyType) ||
                    // MonoGame Homebrew Toolkit (fix 69): null into a reference location of any type
                    // (default(T) for an array T: IsAssignableFrom has no rule for arrays and null)
                    (!dereferencedType.IsValueType && siValue.TargetType.Equals(decodeContext.PrepareContext.MetadataContext.UntypedReferenceType));
                if (!convertible && dereferencedType.IsAssignableFrom(siValue.TargetType) == false)
                {
                    throw new InvalidProgramSequenceException(
                        "Invalid managed reference: Location={0}, ReferenceType={1}, Value={2}",
                        decodeContext.CurrentCode.RawLocation,
                        siReference.TargetType.FriendlyName,
                        siValue.TargetType.FriendlyName);
                }
            }
            else
            {
                throw new InvalidProgramSequenceException(
                    "Invalid type at stack: Location={0}, ReferenceType={1}, Value={2}",
                    decodeContext.CurrentCode.RawLocation,
                    siReference.TargetType.FriendlyName,
                    siValue.TargetType.FriendlyName);
            }

            var codeInformation = decodeContext.CurrentCode;

            return (extractContext, _) =>
            {
                var rightExpression = extractContext.GetRightExpression(
                    siReference.TargetType.ElementType, siValue);
                if (rightExpression == null)
                {
                    throw new InvalidProgramSequenceException(
                        "Invalid store operation: Location={0}, ReferenceType={1}, Value={2}",
                        codeInformation.RawLocation,
                    siReference.TargetType.FriendlyName,
                    siValue.TargetType.FriendlyName);
                }

                return new[] { string.Format(
                    "*{0} = {1}",
                    extractContext.GetSymbolName(siReference),
                    rightExpression) };
            };
        }
    }

    internal sealed class Stind_i4Converter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_I4;

        public override ExpressionEmitter Prepare(
            DecodeContext decodeContext)
        {
            return StindConverter_Utilities.Prepare(decodeContext);
        }
    }

    internal sealed class Stind_RefConverter : InlineNoneConverter
    {
        public override OpCode OpCode => OpCodes.Stind_Ref;

        public override ExpressionEmitter Prepare(
            DecodeContext decodeContext)
        {
            return StindConverter_Utilities.Prepare(decodeContext);
        }
    }
}
