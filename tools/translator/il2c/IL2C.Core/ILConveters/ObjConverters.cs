// MonoGame Homebrew Toolkit addition: ldobj / stobj (not in upstream IL2C).
// Roslyn emits them for generic code that reads or writes through `ref T`; after
// monomorphization T is concrete, and they behave exactly like ldind / stind with the type
// taken from the managed reference on the evaluation stack (ECMA-335 III.4.13, III.4.29).

using Mono.Cecil.Cil;

using IL2C.Metadata;
using IL2C.Translators;

namespace IL2C.ILConverters
{
    internal sealed class LdobjConverter : InlineTypeConverter
    {
        public override OpCode OpCode => OpCodes.Ldobj;

        public override ExpressionEmitter Prepare(ITypeInformation operand, DecodeContext decodeContext)
        {
            return LdindConverterUtilities.Prepare(decodeContext);
        }
    }

    internal sealed class StobjConverter : InlineTypeConverter
    {
        public override OpCode OpCode => OpCodes.Stobj;

        public override ExpressionEmitter Prepare(ITypeInformation operand, DecodeContext decodeContext)
        {
            return StindConverter_Utilities.Prepare(decodeContext);
        }
    }
}

namespace IL2C.ILConverters
{
    // MonoGame Homebrew Toolkit addition: ldelem <T> (ldelem.any). C# emits it for every array of
    // structs (Vector2[] a; a[i]) and for T[] in generic code. Upstream only had the typed forms.
    internal sealed class Ldelem_anyConverter : InlineTypeConverter
    {
        public override OpCode OpCode => OpCodes.Ldelem_Any;

        public override ExpressionEmitter Prepare(ITypeInformation operand, DecodeContext decodeContext)
        {
            return LdelemConverterUtilities.Prepare(
                elementType => operand.IsAssignableFrom(elementType),
                arrayType => arrayType.ElementType,
                false,
                decodeContext);
        }
    }
}
