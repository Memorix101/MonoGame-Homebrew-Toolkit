using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Features
{
    public static class Native
    {
#if REFERENCE
        // Reference run under real .NET: same checks, printed by managed code.
        public static void mgrt_check(int id, int ok) { Console.WriteLine("check " + id + " " + (ok != 0 ? "ok" : "FAIL")); }
#else
        [DllImport("__Internal")]
        public static extern void mgrt_check(int id, int ok);
#endif
    }

    // ---- generics (user defined, monomorphized or shared?) ----
    public class Pool<T>
    {
        private T[] items = new T[4];
        private int count;
        public void Add(T item)
        {
            if (count == items.Length)
            {
                T[] bigger = new T[items.Length * 2];
                for (int i = 0; i < count; i++) bigger[i] = items[i];
                items = bigger;
            }
            items[count++] = item;
        }
        public T this[int index] { get { return items[index]; } }
        public int Count { get { return count; } }
    }

    public struct Pair<A, B>
    {
        public A First;
        public B Second;
        public Pair(A a, B b) { First = a; Second = b; }
    }

    public static class Util
    {
        public static T Pick<T>(bool first, T a, T b) { return first ? a : b; }
        public static void Swap<T>(ref T a, ref T b) { T t = a; a = b; b = t; }
    }

    // A class derived from List<T> (Farseer's Vertices); NestedPoints below is the nested variant.
    public class Points : List<int>
    {
        public Points() { }
        public Points(IEnumerable<int> items) { AddRange(items); }
    }

    // self-referencing generic type and a generic base class
    public class Node<T>
    {
        public T Value;
        public Node<T> Next;
        public Node(T value, Node<T> next) { Value = value; Next = next; }
    }

    public class Holder<T> { public T Item; public virtual int Kind() { return 1; } }
    public class IntHolder : Holder<int> { public override int Kind() { return 2; } }

    // ---- interfaces ----
    public interface IUpdatable { int Update(int dt); }
    public interface INamed { int Id { get; } }
    public class Mover : IUpdatable, INamed
    {
        public int Pos;
        public int Update(int dt) { Pos += dt; return Pos; }
        public int Id { get { return 7; } }
    }
    public struct Counter : IUpdatable
    {
        public int N;
        public int Update(int dt) { N += dt; return N; }
    }

    // ---- delegates / events ----
    public delegate int IntOp(int x);
    public delegate void IntAction(int x);
    public class Button
    {
        public event IntAction Clicked;
        public void Click(int v) { if (Clicked != null) Clicked(v); }
    }

    // ---- static constructor ----
    public static class Tables
    {
        public static readonly int[] Squares;
        public static int InitCount;
        static Tables()
        {
            InitCount++;
            Squares = new int[8];
            for (int i = 0; i < 8; i++) Squares[i] = i * i;
        }
    }

    // ---- enums ----
    public enum State { Idle, Running = 5, Dead }
    [Flags] public enum Effects { None = 0, FlipH = 1, FlipV = 2 }

    // ---- exceptions ----
    public class GameOverException : Exception
    {
        public int Score;
        public GameOverException(int score) : base("game over") { Score = score; }
    }

    public class Program
    {
        static int Twice(int x) { return x * 2; }
        int instanceAdd = 3;

        static int TestGenerics()
        {
            Pool<int> ints = new Pool<int>();
            for (int i = 0; i < 10; i++) ints.Add(i);
            Pool<string> strs = new Pool<string>();
            strs.Add("a"); strs.Add("bc");
            Pair<int, float> p = new Pair<int, float>(3, 1.5f);
            int m = Util.Pick(false, 4, 9);
            string ps = Util.Pick(true, "x", "yy");
            int s1 = 1, s2 = 2;
            Util.Swap(ref s1, ref s2);
            Node<int> list = new Node<int>(1, new Node<int>(2, new Node<int>(3, null)));
            int nsum = 0;
            for (Node<int> n = list; n != null; n = n.Next) nsum += n.Value;
            Holder<int> h = new IntHolder();
            h.Item = 5;
            return (ints.Count == 10 && ints[9] == 9 && strs[1].Length == 2 && p.First == 3 && p.Second == 1.5f
                && m == 9 && ps == "x" && s1 == 2 && s2 == 1 && nsum == 6 && h.Kind() == 2 && h.Item == 5) ? 1 : 0;
        }

        static int TestInterfaces()
        {
            IUpdatable u = new Mover();
            u.Update(2); u.Update(3);
            INamed n = (INamed)u;
            Counter c = new Counter();
            IUpdatable boxed = c;           // boxing a struct into an interface
            boxed.Update(4);
            Native.mgrt_check(21, ((Mover)u).Pos == 5 ? 1 : 0);
            Native.mgrt_check(22, n.Id == 7 ? 1 : 0);
            int b = boxed.Update(1);
            Native.mgrt_check(23, b == 5 ? 1 : 0);
            Native.mgrt_check(24, c.N == 0 ? 1 : 0);
            Native.mgrt_check(25, b);
            return (((Mover)u).Pos == 5 && n.Id == 7 && b == 5 && c.N == 0) ? 1 : 0;
        }

        static int TestDelegates()
        {
            IntOp op = Twice;
            IntOp f = x => x + 1;
            int captured = 10;
            IntOp g = x => x + captured;   // closure
            captured = 20;
            Button b = new Button();
            int sum = 0;
            b.Clicked += v => sum += v;
            b.Clicked += v => sum += v * 10;        // multicast
            b.Click(2);
            return (op(4) == 8 && f(4) == 5 && g(1) == 21 && sum == 22) ? 1 : 0;
        }

        static int TestStaticCtor()
        {
            return (Tables.Squares[7] == 49 && Tables.Squares[3] == 9 && Tables.InitCount == 1) ? 1 : 0;
        }

        static int TestEnumsAndSwitch()
        {
            State s = State.Running;
            int r;
            switch (s)
            {
                case State.Idle: r = 1; break;
                case State.Running: r = 2; break;
                default: r = 3; break;
            }
            Effects e = Effects.FlipH | Effects.FlipV;
            return (r == 2 && (int)State.Dead == 6 && (e & Effects.FlipV) != 0) ? 1 : 0;
        }

        static int TestExceptions()
        {
            int stage = 0;
            try
            {
                stage = 1;
                throw new GameOverException(42);
            }
            catch (GameOverException ex)
            {
                if (ex.Score == 42 && ex.Message == "game over") stage = 2;
            }
            finally
            {
                stage += 10;
            }
            int caught = 0;
            try
            {
                int[] a = new int[2];
                int idx = stage;          // 12, out of range
                a[idx] = 1;
            }
            catch (IndexOutOfRangeException)
            {
                caught = 1;
            }
            return (stage == 12 && caught == 1) ? 1 : 0;
        }

        static int TestForeachAndStrings()
        {
            int[] arr = { 1, 2, 3, 4 };
            int sum = 0;
            foreach (int v in arr) sum += v;
            string s = "Score: " + sum;               // string.Concat + Int32.ToString
            string t = string.Concat("ab", "cd");
            return (sum == 10 && s == "Score: 10" && t.Length == 4 && t[2] == 'c') ? 1 : 0;
        }

        static int TestBoxingAndObject()
        {
            object o = 5;
            int back = (int)o;
            object f = 2.5f;
            return (back == 5 && o is int && !(o is float) && f is float && o.Equals(5)) ? 1 : 0;
        }

        static int TestDouble()
        {
            double d = Math.Sqrt(16.0);
            float fsin = (float)Math.Sin(0.0);
            Native.mgrt_check(31, d == 4.0 ? 1 : 0);
            Native.mgrt_check(32, fsin == 0f ? 1 : 0);
            Native.mgrt_check(33, Math.Abs(-3) == 3 ? 1 : 0);
            return (d == 4.0 && fsin == 0f && Math.Abs(-3) == 3) ? 1 : 0;
        }

        static int TestInstanceDelegate()
        {
            Program p = new Program();
            IntOp f = p.AddInstance;
            return f(4) == 7 ? 1 : 0;
        }
        int AddInstance(int x) { return x + instanceAdd; }

        static int TestList()
        {
            List<int> l = new List<int>();
            for (int i = 0; i < 20; i++) l.Add(19 - i);
            l.Remove(5);
            l.RemoveAt(0);                         // removes 19
            l.Insert(0, 100);
            int sum = 0;
            foreach (int v in l) sum += v;         // List<T>.Enumerator, struct, Dispose via constrained call
            l.Sort();
            l.Sort((a, b) => b - a);               // Comparison<int> from a lambda
            int removed = l.RemoveAll(v => v % 2 == 0);
            List<string> names = new List<string>();
            names.Add("player"); names.Add("enemy");
            Native.mgrt_check(41, sum == 100 + 171 - 5 ? 1 : 0);
            Native.mgrt_check(42, l[0] == 17 && l[l.Count - 1] == 1 ? 1 : 0);
            Native.mgrt_check(43, removed == 11 && l.Count == 8 ? 1 : 0);
            Native.mgrt_check(44, names.Contains("enemy") && names.IndexOf("x") == -1 && l.Contains(3) ? 1 : 0);
            return (sum == 266 && l[0] == 17 && removed == 11 && names.Contains("enemy") && l.Contains(3)) ? 1 : 0;
        }

        static int TestDictionary()
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            d.Add("one", 1);
            d["two"] = 2;
            d["three"] = 3;
            d["two"] = 22;
            for (int i = 0; i < 50; i++) d["k" + i] = i;   // forces resizes
            d.Remove("k10");
            int v;
            bool found = d.TryGetValue("two", out v);
            bool missing = d.TryGetValue("k10", out v);
            int keySum = 0;
            foreach (KeyValuePair<string, int> kv in d) keySum += kv.Value;
            Dictionary<int, string> byId = new Dictionary<int, string>();
            byId[7] = "seven";
            Native.mgrt_check(51, found && !missing ? 1 : 0);
            Native.mgrt_check(52, d.Count == 52 ? 1 : 0);
            Native.mgrt_check(53, keySum == 1 + 22 + 3 + 1225 - 10 ? 1 : 0);
            Native.mgrt_check(54, byId[7] == "seven" && byId.ContainsKey(7) && !byId.ContainsKey(8) ? 1 : 0);
            return (found && !missing && d.Count == 52 && keySum == 1241 && byId[7] == "seven") ? 1 : 0;
        }

        static int TestFuncAction()
        {
            Func<int, int, int> add = (a, b) => a + b;
            int total = 0;
            Action<int> acc = x => total += x;
            acc(add(2, 3));
            acc(add(10, 20));
            Func<string> f = () => "hi";
            return (total == 35 && f() == "hi") ? 1 : 0;
        }

        static int TestBclExceptions()
        {
            int hits = 0;
            Dictionary<string, int> d = new Dictionary<string, int>();
            try { int x = d["missing"]; }
            catch (KeyNotFoundException) { hits += 1; }

            List<int> l = new List<int>();
            l.Add(1);
            try { int x = l[5]; }
            catch (ArgumentException ex) { if (ex is ArgumentOutOfRangeException) hits += 10; }   // caught via base class

            try { foreach (int v in l) l.Add(v); }
            catch (InvalidOperationException ex) { if (ex.Message.Length > 0) hits += 100; }

            try { d.Add("a", 1); d.Add("a", 2); }
            catch (ArgumentException) { hits += 1000; }

            try { throw new ArgumentNullException("name"); }
            catch (Exception ex) { if (((ArgumentNullException)ex).ParamName == "name") hits += 10000; }

            Native.mgrt_check(61, hits);
            return hits == 11111 ? 1 : 0;
        }

        // System.Random with a seed gives the same numbers as .NET (the seeded algorithm of
        // .NET Framework, which .NET 8 still uses for seeded instances); Int32.ToString(format)
        // and Debug.WriteLine (stripped in Release, as in .NET).
        static int TestRandomAndFormat()
        {
            Random rnd = new Random(42);
            int a = rnd.Next(), b = rnd.Next(100), c = rnd.Next(3, 20);
            double d = rnd.NextDouble();
            Random r2 = new Random(42);
            bool same = r2.Next() == a;
            Native.mgrt_check(151, a == 1434747710 && b == 14 && c == 5 ? 1 : 0);
            Native.mgrt_check(152, d > 0.0 && d < 1.0 && same && (int)(d * 1000000) == 522764 ? 1 : 0);
            System.Diagnostics.Debug.WriteLine("not shown in Release");
            int score = 300, neg = -42;
            string f1 = score.ToString("0000"), f2 = neg.ToString("000"), f3 = (255).ToString("X4");
            string f4 = (7).ToString("D3"), f5 = (1234567).ToString("N0"), f6 = (5).ToString("#,##0"), f7 = (12).ToString("x");
            Native.mgrt_check(153, f1 == "0300" && f2 == "-042" && f3 == "00FF" && f4 == "007" ? 1 : 0);
            Native.mgrt_check(154, f5 == "1,234,567" && f6 == "5" && f7 == "c" && (0).ToString("#") == "" ? 1 : 0);
            return (a == 1434747710 && same && f1 == "0300" && f5 == "1,234,567") ? 1 : 0;
        }

        // Join points with different stack types (IL2C fix 40): "a || b || Call()" pushes the
        // int32 1 on one path and Call's bool on the other; both reach the same stfld.
        bool flag;
        static int noise;
        static bool Never() { return false; }
        static bool Always() { return true; }
        static int TestStackJoin()
        {
            var p = new Program();
            int key = 68 + noise;                 // a non-zero int in the same stack slot before
            p.flag = key == 1 || key == 2 || Never();
            bool first = p.flag;
            p.flag = key == 1 || key == 2 || Always();
            bool second = p.flag;
            p.flag = key == 68 || Never();
            bool third = p.flag;
            Native.mgrt_check(161, !first && second && third ? 1 : 0);
            return (!first && second && third) ? 1 : 0;
        }

        // A List<T> passed as IEnumerable<T> (Farseer's Vertices(IEnumerable<Vector2>)): the
        // struct enumerator is boxed and enumerated through IEnumerator<T>.
        static int TestEnumerableCopy()
        {
            var source = new Points();
            source.Add(3); source.Add(4); source.Add(5);
            var viaCtor = new List<int>(source);
            var viaAddRange = new Points(source);
            var nested = new NestedPoints { 1, 2 };
            IEnumerable<int> e = source;
            int sum = 0;
            foreach (int v in e) sum += v;
            Native.mgrt_check(171, viaCtor.Count == 3 ? 1 : 0);
            Native.mgrt_check(172, viaAddRange.Count == 3 ? 1 : 0);
            Native.mgrt_check(173, sum == 12 ? 1 : 0);
            Native.mgrt_check(174, nested.Count == 2 && nested.Last() == 2 ? 1 : 0);
            return (viaCtor.Count == 3 && viaAddRange.Count == 3 && sum == 12 && nested.Count == 2) ? 1 : 0;
        }

        // nested class derived from a generic library type
        public class NestedPoints : List<int>
        {
            public int Last() => this[Count - 1];
        }

        // Arrays as IEnumerable<T> / IList<T> (mgrtlink ArrayInterfaces, ArrayAdapter<T>).
        static int SumOf(IEnumerable<int> items)
        {
            int sum = 0;
            foreach (int v in items) sum += v;
            return sum;
        }
        static int CountOf(System.Collections.IEnumerable items)
        {
            int n = 0;
            foreach (object o in items) n++;
            return n;
        }
        static IReadOnlyList<string> Names() { return new[] { "a", "b", "c" }; }
        static int TestArrayInterfaces()
        {
            int[] arr = { 1, 2, 3, 4 };
            int s1 = SumOf(arr);
            var list = new List<int>(arr);
            IList<int> view = arr;
            view[0] = 10;                              // writes through to the array
            ICollection<int> col = arr;
            bool contains = col.Contains(3) && col.Count == 4;
            object[] objs = new string[] { "x", "y" };
            int n = CountOf(objs);
            IEnumerable<object> covariant = new string[] { "p", "q", "r" };
            int c = 0;
            foreach (var o in covariant) c++;
            int[] none = null;
            IEnumerable<int> nothing = none;
            bool readOnlyOk = Names().Count == 3 && Names()[1] == "b";
            Native.mgrt_check(181, s1 == 10 && list.Count == 4 ? 1 : 0);
            Native.mgrt_check(182, arr[0] == 10 && view.IndexOf(4) == 3 && contains ? 1 : 0);
            Native.mgrt_check(183, n == 2 && c == 3 && nothing == null && readOnlyOk ? 1 : 0);
            return (s1 == 10 && arr[0] == 10 && contains && n == 2 && c == 3 && nothing == null && readOnlyOk) ? 1 : 0;
        }

        // System.Linq over lists and arrays (mini BCL Enumerable), as .NET.
        struct Item { public string Name; public int Group; public float Weight; }
        static int TestLinq()
        {
            int[] nums = { 5, 3, 8, 1, 9, 2, 7 };
            var evens = nums.Where(n => n % 2 == 0).ToList();                  // 8, 2
            int sumSq = nums.Select(n => n * n).Sum();                          // 233
            var top3 = nums.OrderByDescending(n => n).Take(3).ToArray();         // 9 8 7
            var items = new List<Item>
            {
                new Item { Name = "b", Group = 1, Weight = 2.5f },
                new Item { Name = "a", Group = 2, Weight = 1.0f },
                new Item { Name = "c", Group = 1, Weight = 0.5f },
                new Item { Name = "d", Group = 2, Weight = 1.0f },
            };
            string order = string.Concat(items.OrderBy(i => i.Weight).ThenBy(i => i.Name).Select(i => i.Name).ToArray());  // "cadb"
            string stable = string.Concat(items.OrderBy(i => i.Group).Select(i => i.Name).ToArray());   // "bcad" (stable)
            var groups = items.GroupBy(i => i.Group).Select(g => g.Key * 10 + g.Count()).ToList();       // 12, 22
            float avg = items.Average(i => i.Weight);                                                    // 1.25
            float max = items.Max(i => i.Weight);
            bool any = nums.Any(n => n > 8), all = nums.All(n => n > 0);
            int first = nums.First(n => n > 6), firstOrDefault = nums.FirstOrDefault(n => n > 100);
            int count = nums.Count(n => n < 5);
            var distinct = new[] { 1, 1, 2, 3, 3 }.Distinct().ToList();
            var skipped = nums.Skip(5).ToList();
            string msg = "";
            try { new List<int>().First(); } catch (InvalidOperationException e) { msg = e.Message; }
            var lazy = nums.Where(n => n > 4);
            nums[0] = 0;                                                   // deferred: sees the change
            int lazyCount = lazy.Count();
            var dict = items.ToDictionary(i => i.Name, i => i.Group);
            var range = Enumerable.Range(3, 4).Reverse().ToArray();       // 6 5 4 3
            Native.mgrt_check(191, evens.Count == 2 && evens[0] == 8 && sumSq == 233 && top3[0] == 9 && top3[2] == 7 ? 1 : 0);
            Native.mgrt_check(192, order == "cadb" && stable == "bcad" && groups.Count == 2 && groups[0] == 12 && groups[1] == 22 ? 1 : 0);
            Native.mgrt_check(193, avg == 1.25f && max == 2.5f && any && all && first == 8 && firstOrDefault == 0 && count == 3 ? 1 : 0);
            Native.mgrt_check(194, distinct.Count == 3 && skipped.Count == 2 && msg == "Sequence contains no elements" ? 1 : 0);
            Native.mgrt_check(195, lazyCount == 3 && dict["d"] == 2 && range[0] == 6 && range[3] == 3 && range.Length == 4 ? 1 : 0);
            return (evens.Count == 2 && order == "cadb" && stable == "bcad" && avg == 1.25f && lazyCount == 3 && range[0] == 6) ? 1 : 0;
        }

        // System.Text.RegularExpressions (mini BCL backtracking matcher), as .NET.
        static int TestRegex()
        {
            string m1 = System.Text.RegularExpressions.Regex.Match("[Block, 12, 34]", @"\[([^]]*)\]").Groups[1].Value;  // 2D Platformer
            var m2 = System.Text.RegularExpressions.Regex.Match("x=10 y=-20", @"(?<key>\w+)=(?<val>-?\d+)");
            string k2 = m2.Groups["key"].Value + m2.Groups["val"].Value + m2.NextMatch().Groups[2].Value;               // x10-20
            int count = System.Text.RegularExpressions.Regex.Matches("a1b22c333", @"\d+").Count;                        // 3
            string rep = System.Text.RegularExpressions.Regex.Replace("John Smith", @"(\w+) (\w+)", "$2, $1");           // Smith, John
            string[] parts = System.Text.RegularExpressions.Regex.Split("a, b;c", @"[,;]\s*");                         // a b c
            bool ic = System.Text.RegularExpressions.Regex.IsMatch("HELLO", "^hel+o$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            bool lazy = System.Text.RegularExpressions.Regex.Match("<a><b>", "<.+?>").Value == "<a>";
            bool alt = System.Text.RegularExpressions.Regex.Match("catdog", "dog|cat").Value == "cat";
            bool back = System.Text.RegularExpressions.Regex.IsMatch("abab", @"^(ab)\1$") && !System.Text.RegularExpressions.Regex.IsMatch("abac", @"^(ab)\1$");
            bool word = System.Text.RegularExpressions.Regex.Matches("one two  three", @"\b\w").Count == 3;
            bool look = System.Text.RegularExpressions.Regex.Match("price: 30EUR 40USD", @"\d+(?=USD)").Value == "40";
            bool braces = System.Text.RegularExpressions.Regex.IsMatch("aaa", "^a{2,3}$") && !System.Text.RegularExpressions.Regex.IsMatch("aaaa", "^a{2,3}$");
            Native.mgrt_check(201, m1 == "Block, 12, 34" && k2 == "x10-20" && count == 3 ? 1 : 0);
            Native.mgrt_check(202, rep == "Smith, John" && parts.Length == 3 && parts[2] == "c" && ic && lazy ? 1 : 0);
            char sep = ';';
            string joined = "a" + sep + "b" + '!';                    // string + char: spans in .NET 8 IL
            Native.mgrt_check(203, alt && back && word && look && braces && joined == "a;b!" ? 1 : 0);
            return (m1 == "Block, 12, 34" && k2 == "x10-20" && rep == "Smith, John" && alt && back && look && braces) ? 1 : 0;
        }

        // float/double ToString(format) and string.Format alignment/format items, as .NET 8.
        static int TestFloatFormat()
        {
            float[] fs = { 0f, 1f, -1.5f, 0.1f, 1f / 3f, 123456.7f, 1e7f, 1e8f, 1.5e-5f, 1e-4f, float.MaxValue, float.NaN, float.PositiveInfinity, -0f, 2.5f, 1234567.9f };
            string[] formats = { null, "0.00", "F2", "N1", "#.##", "E3", "G3", "P0" };
            var sb = new System.Text.StringBuilder();
            foreach (float f in fs)
            {
                for (int i = 0; i < formats.Length; i++)
                {
                    if (i > 0) sb.Append('|');
                    sb.Append(formats[i] == null ? f.ToString() : f.ToString(formats[i]));
                }
                sb.Append('\n');
            }
            string floats = sb.ToString();
            string expectFloats =
                "0|0.00|0.00|0.0||0.000E+000|0|0 %\n" +
                "1|1.00|1.00|1.0|1|1.000E+000|1|100 %\n" +
                "-1.5|-1.50|-1.50|-1.5|-1.5|-1.500E+000|-1.5|-150 %\n" +
                "0.1|0.10|0.10|0.1|.1|1.000E-001|0.1|10 %\n" +
                "0.33333334|0.33|0.33|0.3|.33|3.333E-001|0.333|33 %\n" +
                "123456.7|123456.70|123456.70|123,456.7|123456.7|1.235E+005|1.23E+05|12,345,670 %\n" +
                "10000000|10000000.00|10000000.00|10,000,000.0|10000000|1.000E+007|1E+07|1,000,000,000 %\n" +
                "100000000|100000000.00|100000000.00|100,000,000.0|100000000|1.000E+008|1E+08|10,000,000,000 %\n" +
                "1.5E-05|0.00|0.00|0.0||1.500E-005|1.5E-05|0 %\n" +
                "0.0001|0.00|0.00|0.0||1.000E-004|0.0001|0 %\n" +
                "3.4028235E+38|340282300000000000000000000000000000000.00|340282346638528859811704183484516925440.00|340,282,346,638,528,859,811,704,183,484,516,925,440.0|340282300000000000000000000000000000000|3.403E+038|3.4E+38|34,028,234,663,852,885,981,170,418,348,451,692,544,000 %\n" +
                "NaN|NaN|NaN|NaN|NaN|NaN|NaN|NaN\n" +
                "Infinity|Infinity|Infinity|Infinity|Infinity|Infinity|Infinity|Infinity\n" +
                "-0|-0.00|-0.00|-0.0||-0.000E+000|-0|-0 %\n" +
                "2.5|2.50|2.50|2.5|2.5|2.500E+000|2.5|250 %\n" +
                "1234567.9|1234568.00|1234567.88|1,234,567.9|1234568|1.235E+006|1.23E+06|123,456,788 %\n";
            double[] ds = { 0.1, 1.0 / 3.0, 1e15, 1e16, 123456789012345.6, 1e-5, 2.5e-7, 12, 1e17, 1.5e20, 0.00012345, 1.0000000000000002, double.Epsilon, double.MaxValue };
            sb.Clear();
            foreach (double d in ds) sb.Append(d.ToString()).Append('|').Append(d.ToString("0.###")).Append('|').Append(d.ToString("F0")).Append('\n');
            string doubles = sb.ToString();
            string expectDoubles =
                "0.1|0.1|0\n0.3333333333333333|0.333|0\n1000000000000000|1000000000000000|1000000000000000\n" +
                "10000000000000000|10000000000000000|10000000000000000\n123456789012345.6|123456789012346|123456789012346\n" +
                "1E-05|0|0\n2.5E-07|0|0\n12|12|12\n1E+17|100000000000000000|100000000000000000\n" +
                "1.5E+20|150000000000000000000|150000000000000000000\n0.00012345|0|0\n1.0000000000000002|1|1\n" +
                "5E-324|0|0\n1.7976931348623157E+308|179769313486232000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000|179769313486231570814527423731704356798070567525844996598917476803157260780028538760589558632766878171540458953514382464234321326889464182768467546703537516986049910576551282076245490090389328944075868508455133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368\n";
            string misc = 2.5.ToString("F0") + 3.5.ToString("F0") + 0.125.ToString("F2") + 0.135.ToString("F2") + (-0.004f).ToString("F2") +
                1234.5678.ToString("N2") + 0.5.ToString("0") + 1.5.ToString("0") + 2.5.ToString("0") + 1.5f.ToString("R") + 1e9f.ToString() + 123456789f.ToString();
            string fmt = string.Format("[{0,5}][{1,-4}][{2:0.0}][{3:X2}][{0:D3}][{4}][{5,6:F1}]", 7, "ab", 2.25f, 255, 1.5, -0.25);
            bool okFloats = floats == expectFloats, okDoubles = doubles == expectDoubles;
            bool okMisc = misc == "240.120.14-0.001,234.571231.51E+09123456790";
            bool okFmt = fmt == "[    7][ab  ][2.3][FF][007][1.5][  -0.2]";
            Native.mgrt_check(211, okFloats ? 1 : 0);
            Native.mgrt_check(212, okDoubles ? 1 : 0);
            Native.mgrt_check(213, okMisc ? 1 : 0);
            Native.mgrt_check(214, okFmt ? 1 : 0);
            return okFloats && okDoubles && okMisc && okFmt ? 1 : 0;
        }

        public static int Main()
        {
            int fails = 0;
            int r;
            r = TestGenerics();          Native.mgrt_check(1, r);  fails += 1 - r;
            r = TestInterfaces();        Native.mgrt_check(2, r);  fails += 1 - r;
            r = TestDelegates();         Native.mgrt_check(3, r);  fails += 1 - r;
            r = TestStaticCtor();        Native.mgrt_check(4, r);  fails += 1 - r;
            r = TestEnumsAndSwitch();    Native.mgrt_check(5, r);  fails += 1 - r;
            r = TestExceptions();        Native.mgrt_check(6, r);  fails += 1 - r;
            r = TestForeachAndStrings(); Native.mgrt_check(7, r);  fails += 1 - r;
            r = TestBoxingAndObject();   Native.mgrt_check(8, r);  fails += 1 - r;
            r = TestDouble();            Native.mgrt_check(9, r);  fails += 1 - r;
            r = TestInstanceDelegate();  Native.mgrt_check(10, r); fails += 1 - r;
            r = TestList();              Native.mgrt_check(11, r); fails += 1 - r;
            r = TestDictionary();        Native.mgrt_check(12, r); fails += 1 - r;
            r = TestFuncAction();        Native.mgrt_check(13, r); fails += 1 - r;
            r = TestBclExceptions();     Native.mgrt_check(14, r); fails += 1 - r;
            r = TestRandomAndFormat();   Native.mgrt_check(15, r); fails += 1 - r;
            r = TestStackJoin();         Native.mgrt_check(16, r); fails += 1 - r;
            r = TestEnumerableCopy();    Native.mgrt_check(17, r); fails += 1 - r;
            r = TestArrayInterfaces();   Native.mgrt_check(18, r); fails += 1 - r;
            r = TestLinq();              Native.mgrt_check(19, r); fails += 1 - r;
            r = TestRegex();             Native.mgrt_check(20, r); fails += 1 - r;
            r = TestFloatFormat();       Native.mgrt_check(21, r); fails += 1 - r;
            return fails;
        }
    }
}
