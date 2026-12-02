// The content assets a game loads, for the content pipeline: the string constants passed to
// ContentManager.Load<T> in the game's code. The package of a console then holds only those
// (a Content.mgcb often lists more than the game uses, and console memory is small).
//
// Conservative: if any Load call gets a name that is not a constant (a variable, a
// concatenation, a helper method's parameter), the file says "*" and everything is kept.
// Asset names are written as the game spells them; xnapipe compares them as the runtime does.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal static class ContentAssets
    {
        public static void Write(ModuleDefinition module, string path)
        {
            var names = new SortedSet<string>(System.StringComparer.Ordinal);
            bool dynamic = false;
            string dynamicAt = null;
            foreach (var type in module.GetTypes())
            {
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    var code = method.Body.Instructions;
                    for (int i = 0; i < code.Count; i++)
                    {
                        if ((code[i].OpCode != OpCodes.Call && code[i].OpCode != OpCodes.Callvirt) ||
                            !(code[i].Operand is MethodReference m) || m.Name != "Load" || m.Parameters.Count != 1 ||
                            !IsContentManager(m.DeclaringType))
                            continue;
                        if (i > 0 && code[i - 1].OpCode == OpCodes.Ldstr)
                            names.Add((string)code[i - 1].Operand);
                        else if (!dynamic)
                        {
                            dynamic = true;
                            dynamicAt = method.FullName;
                        }
                    }
                }
            }
            var lines = new List<string>();
            if (dynamic) lines.Add("* # asset name computed in " + dynamicAt);
            lines.AddRange(names);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllLines(path, lines);
        }

        private static bool IsContentManager(TypeReference type)
        {
            for (var t = type; t != null;)
            {
                if (t.FullName == "Microsoft.Xna.Framework.Content.ContentManager") return true;
                TypeDefinition def;
                try { def = t.Resolve(); } catch (AssemblyResolutionException) { return false; }
                t = def?.BaseType;
            }
            return false;
        }
    }
}
