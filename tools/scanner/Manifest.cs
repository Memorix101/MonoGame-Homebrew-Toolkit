// The support manifest: documentation comment IDs of everything our implementation provides.
//
// Format: one ID per line; '#' at the start of a line or after a space starts a comment. An entry ending in '*' matches every ID that
// starts with the text before it ("M:System.Math.*"). A type entry ("T:...") only says the
// type exists; members need their own entries.

using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Mgrt.Scanner
{
    internal sealed class Manifest
    {
        private readonly HashSet<string> exact = new HashSet<string>();
        private readonly List<string> prefixes = new List<string>();

        public int Count => exact.Count + prefixes.Count;

        public void Add(string id)
        {
            id = id.Trim();
            if (id.Length == 0 || id.StartsWith("#")) return;
            if (id.EndsWith("*")) prefixes.Add(id.Substring(0, id.Length - 1));
            else exact.Add(id);
        }

        public void Load(string path)
        {
            foreach (var line in File.ReadAllLines(path))
            {
                // '#' starts a comment at the start of a line or after whitespace ("#ctor" is part of IDs).
                var t = line.TrimStart();
                if (t.StartsWith("#")) continue;
                var hash = t.IndexOf(" #");
                Add(hash >= 0 ? t.Substring(0, hash) : t);
            }
        }

        public bool Supports(string id) => exact.Contains(id) || prefixes.Any(id.StartsWith);
    }
}
