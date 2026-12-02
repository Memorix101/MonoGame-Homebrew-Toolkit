// System.Linq.Enumerable for the MonoGame Homebrew Toolkit: the LINQ to Objects operators games use,
// with .NET 8's observable behaviour:
// - Where, Select, SelectMany, Take, Skip, TakeWhile, SkipWhile, Concat, Distinct, Union,
//   Intersect, Except, Reverse, OfType, Cast, Zip, DefaultIfEmpty, OrderBy/ThenBy, GroupBy are
//   deferred (evaluated when enumerated); OrderBy is a stable sort, as in .NET. Where, Select,
//   Take, Skip and Concat stream one element at a time; the others build their result when the
//   enumeration starts (the same elements in the same order; lambdas with side effects run
//   earlier than in .NET).
// - Sum/Average over float accumulate in double and round at the end, Min/Max follow .NET's
//   NaN rules (Min: NaN wins; Max: NaN loses), empty sequences throw InvalidOperationException
//   ("Sequence contains no elements") where .NET does, Sum returns 0.
// - Count/ElementAt/Last use ICollection<T>/IList<T> when the source is one.
// Not yet: Lookup/ToLookup, Join/GroupJoin, Aggregate with result selector, the long/decimal/
// nullable overloads, Chunk, MinBy/MaxBy, query continuations over IQueryable.

using System.Collections;
using System.Collections.Generic;

namespace System.Linq
{
    // .NET's IOrderedEnumerable<T> also has CreateOrderedEnumerable<TKey>, a generic virtual
    // method, which the translator cannot dispatch; ThenBy works on the runtime's own class.
    public interface IOrderedEnumerable<TElement> : IEnumerable<TElement>
    {
    }

    public interface IGrouping<out TKey, out TElement> : IEnumerable<TElement>
    {
        TKey Key { get; }
    }

    public static class Enumerable
    {
        private static void NoElements() { throw new InvalidOperationException("Sequence contains no elements"); }
        private static void NoMatch() { throw new InvalidOperationException("Sequence contains no matching element"); }
        private static void Check(object source) { if (source == null) throw new ArgumentNullException("source"); }

        // --- generation ----------------------------------------------------------------

        public static IEnumerable<TResult> Empty<TResult>() { return new List<TResult>(); }

        public static IEnumerable<int> Range(int start, int count)
        {
            if (count < 0 || (long)start + count - 1 > int.MaxValue) throw new ArgumentOutOfRangeException("count");
            return RangeIterator(start, count);
        }

        private static IEnumerable<int> RangeIterator(int start, int count)
        {
            return new Deferred<int>(() => { var l = new List<int>(count); for (int i = 0; i < count; i++) l.Add(start + i); return l; });
        }

        public static IEnumerable<TResult> Repeat<TResult>(TResult element, int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            return RepeatIterator(element, count);
        }

        private static IEnumerable<TResult> RepeatIterator<TResult>(TResult element, int count)
        {
            return new Deferred<TResult>(() => { var l = new List<TResult>(count); for (int i = 0; i < count; i++) l.Add(element); return l; });
        }

        public static IEnumerable<TSource> AsEnumerable<TSource>(this IEnumerable<TSource> source) { return source; }

        // --- filtering and projection ----------------------------------------------------

        public static IEnumerable<TSource> Where<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            return WhereIterator(source, predicate);
        }

        private static IEnumerable<TSource> WhereIterator<TSource>(IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            return new WhereIter<TSource>(source, predicate);
        }

        public static IEnumerable<TSource> Where<TSource>(this IEnumerable<TSource> source, Func<TSource, int, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            return WhereIndexIterator(source, predicate);
        }

