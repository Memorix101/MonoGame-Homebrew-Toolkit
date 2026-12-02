// Adds Mgrt.Entry.Run(): calls the game's Main, so the C entry point of the runtime
// (runtime/core/mgrt_core.c) does not depend on the name of the game. Main(string[] args)
// gets an empty array; a return value is dropped.

using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal static class Entry
    {
        public static void Add(ModuleDefinition module)
        {
            var main = module.EntryPoint ?? throw new LinkException("the assembly has no entry point (Main)");
            var type = new TypeDefinition("Mgrt", "Entry",
                TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
                module.TypeSystem.Object);
            var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
                module.TypeSystem.Void);
            var il = run.Body.GetILProcessor();
            if (main.Parameters.Count == 1)
            {
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Newarr, module.TypeSystem.String);
            }
            il.Emit(OpCodes.Call, main);
            if (main.ReturnType.MetadataType != MetadataType.Void) il.Emit(OpCodes.Pop);
            il.Emit(OpCodes.Ret);
            type.Methods.Add(run);
            module.Types.Add(type);
        }
    }
}
