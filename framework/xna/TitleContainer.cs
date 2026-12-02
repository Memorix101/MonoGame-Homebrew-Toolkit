// Microsoft.Xna.Framework.TitleContainer (MonoGame 3.5 API): opens the files of the game
// (MGCB /copy items, e.g. level text files), which the content pipeline stores in the package
// as raw assets. Names are relative to the game's directory, so "Content/Levels/0.txt" finds
// the raw asset "Levels/0.txt" of the content root; case and '\' do not matter (as on
// Windows). The stream is a read-only MemoryStream over a copy of the file.

using System;
using System.IO;

namespace Microsoft.Xna.Framework
{
    public static class TitleContainer
    {
        private const int AssetRaw = 5;

        public static Stream OpenStream(string name)
        {
            if (name == null) throw new ArgumentNullException("name");
            int asset = Find(name);
            if (asset < 0) throw new FileNotFoundException(name);
            byte[] data = new byte[Native.mgrt_content_size(asset)];
            Native.mgrt_content_copy(asset, data);
            return new MemoryStream(data, false);
        }

        private static int Find(string name)
        {
            int asset = Native.mgrt_content_find(name);
            if (asset >= 0 && Native.mgrt_content_type(asset) == AssetRaw) return asset;
            // The content root ("Content" in MonoGame's templates) is the package root.
            string n = name.Replace('\\', '/');
            while (n.StartsWith("./")) n = n.Substring(2);
            int slash = n.IndexOf('/');
            if (slash > 0)
            {
                asset = Native.mgrt_content_find(n.Substring(slash + 1));
                if (asset >= 0 && Native.mgrt_content_type(asset) == AssetRaw) return asset;
            }
            return -1;
        }
    }
}