        private static IEnumerable<TSource> WhereIndexIterator<TSource>(IEnumerable<TSource> source, Func<TSource, int, bool> predicate)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                int index = -1;
                foreach (TSource item in source) { index++; if (predicate(item, index)) l.Add(item); }
                return l;
            });
        }

        public static IEnumerable<TResult> Select<TSource, TResult>(this IEnumerable<TSource> source, Func<TSource, TResult> selector)
        {
            Check(source);
            if (selector == null) throw new ArgumentNullException("selector");
            return SelectIterator(source, selector);
        }

        private static IEnumerable<TResult> SelectIterator<TSource, TResult>(IEnumerable<TSource> source, Func<TSource, TResult> selector)
        {
            return new SelectIter<TSource, TResult>(source, selector);
        }

        public static IEnumerable<TResult> Select<TSource, TResult>(this IEnumerable<TSource> source, Func<TSource, int, TResult> selector)
        {
            Check(source);
            if (selector == null) throw new ArgumentNullException("selector");
            return SelectIndexIterator(source, selector);
        }

        private static IEnumerable<TResult> SelectIndexIterator<TSource, TResult>(IEnumerable<TSource> source, Func<TSource, int, TResult> selector)
        {
            return new Deferred<TResult>(() =>
            {
                var l = new List<TResult>();
                int index = -1;
                foreach (TSource item in source) { index++; l.Add(selector(item, index)); }
                return l;
            });
        }

        public static IEnumerable<TResult> SelectMany<TSource, TResult>(this IEnumerable<TSource> source, Func<TSource, IEnumerable<TResult>> selector)
        {
            Check(source);
            if (selector == null) throw new ArgumentNullException("selector");
            return SelectManyIterator(source, selector);
        }

        private static IEnumerable<TResult> SelectManyIterator<TSource, TResult>(IEnumerable<TSource> source, Func<TSource, IEnumerable<TResult>> selector)
        {
            return new Deferred<TResult>(() =>
            {
                var l = new List<TResult>();
                foreach (TSource item in source) foreach (TResult sub in selector(item)) l.Add(sub);
                return l;
            });
        }

        public static IEnumerable<TResult> OfType<TResult>(this IEnumerable source)
        {
            Check(source);
            return OfTypeIterator<TResult>(source);
        }

        private static IEnumerable<TResult> OfTypeIterator<TResult>(IEnumerable source)
        {
            return new Deferred<TResult>(() =>
            {
                var l = new List<TResult>();
                foreach (object item in source) if (item is TResult result) l.Add(result);
                return l;
            });
        }

        public static IEnumerable<TResult> Cast<TResult>(this IEnumerable source)
        {
            Check(source);
            if (source is IEnumerable<TResult> typed) return typed;
            return CastIterator<TResult>(source);
        }

        private static IEnumerable<TResult> CastIterator<TResult>(IEnumerable source)
        {
            return new Deferred<TResult>(() =>
            {
                var l = new List<TResult>();
                foreach (object item in source) l.Add((TResult)item);
                return l;
            });
        }

        // --- partitioning ---------------------------------------------------------------

        public static IEnumerable<TSource> Take<TSource>(this IEnumerable<TSource> source, int count)
        {
            Check(source);
            return TakeIterator(source, count);
        }

        private static IEnumerable<TSource> TakeIterator<TSource>(IEnumerable<TSource> source, int count)
        {
            return new TakeIter<TSource>(source, count);
        }

        public static IEnumerable<TSource> Skip<TSource>(this IEnumerable<TSource> source, int count)
        {
            Check(source);
            return SkipIterator(source, count);
        }

        private static IEnumerable<TSource> SkipIterator<TSource>(IEnumerable<TSource> source, int count)
        {
            return new SkipIter<TSource>(source, count);
        }

        public static IEnumerable<TSource> TakeWhile<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            return TakeWhileIterator(source, predicate);
        }

        private static IEnumerable<TSource> TakeWhileIterator<TSource>(IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                foreach (TSource item in source) { if (!predicate(item)) break; l.Add(item); }
                return l;
            });
        }

        public static IEnumerable<TSource> SkipWhile<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            return SkipWhileIterator(source, predicate);
        }

        private static IEnumerable<TSource> SkipWhileIterator<TSource>(IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                bool yielding = false;
                foreach (TSource item in source)
                {
                    if (!yielding && !predicate(item)) yielding = true;
                    if (yielding) l.Add(item);
                }
                return l;
            });
        }

        // --- set operations, concatenation, ordering ------------------------------------

        public static IEnumerable<TSource> Concat<TSource>(this IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            return ConcatIterator(first, second);
        }

        private static IEnumerable<TSource> ConcatIterator<TSource>(IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            return new ConcatIter<TSource>(first, second);
        }

        public static IEnumerable<TSource> Distinct<TSource>(this IEnumerable<TSource> source)
        {
            return Distinct(source, null);
        }

        public static IEnumerable<TSource> Distinct<TSource>(this IEnumerable<TSource> source, IEqualityComparer<TSource> comparer)
        {
            Check(source);
            return DistinctIterator(source, comparer);
        }

        private static IEnumerable<TSource> DistinctIterator<TSource>(IEnumerable<TSource> source, IEqualityComparer<TSource> comparer)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                var seen = new HashSet<TSource>(comparer);
                foreach (TSource item in source) if (seen.Add(item)) l.Add(item);
                return l;
            });
        }

        public static IEnumerable<TSource> Union<TSource>(this IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            return DistinctIterator(ConcatIterator(first, second), null);
        }

        public static IEnumerable<TSource> Intersect<TSource>(this IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            return IntersectIterator(first, second);
        }

        private static IEnumerable<TSource> IntersectIterator<TSource>(IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                var set = new HashSet<TSource>(second);
                foreach (TSource item in first) if (set.Remove(item)) l.Add(item);
                return l;
            });
        }

        public static IEnumerable<TSource> Except<TSource>(this IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            return ExceptIterator(first, second);
        }

        private static IEnumerable<TSource> ExceptIterator<TSource>(IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>();
                var set = new HashSet<TSource>(second);
                foreach (TSource item in first) if (set.Add(item)) l.Add(item);
                return l;
            });
        }

        public static IEnumerable<TSource> Reverse<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            return ReverseIterator(source);
        }

        private static IEnumerable<TSource> ReverseIterator<TSource>(IEnumerable<TSource> source)
        {
            return new Deferred<TSource>(() => { var l = new List<TSource>(source); l.Reverse(); return l; });
        }

        public static IEnumerable<TResult> Zip<TFirst, TSecond, TResult>(this IEnumerable<TFirst> first, IEnumerable<TSecond> second, Func<TFirst, TSecond, TResult> resultSelector)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            if (resultSelector == null) throw new ArgumentNullException("resultSelector");
            return ZipIterator(first, second, resultSelector);
        }

        private static IEnumerable<TResult> ZipIterator<TFirst, TSecond, TResult>(IEnumerable<TFirst> first, IEnumerable<TSecond> second, Func<TFirst, TSecond, TResult> resultSelector)
        {
            return new Deferred<TResult>(() =>
            {
                var l = new List<TResult>();
                using (IEnumerator<TFirst> e1 = first.GetEnumerator())
                using (IEnumerator<TSecond> e2 = second.GetEnumerator())
                {
                    while (e1.MoveNext() && e2.MoveNext()) l.Add(resultSelector(e1.Current, e2.Current));
                }
                return l;
            });
        }

        public static IEnumerable<TSource> DefaultIfEmpty<TSource>(this IEnumerable<TSource> source)
        {
            return DefaultIfEmpty(source, default(TSource));
        }

        public static IEnumerable<TSource> DefaultIfEmpty<TSource>(this IEnumerable<TSource> source, TSource defaultValue)
        {
            Check(source);
            return DefaultIfEmptyIterator(source, defaultValue);
        }

        private static IEnumerable<TSource> DefaultIfEmptyIterator<TSource>(IEnumerable<TSource> source, TSource defaultValue)
        {
            return new Deferred<TSource>(() =>
            {
                var l = new List<TSource>(source);
                if (l.Count == 0) l.Add(defaultValue);
                return l;
            });
        }

        public static IOrderedEnumerable<TSource> OrderBy<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            return OrderBy(source, keySelector, null);
        }

        public static IOrderedEnumerable<TSource> OrderBy<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, IComparer<TKey> comparer)
        {
            Check(source);
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            return new OrderedEnumerable<TSource>(source, new KeySort<TSource, TKey>(keySelector, comparer, false, null));
        }

        public static IOrderedEnumerable<TSource> OrderByDescending<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            return OrderByDescending(source, keySelector, null);
        }

        public static IOrderedEnumerable<TSource> OrderByDescending<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, IComparer<TKey> comparer)
        {
            Check(source);
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            return new OrderedEnumerable<TSource>(source, new KeySort<TSource, TKey>(keySelector, comparer, true, null));
        }

        public static IOrderedEnumerable<TSource> ThenBy<TSource, TKey>(this IOrderedEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            if (source == null) throw new ArgumentNullException("source");
            return ((OrderedEnumerable<TSource>)source).ThenBy(keySelector, null, false);
        }

        public static IOrderedEnumerable<TSource> ThenByDescending<TSource, TKey>(this IOrderedEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            if (source == null) throw new ArgumentNullException("source");
            return ((OrderedEnumerable<TSource>)source).ThenBy(keySelector, null, true);
        }

        public static IEnumerable<IGrouping<TKey, TSource>> GroupBy<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            Check(source);
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            return GroupByIterator(source, keySelector);
        }

        // Groups in the order their keys first appear, elements in source order (as .NET).
        private static IEnumerable<IGrouping<TKey, TSource>> GroupByIterator<TSource, TKey>(IEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            return new Deferred<IGrouping<TKey, TSource>>(() =>
            {
                var groups = new List<IGrouping<TKey, TSource>>();
                var byKey = new Dictionary<TKey, Grouping<TKey, TSource>>();
                Grouping<TKey, TSource> nullGroup = null;
                foreach (TSource item in source)
                {
                    TKey key = keySelector(item);
                    Grouping<TKey, TSource> g;
                    if (key == null)
                    {
                        if (nullGroup == null) { nullGroup = new Grouping<TKey, TSource>(key); groups.Add(nullGroup); }
                        g = nullGroup;
                    }
                    else if (!byKey.TryGetValue(key, out g))
                    {
                        g = new Grouping<TKey, TSource>(key);
                        byKey.Add(key, g);
                        groups.Add(g);
                    }
                    g.Items.Add(item);
                }
                return groups;
            });
        }

        // --- materialization --------------------------------------------------------------

        public static List<TSource> ToList<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            return new List<TSource>(source);
        }

        public static TSource[] ToArray<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            return new List<TSource>(source).ToArray();
        }

        public static Dictionary<TKey, TSource> ToDictionary<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector)
        {
            Check(source);
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            var d = new Dictionary<TKey, TSource>();
            foreach (TSource item in source) d.Add(keySelector(item), item);
            return d;
        }

        public static Dictionary<TKey, TElement> ToDictionary<TSource, TKey, TElement>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector)
        {
            Check(source);
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            if (elementSelector == null) throw new ArgumentNullException("elementSelector");
            var d = new Dictionary<TKey, TElement>();
            foreach (TSource item in source) d.Add(keySelector(item), elementSelector(item));
            return d;
        }

        public static HashSet<TSource> ToHashSet<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            return new HashSet<TSource>(source);
        }

        // --- element operators ------------------------------------------------------------

        public static TSource First<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            foreach (TSource item in source) return item;
            NoElements();
            return default(TSource);
        }

        public static TSource First<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            foreach (TSource item in source) if (predicate(item)) return item;
            NoMatch();
            return default(TSource);
        }

        public static TSource FirstOrDefault<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            foreach (TSource item in source) return item;
            return default(TSource);
        }

        public static TSource FirstOrDefault<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            foreach (TSource item in source) if (predicate(item)) return item;
            return default(TSource);
        }

        public static TSource Last<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            if (source is IList<TSource> list)
            {
                if (list.Count == 0) NoElements();
                return list[list.Count - 1];
            }
            bool found = false;
            TSource last = default(TSource);
            foreach (TSource item in source) { last = item; found = true; }
            if (!found) NoElements();
            return last;
        }

        public static TSource Last<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            bool found = false;
            TSource last = default(TSource);
            foreach (TSource item in source) if (predicate(item)) { last = item; found = true; }
            if (!found) NoMatch();
            return last;
        }

        public static TSource LastOrDefault<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            TSource last = default(TSource);
            foreach (TSource item in source) last = item;
            return last;
        }

        public static TSource LastOrDefault<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            TSource last = default(TSource);
            foreach (TSource item in source) if (predicate(item)) last = item;
            return last;
        }

        public static TSource Single<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            bool found = false;
            TSource result = default(TSource);
            foreach (TSource item in source)
            {
                if (found) throw new InvalidOperationException("Sequence contains more than one element");
                result = item;
                found = true;
            }
            if (!found) NoElements();
            return result;
        }

        public static TSource Single<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            bool found = false;
            TSource result = default(TSource);
            foreach (TSource item in source)
            {
                if (!predicate(item)) continue;
                if (found) throw new InvalidOperationException("Sequence contains more than one matching element");
                result = item;
                found = true;
            }
            if (!found) NoMatch();
            return result;
        }

        public static TSource SingleOrDefault<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            bool found = false;
            TSource result = default(TSource);
            foreach (TSource item in source)
            {
                if (found) throw new InvalidOperationException("Sequence contains more than one element");
                result = item;
                found = true;
            }
            return result;
        }

        public static TSource SingleOrDefault<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            bool found = false;
            TSource result = default(TSource);
            foreach (TSource item in source)
            {
                if (!predicate(item)) continue;
                if (found) throw new InvalidOperationException("Sequence contains more than one matching element");
                result = item;
                found = true;
            }
            return result;
        }

        public static TSource ElementAt<TSource>(this IEnumerable<TSource> source, int index)
        {
            Check(source);
            if (source is IList<TSource> list) return list[index];
            if (index >= 0)
                foreach (TSource item in source)
                    if (index-- == 0) return item;
            throw new ArgumentOutOfRangeException("index");
        }

        public static TSource ElementAtOrDefault<TSource>(this IEnumerable<TSource> source, int index)
        {
            Check(source);
            if (index < 0) return default(TSource);
            if (source is IList<TSource> list) return index < list.Count ? list[index] : default(TSource);
            foreach (TSource item in source)
                if (index-- == 0) return item;
            return default(TSource);
        }

        // --- quantifiers and aggregates -----------------------------------------------------

        public static bool Any<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            if (source is ICollection<TSource> c) return c.Count != 0;
            using (IEnumerator<TSource> e = source.GetEnumerator()) return e.MoveNext();
        }

        public static bool Any<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            foreach (TSource item in source) if (predicate(item)) return true;
            return false;
        }

        public static bool All<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            foreach (TSource item in source) if (!predicate(item)) return false;
            return true;
        }

        public static int Count<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            if (source is ICollection<TSource> c) return c.Count;
            int count = 0;
            using (IEnumerator<TSource> e = source.GetEnumerator())
                while (e.MoveNext()) count++;
            return count;
        }

        public static int Count<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
        {
            Check(source);
            if (predicate == null) throw new ArgumentNullException("predicate");
            int count = 0;
            foreach (TSource item in source) if (predicate(item)) count++;
            return count;
        }

        public static bool Contains<TSource>(this IEnumerable<TSource> source, TSource value)
        {
            Check(source);
            if (source is ICollection<TSource> c) return c.Contains(value);
            var comparer = EqualityComparer<TSource>.Default;
            foreach (TSource item in source) if (comparer.Equals(item, value)) return true;
            return false;
        }

        public static bool SequenceEqual<TSource>(this IEnumerable<TSource> first, IEnumerable<TSource> second)
        {
            if (first == null) throw new ArgumentNullException("first");
            if (second == null) throw new ArgumentNullException("second");
            var comparer = EqualityComparer<TSource>.Default;
            using (IEnumerator<TSource> e1 = first.GetEnumerator())
            using (IEnumerator<TSource> e2 = second.GetEnumerator())
            {
                while (e1.MoveNext())
                    if (!(e2.MoveNext() && comparer.Equals(e1.Current, e2.Current))) return false;
                return !e2.MoveNext();
            }
        }

        public static TSource Aggregate<TSource>(this IEnumerable<TSource> source, Func<TSource, TSource, TSource> func)
        {
            Check(source);
            if (func == null) throw new ArgumentNullException("func");
            using (IEnumerator<TSource> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                TSource result = e.Current;
                while (e.MoveNext()) result = func(result, e.Current);
                return result;
            }
        }

        public static TAccumulate Aggregate<TSource, TAccumulate>(this IEnumerable<TSource> source, TAccumulate seed, Func<TAccumulate, TSource, TAccumulate> func)
        {
            Check(source);
            if (func == null) throw new ArgumentNullException("func");
            TAccumulate result = seed;
            foreach (TSource item in source) result = func(result, item);
            return result;
        }

        public static int Sum(this IEnumerable<int> source)
        {
            Check(source);
            int sum = 0;
            foreach (int v in source) sum = checked(sum + v);
            return sum;
        }

        public static long Sum(this IEnumerable<long> source)
        {
            Check(source);
            long sum = 0;
            foreach (long v in source) sum = checked(sum + v);
            return sum;
        }

        public static float Sum(this IEnumerable<float> source)
        {
            Check(source);
            double sum = 0;
            foreach (float v in source) sum += v;
            return (float)sum;
        }

        public static double Sum(this IEnumerable<double> source)
        {
            Check(source);
            double sum = 0;
            foreach (double v in source) sum += v;
            return sum;
        }

        public static int Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, int> selector) { return Sum(Select(source, selector)); }
        public static long Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, long> selector) { return Sum(Select(source, selector)); }
        public static float Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, float> selector) { return Sum(Select(source, selector)); }
        public static double Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, double> selector) { return Sum(Select(source, selector)); }

        public static double Average(this IEnumerable<int> source)
        {
            Check(source);
            long sum = 0;
            long count = 0;
            foreach (int v in source) { sum += v; count++; }
            if (count == 0) NoElements();
            return (double)sum / count;
        }

        public static float Average(this IEnumerable<float> source)
        {
            Check(source);
            double sum = 0;
            long count = 0;
            foreach (float v in source) { sum += v; count++; }
            if (count == 0) NoElements();
            return (float)(sum / count);
        }

        public static double Average(this IEnumerable<double> source)
        {
            Check(source);
            double sum = 0;
            long count = 0;
            foreach (double v in source) { sum += v; count++; }
            if (count == 0) NoElements();
            return sum / count;
        }

        public static double Average<TSource>(this IEnumerable<TSource> source, Func<TSource, int> selector) { return Average(Select(source, selector)); }
        public static float Average<TSource>(this IEnumerable<TSource> source, Func<TSource, float> selector) { return Average(Select(source, selector)); }
        public static double Average<TSource>(this IEnumerable<TSource> source, Func<TSource, double> selector) { return Average(Select(source, selector)); }

        public static int Min(this IEnumerable<int> source)
        {
            Check(source);
            using (IEnumerator<int> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                int value = e.Current;
                while (e.MoveNext()) if (e.Current < value) value = e.Current;
                return value;
            }
        }

        public static int Max(this IEnumerable<int> source)
        {
            Check(source);
            using (IEnumerator<int> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                int value = e.Current;
                while (e.MoveNext()) if (e.Current > value) value = e.Current;
                return value;
            }
        }

        // .NET: Min returns NaN as soon as it sees one.
        public static float Min(this IEnumerable<float> source)
        {
            Check(source);
            using (IEnumerator<float> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                float value = e.Current;
                if (float.IsNaN(value)) return value;
                while (e.MoveNext())
                {
                    float x = e.Current;
                    if (x < value) value = x;
                    else if (float.IsNaN(x)) return x;
                }
                return value;
            }
        }

        // .NET: NaN is smaller than every number for Max.
        public static float Max(this IEnumerable<float> source)
        {
            Check(source);
            using (IEnumerator<float> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                float value = e.Current;
                while (float.IsNaN(value))
                {
                    if (!e.MoveNext()) return value;
                    value = e.Current;
                }
                while (e.MoveNext())
                {
                    float x = e.Current;
                    if (x > value) value = x;
                }
                return value;
            }
        }

        public static double Min(this IEnumerable<double> source)
        {
            Check(source);
            using (IEnumerator<double> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                double value = e.Current;
                if (double.IsNaN(value)) return value;
                while (e.MoveNext())
                {
                    double x = e.Current;
                    if (x < value) value = x;
                    else if (double.IsNaN(x)) return x;
                }
                return value;
            }
        }

        public static double Max(this IEnumerable<double> source)
        {
            Check(source);
            using (IEnumerator<double> e = source.GetEnumerator())
            {
                if (!e.MoveNext()) NoElements();
                double value = e.Current;
                while (double.IsNaN(value))
                {
                    if (!e.MoveNext()) return value;
                    value = e.Current;
                }
                while (e.MoveNext())
                {
                    double x = e.Current;
                    if (x > value) value = x;
                }
                return value;
            }
        }

        public static int Min<TSource>(this IEnumerable<TSource> source, Func<TSource, int> selector) { return Min(Select(source, selector)); }
        public static int Max<TSource>(this IEnumerable<TSource> source, Func<TSource, int> selector) { return Max(Select(source, selector)); }
        public static float Min<TSource>(this IEnumerable<TSource> source, Func<TSource, float> selector) { return Min(Select(source, selector)); }
        public static float Max<TSource>(this IEnumerable<TSource> source, Func<TSource, float> selector) { return Max(Select(source, selector)); }
        public static double Min<TSource>(this IEnumerable<TSource> source, Func<TSource, double> selector) { return Min(Select(source, selector)); }
        public static double Max<TSource>(this IEnumerable<TSource> source, Func<TSource, double> selector) { return Max(Select(source, selector)); }

        // Generic Min/Max with Comparer<T>.Default; null elements are skipped (as .NET for
        // reference types), an empty sequence of a value type throws.
        public static TSource Min<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            var comparer = Comparer<TSource>.Default;
            bool found = false;
            TSource value = default(TSource);
            foreach (TSource x in source)
            {
                if (x == null) continue;
                if (!found || comparer.Compare(x, value) < 0) value = x;
                found = true;
            }
            if (!found && default(TSource) != null) NoElements();
            return value;
        }

        public static TSource Max<TSource>(this IEnumerable<TSource> source)
        {
            Check(source);
            var comparer = Comparer<TSource>.Default;
            bool found = false;
            TSource value = default(TSource);
            foreach (TSource x in source)
            {
                if (x == null) continue;
                if (!found || comparer.Compare(x, value) > 0) value = x;
                found = true;
            }
            if (!found && default(TSource) != null) NoElements();
            return value;
        }
    }

    // --- ordering ---------------------------------------------------------------------------

    // One level of an OrderBy/ThenBy chain: compares two elements by their keys; ties go to the
    // next level, ties of the last level keep the source order (stable sort).
    internal abstract class SortLevel<TElement>
    {
        public abstract void ComputeKeys(TElement[] elements, int count);
        public abstract int Compare(int index1, int index2);
    }

    internal sealed class KeySort<TElement, TKey> : SortLevel<TElement>
    {
        private readonly Func<TElement, TKey> _keySelector;
        private readonly IComparer<TKey> _comparer;
        private readonly bool _descending;
        private TKey[] _keys;

        public KeySort(Func<TElement, TKey> keySelector, IComparer<TKey> comparer, bool descending, object unused)
        {
            _keySelector = keySelector;
            _comparer = comparer ?? Comparer<TKey>.Default;
            _descending = descending;
        }

        public override void ComputeKeys(TElement[] elements, int count)
        {
            _keys = new TKey[count];
            for (int i = 0; i < count; i++) _keys[i] = _keySelector(elements[i]);
        }

        public override int Compare(int index1, int index2)
        {
            int c = _comparer.Compare(_keys[index1], _keys[index2]);
            if (c == 0) return 0;
            return _descending != (c > 0) ? 1 : -1;
        }
    }

    internal sealed class OrderedEnumerable<TElement> : IOrderedEnumerable<TElement>
    {
        private readonly IEnumerable<TElement> _source;
        private readonly List<SortLevel<TElement>> _levels;

        public OrderedEnumerable(IEnumerable<TElement> source, SortLevel<TElement> first)
        {
            _source = source;
            _levels = new List<SortLevel<TElement>>();
            _levels.Add(first);
        }

        private OrderedEnumerable(IEnumerable<TElement> source, List<SortLevel<TElement>> levels)
        {
            _source = source;
            _levels = levels;
        }

        public IOrderedEnumerable<TElement> ThenBy<TKey>(Func<TElement, TKey> keySelector, IComparer<TKey> comparer, bool descending)
        {
            if (keySelector == null) throw new ArgumentNullException("keySelector");
            var levels = new List<SortLevel<TElement>>(_levels);
            levels.Add(new KeySort<TElement, TKey>(keySelector, comparer, descending, null));
            return new OrderedEnumerable<TElement>(_source, levels);
        }

        private int CompareIndices(int a, int b)
        {
            for (int i = 0; i < _levels.Count; i++)
            {
                int c = _levels[i].Compare(a, b);
                if (c != 0) return c;
            }
            return a - b;   // stable
        }

        public IEnumerator<TElement> GetEnumerator()
        {
            var buffer = new List<TElement>(_source).ToArray();
            int count = buffer.Length;
            var map = new int[count];
            for (int i = 0; i < count; i++) map[i] = i;
            for (int i = 0; i < _levels.Count; i++) _levels[i].ComputeKeys(buffer, count);
            System.Runtime.CompilerServices.ArraySortHelper<int>.IntrospectiveSort(map, 0, count, CompareIndices);
            var sorted = new List<TElement>(count);
            for (int i = 0; i < count; i++) sorted.Add(buffer[map[i]]);
            return sorted.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    // --- iterators (no `yield` here: the mini BCL defines its own IEnumerable<T>) ---------

    // Deferred: built when enumerated (each enumeration runs the query again, as in .NET).
    internal sealed class Deferred<T> : IEnumerable<T>
    {
        private readonly Func<List<T>> _build;
        public Deferred(Func<List<T>> build) { _build = build; }
        public IEnumerator<T> GetEnumerator() { return _build().GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    // Streaming iterators for the common operators: one element at a time, as .NET.
    internal abstract class Iterator<T> : IEnumerable<T>, IEnumerator<T>
    {
        protected T _current;
        public abstract Iterator<T> Clone();
        public abstract bool MoveNext();
        public T Current { get { return _current; } }
        object IEnumerator.Current { get { return _current; } }
        public virtual void Dispose() { }
        public void Reset() { throw new NotSupportedException(); }
        public IEnumerator<T> GetEnumerator() { return Clone(); }
        IEnumerator IEnumerable.GetEnumerator() { return Clone(); }
    }

    internal sealed class WhereIter<T> : Iterator<T>
    {
        private readonly IEnumerable<T> _source;
        private readonly Func<T, bool> _predicate;
        private IEnumerator<T> _e;
        public WhereIter(IEnumerable<T> source, Func<T, bool> predicate) { _source = source; _predicate = predicate; }
        public override Iterator<T> Clone() { return new WhereIter<T>(_source, _predicate); }
        public override bool MoveNext()
        {
            if (_e == null) _e = _source.GetEnumerator();
            while (_e.MoveNext())
            {
                T item = _e.Current;
                if (_predicate(item)) { _current = item; return true; }
            }
            Dispose();
            return false;
        }
        public override void Dispose() { if (_e != null) _e.Dispose(); }
    }

    internal sealed class SelectIter<TSource, TResult> : Iterator<TResult>
    {
        private readonly IEnumerable<TSource> _source;
        private readonly Func<TSource, TResult> _selector;
        private IEnumerator<TSource> _e;
        public SelectIter(IEnumerable<TSource> source, Func<TSource, TResult> selector) { _source = source; _selector = selector; }
        public override Iterator<TResult> Clone() { return new SelectIter<TSource, TResult>(_source, _selector); }
        public override bool MoveNext()
        {
            if (_e == null) _e = _source.GetEnumerator();
            if (_e.MoveNext()) { _current = _selector(_e.Current); return true; }
            Dispose();
            return false;
        }
        public override void Dispose() { if (_e != null) _e.Dispose(); }
    }

    internal sealed class TakeIter<T> : Iterator<T>
    {
        private readonly IEnumerable<T> _source;
        private readonly int _count;
        private int _left;
        private IEnumerator<T> _e;
        public TakeIter(IEnumerable<T> source, int count) { _source = source; _count = count; _left = count; }
        public override Iterator<T> Clone() { return new TakeIter<T>(_source, _count); }
        public override bool MoveNext()
        {
            if (_left <= 0) { Dispose(); return false; }
            if (_e == null) _e = _source.GetEnumerator();
            if (_e.MoveNext()) { _current = _e.Current; _left--; return true; }
            Dispose();
            return false;
        }
        public override void Dispose() { if (_e != null) _e.Dispose(); }
    }

    internal sealed class SkipIter<T> : Iterator<T>
    {
        private readonly IEnumerable<T> _source;
        private readonly int _count;
        private IEnumerator<T> _e;
        public SkipIter(IEnumerable<T> source, int count) { _source = source; _count = count; }
        public override Iterator<T> Clone() { return new SkipIter<T>(_source, _count); }
        public override bool MoveNext()
        {
            if (_e == null)
            {
                _e = _source.GetEnumerator();
                for (int i = 0; i < _count; i++)
                    if (!_e.MoveNext()) { Dispose(); return false; }
            }
            if (_e.MoveNext()) { _current = _e.Current; return true; }
            Dispose();
            return false;
        }
        public override void Dispose() { if (_e != null) _e.Dispose(); }
    }

    internal sealed class ConcatIter<T> : Iterator<T>
    {
        private readonly IEnumerable<T> _first, _second;
        private IEnumerator<T> _e;
        private bool _onSecond;
        public ConcatIter(IEnumerable<T> first, IEnumerable<T> second) { _first = first; _second = second; }
        public override Iterator<T> Clone() { return new ConcatIter<T>(_first, _second); }
        public override bool MoveNext()
        {
            if (_e == null) _e = _first.GetEnumerator();
            while (true)
            {
                if (_e.MoveNext()) { _current = _e.Current; return true; }
                _e.Dispose();
                if (_onSecond) return false;
                _onSecond = true;
                _e = _second.GetEnumerator();
            }
        }
        public override void Dispose() { if (_e != null) _e.Dispose(); }
    }

    internal sealed class Grouping<TKey, TElement> : IGrouping<TKey, TElement>
    {
        private readonly TKey _key;
        internal readonly List<TElement> Items = new List<TElement>();

        public Grouping(TKey key) { _key = key; }

        public TKey Key { get { return _key; } }

        public IEnumerator<TElement> GetEnumerator() { return Items.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return Items.GetEnumerator(); }
    }
}
