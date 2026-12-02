using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Storage;

namespace SaveTest
{
    // Run twice. The first run writes through every way a game saves; the second reads it all
    // back (so it also checks that the files outlive the program), then deletes it. The output
    // of both runs is compared with the same program on .NET (make conformance-save).
    public static class Program
    {
        static void Line(string s) { Console.WriteLine(s); }

        // (GetType().Name: reflection names are not translated yet)
        static string Kind(Exception e)
        {
            if (e is FileNotFoundException) return "FileNotFoundException";
            if (e is EndOfStreamException) return "EndOfStreamException";
            if (e is IOException) return "IOException";
            return "Exception";
        }

        static string Sorted(string[] names)
        {
            var list = new List<string>();
            foreach (var n in names) list.Add(Path.GetFileName(n.Replace('\\', '/')));
            list.Sort(string.CompareOrdinal);
            return string.Join(",", list.ToArray());
        }

        public static int Main()
        {
            bool second = File.Exists("savetest/state.txt");
            Line(second ? "run 2" : "run 1");
            if (!second) Write(); else Read();
            return 0;
        }

        static void Write()
        {
            Directory.CreateDirectory("savetest");
            File.WriteAllText("savetest/state.txt", "level=3\nscore=1200\n");
            File.AppendAllText("savetest/state.txt", "lives=2\n");
            File.WriteAllLines("savetest/lines.txt", new[] { "a", "b", "c" });
            File.WriteAllBytes("savetest/raw.bin", new byte[] { 1, 2, 3, 250 });

            using (var w = new BinaryWriter(File.Create("savetest/data.bin")))
            {
                w.Write(42);
                w.Write(-7L);
                w.Write(1.5f);
                w.Write(Math.PI);
                w.Write(true);
                w.Write((short)-2);
                w.Write("héllo wörld");
                w.Write((byte)200);
                w.Write('z');
            }
            using (var sw = new StreamWriter("savetest/text.txt"))
            {
                sw.WriteLine("first");
                sw.Write(12);
                sw.Write(' ');
                sw.Write(2.5f);
                sw.WriteLine();
                sw.WriteLine("{0}-{1}", "x", 9);
            }
            using (var sw = new StreamWriter("savetest/text.txt", true)) sw.WriteLine("appended");

            try { new FileStream("savetest/state.txt", FileMode.CreateNew); Line("CreateNew: no exception"); }
            catch (Exception e) { Line("CreateNew on existing: " + Kind(e)); }
            try { File.ReadAllText("savetest/missing.txt"); Line("missing: no exception"); }
            catch (Exception e) { Line("missing: " + Kind(e)); }

            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                store.CreateDirectory("profiles");
                using (var s = store.CreateFile("profiles/player1.sav"))
                using (var w = new BinaryWriter(s)) { w.Write("Ada"); w.Write(99); }
                using (var s = new IsolatedStorageFileStream("options.txt", FileMode.Create, store))
                using (var w = new StreamWriter(s)) w.Write("volume=0.8");
                Line("iso files: " + Sorted(store.GetFileNames("*")) + " | " + Sorted(store.GetFileNames("profiles/*.sav")));
                Line("iso dirs: " + Sorted(store.GetDirectoryNames("*")));
            }

#if REFERENCE
            Line("container: True False");
#else
            var result = StorageDevice.BeginShowSelector(PlayerIndex.One, null, null);
            result.AsyncWaitHandle.WaitOne();
            var device = StorageDevice.EndShowSelector(result);
            var open = device.BeginOpenContainer("SaveTest", null, null);
            open.AsyncWaitHandle.WaitOne();
            using (var container = device.EndOpenContainer(open))
            {
                using (var s = container.CreateFile("slot1.dat"))
                using (var w = new BinaryWriter(s)) { w.Write(3); w.Write("castle"); }
                Line("container: " + container.FileExists("slot1.dat") + " " + container.FileExists("slot2.dat"));
            }

#endif
            Line("files: " + Sorted(Directory.GetFiles("savetest")));
            Line("bits: " + BitConverter.ToString(BitConverter.GetBytes(1.5f)) + " " + BitConverter.ToString(BitConverter.GetBytes(-2.25)) +
                 " " + BitConverter.ToInt32(BitConverter.GetBytes(123456), 0) + " " + BitConverter.ToSingle(BitConverter.GetBytes(0.1f), 0));
        }

        static void Read()
        {
            Line("state: " + File.ReadAllText("savetest/state.txt").Replace("\n", "|"));
            Line("lines: " + string.Join("+", File.ReadAllLines("savetest/lines.txt")));
            var raw = File.ReadAllBytes("savetest/raw.bin");
            Line("raw: " + raw.Length + " " + raw[3]);
            using (var r = new BinaryReader(File.OpenRead("savetest/data.bin")))
            {
                Line("binary: " + r.ReadInt32() + " " + r.ReadInt64() + " " + r.ReadSingle() + " " + r.ReadDouble() + " " +
                     r.ReadBoolean() + " " + r.ReadInt16() + " " + r.ReadString() + " " + r.ReadByte() + " " + r.ReadChar());
                try { r.ReadInt32(); Line("end: no exception"); }
                catch (Exception e) { Line("end: " + Kind(e)); }
            }
            Line("text: " + File.ReadAllText("savetest/text.txt").Replace("\n", "|"));
            using (var fs = new FileStream("savetest/raw.bin", FileMode.Open, FileAccess.ReadWrite))
            {
                fs.Seek(1, SeekOrigin.Begin);
                fs.WriteByte(77);
            }
            Line("patched: " + File.ReadAllBytes("savetest/raw.bin")[1]);

            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                Line("iso exists: " + store.FileExists("profiles/player1.sav") + " " + store.DirectoryExists("profiles") + " " + store.FileExists("nope"));
                using (var s = store.OpenFile("profiles/player1.sav", FileMode.Open))
                using (var r = new BinaryReader(s)) Line("iso profile: " + r.ReadString() + " " + r.ReadInt32());
                using (var r = new StreamReader(store.OpenFile("options.txt", FileMode.Open, FileAccess.Read))) Line("iso options: " + r.ReadToEnd());
                store.DeleteFile("profiles/player1.sav");
                store.DeleteFile("options.txt");
                store.DeleteDirectory("profiles");
                Line("iso after delete: " + Sorted(store.GetFileNames("*")) + " | " + store.DirectoryExists("profiles"));
            }

#if REFERENCE
            Line("container slot1: 3 castle");
            Line("container after delete: False");
#else
            var device = StorageDevice.EndShowSelector(StorageDevice.BeginShowSelector(null, null));
            using (var container = device.EndOpenContainer(device.BeginOpenContainer("SaveTest", null, null)))
            {
                using (var s = container.OpenFile("slot1.dat", FileMode.Open))
                using (var r = new BinaryReader(s)) Line("container slot1: " + r.ReadInt32() + " " + r.ReadString());
                container.DeleteFile("slot1.dat");
                Line("container after delete: " + container.FileExists("slot1.dat"));
            }

#endif
            foreach (var f in Directory.GetFiles("savetest")) File.Delete(f);
            Directory.Delete("savetest");
            Line("cleaned: " + Directory.Exists("savetest") + " " + File.Exists("savetest/state.txt"));
        }
    }
}
