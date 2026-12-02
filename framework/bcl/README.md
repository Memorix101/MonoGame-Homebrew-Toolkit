# Mini BCL (Mgrt.Bcl)

The .NET types the IL2C runtime does not provide, written in C# under their .NET names
(`System.Collections.Generic.List<T>`, ...). Games are compiled against .NET 8 as usual;
`tools/translator/mgrtlink` redirects their references to these types, copies what is used into
the game assembly and monomorphizes it. Nothing here is referenced at runtime.

Rules:
- Same full names and member signatures as .NET; mgrtlink matches members by signature, and a
  member missing here is a build error that names it.
- Match .NET behavior where it is observable (growth, enumeration order, exceptions on
  modification during enumeration). See the comments at the top of each file.
- Everything that throws goes through `System/ThrowHelper.cs`; exception types the IL2C runtime lacks are in `System/Exceptions.cs`.
- `RuntimeIntrinsics` methods marked `[MgrtIntrinsic]` get generated bodies for primitives in mgrtlink.

Contents: `List<T>`, `Dictionary<TKey,TValue>`, `KeyValuePair<,>`, `Collection<T>`,
`ICollection<T>`, `IList<T>`, `IReadOnlyCollection<T>`/`IReadOnlyList<T>`, `TimeSpan`,
`Nullable<T>`, `EventHandler`/`EventHandler<T>`, `IServiceProvider`, `EqualityComparer<T>`,
`Comparer<T>`, `IEnumerable<T>`/`IEnumerator<T>` (+ non-generic), `IEqualityComparer<T>`,
`IComparer<T>`, `IComparable<T>`, `IEquatable<T>`, `Action<...>`, `Func<...>`, `Predicate<T>`,
`Comparison<T>`, `HashSet<T>`, `Queue<T>`, `Stack<T>`, `Diagnostics.Stopwatch`,
`IO.File`/`Directory`/`DirectoryInfo`/`FileStream`/`Path` (reads: the saved files, then the package's raw files; writes: the game's saved files, `IO/SaveFiles.cs` over `runtime/core/mgrt_save.c`), `IO.StreamWriter`/`TextWriter`, `IO.BinaryReader`/`BinaryWriter` (.NET's format), `BitConverter`, `IO.IsolatedStorage.IsolatedStorageFile` (+ `IsolatedStorageFileStream`; one store, under `IsolatedStorage/` in the saved files), `IAsyncResult`/`AsyncCallback`/`Threading.WaitHandle`/`ManualResetEvent` (completed at once, for XNA's storage API), `StringComparison`, `Globalization.CultureInfo`/`NumberFormatInfo`/`NumberStyles` (invariant), `Runtime.CompilerServices.DefaultInterpolatedStringHandler` (C# string interpolation), `Text.Encoding`
(UTF8, ASCII), `Array.Sort<T>`/`IndexOf<T>`/`Resize<T>`/... (`MgrtArrayMethods`, redirected by
mgrtlink), `ArraySortHelper<T>` (.NET's introsort, also for `List<T>.Sort`), `IO.Stream`, `IO.MemoryStream`, `IO.TextReader`, `IO.StreamReader` (UTF-8,
BOM detection), `Text.StringBuilder` (char buffer), `StringSplitOptions`,
`Runtime.CompilerServices.MgrtArray2<T>`/`MgrtArray3<T>` (what mgrtlink turns `T[,]`/`T[,,]` into),
`Linq.Enumerable` (the common operators, deferred like .NET where it is observable; `OrderBy`/`ThenBy` stable), `Text.RegularExpressions.Regex` (backtracking matcher: classes, quantifiers incl. lazy, groups/named groups, backreferences, lookahead, anchors, `Replace`/`Split`/`Matches`), `Runtime.CompilerServices.ArrayAdapter<T>` (arrays as `IList<T>`, inserted by mgrtlink), `Random` (the seeded algorithm of .NET, same numbers), `Diagnostics.Debug`
(`[Conditional("DEBUG")]`, to the debug output), `ArgumentException` (+ Null, OutOfRange), `InvalidOperationException`, `NotSupportedException`, `ObjectDisposedException`, `DivideByZeroException`, `OverflowException`, `KeyNotFoundException`.
