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

using IL2C.Metadata;
using IL2C.Translators;

namespace IL2C.ILConverters
{
    internal sealed class LdtokenConverters : InlineMemberConverter
    {
        public override OpCode OpCode => OpCodes.Ldtoken;

        public override ExpressionEmitter Prepare(
            IMemberInformation member, DecodeContext decodeContext)
        {
            // ECMA-335 III.4.17 ldtoken - load the runt ime representat ion of a metadata

            var field = member as IFieldInformation;
            if (field != null)
            {
                if (field.DeclaredValue == null)
                {
                    throw new InvalidProgramSequenceException(
                        "Invalid declared value: Location={0}, FieldType={1}",
                        decodeContext.CurrentCode.RawLocation,
                        field.FriendlyName);
                }

                var resourceData = (byte[])field.DeclaredValue;
                var declaredValueName = decodeContext.PrepareContext.
                    RegisterDeclaredValues(field, resourceData);

                // HACK: Push RuntimeFieldHandle with specific declared values hint.
                //   (Prepare to call the "RuntimeHelpers.InitializeArray") method, see the CallConverter.)
                var symbol = decodeContext.PushStack(
                    decodeContext.PrepareContext.MetadataContext.RuntimeFieldHandle,
                    declaredValueName);

                // Register referenced field type (at the file scope).
                decodeContext.PrepareContext.RegisterType(field.FieldType, decodeContext.Method);

                // Store into RuntimeFieldHandle structure.
                return (extractContext, _) => new[] {
                    // MonoGame Homebrew Toolkit (fix 65): the size of the C array, not of the CLR data:
                    //   the declared values are written in the C element type (wchar_t is 4 bytes on
                    //   Linux, so "new[] { 'R', 'I', 'F', 'F' }" got only the first two chars).
                    string.Format(
                        "{0}.size__ = sizeof({1})",
                        extractContext.GetSymbolName(symbol),
                        declaredValueName),
                    string.Format(
                        "{0}.field__ = {1}",
                        extractContext.GetSymbolName(symbol),
                        declaredValueName) };
            }

            // MonoGame Homebrew Toolkit (fix 41): typeof(T) is "ldtoken T; call Type.GetTypeFromHandle".
            if (member is ITypeInformation type)
            {
                var typeSymbol = decodeContext.PushStack(
                    decodeContext.PrepareContext.MetadataContext.RuntimeTypeHandle);
                decodeContext.PrepareContext.RegisterType(type, decodeContext.Method);
                // Fix 69: arrays have no runtime type of their own: typeof(int[]) is System.Array's
                // (so the Types of two array types compare equal).
                var runtimeName = type.IsArray ? "System_Array" : type.MangledUniqueName;
                return (extractContext, _) => new[] {
                    string.Format(
                        "{0}.type__ = il2c_typeof({1})",
                        extractContext.GetSymbolName(typeSymbol),
                        runtimeName) };
            }

            throw new InvalidProgramSequenceException(
                "Unknown token: Location={0}, TokenType={1}",
                decodeContext.CurrentCode.RawLocation,
                member.FriendlyName);
        }
    }
}
