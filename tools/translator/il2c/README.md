# IL2C (vendored)

IL-to-C translator, taken from https://github.com/kekyo/IL2C (Apache-2.0, see `LICENSE`).

- Upstream: branch `devel`, commit `e9ee18f1b52b1a5464d68f598f4b44aaf2e7e2c9` (2022-06-19).
- The translator (C#) lives here; its C runtime lives in `runtime/third_party/il2c/`.
  Both halves come from the same upstream commit and must stay in sync.
- Only the parts we use are vendored: `IL2C.Core` and `IL2C.Build` (the CLI).
  Not vendored: `IL2C.Interop` (we use `[DllImport("__Internal")]` instead of
  `[NativeMethod]`), the MSBuild/NuGet integration, tests and samples.

Build: `dotnet build IL2C.Build/IL2C.Build.csproj -c Release -o build/tools/il2c`
(the `poc/Makefile` does this).

## Our changes against upstream

Keep this list complete; it is what we would have to carry to a newer upstream.

1. **Build:** standalone `Directory.Build.props` and project files targeting `net8.0` only.
   Removed RelaxVersioner (it fails on .NET 8) and the dead CI NuGet feeds; `ThisAssembly.cs`
   replaces the generated version class.
2. **`IL2C.Core/Writers/FunctionWriter.cs`:** `[DllImport("__Internal")]` is translated into a
   direct call of a statically linked C function (with an `extern` declaration) instead of a
   `dlopen`/`dlsym` lookup at runtime. The consoles have no dynamic loading.
3. **Runtime `src/Platform/retro.h` / `retro.c` (new), `il2c_private.h`, `include/il2c.h`:**
   an `IL2C_RETRO` platform (`-DIL2C_RETRO`) for Dreamcast, PSP, Wii and Xbox: single threaded
   (`IL2C_NO_THREADING`), no signals, no `dlfcn`, console output through `putchar`.
4. **`IL2C.Core/ILConveters/ConditionalConverters.cs`:** `ceq`/`cgt`/`clt` (and `.un`) on
   `float`/`double` were missing ("Unknown conditional operation"), so `bool b = x > 0f;` failed.
   The `.un` forms are emitted as the negated opposite comparison (true for NaN).
5. **`IL2C.Core/Writers/TypeHelperWriter.cs`:** interface calls on a boxed struct worked on a
   copy, so changes the method made to the struct were lost. Now they work on the box (CLR rule).
6. **Runtime `src/Core/il2c.c` (`il2c_isinst__`):** casting an interface reference to a class
   (`(Mover)iface`) returned the interface sub-object pointer instead of the object pointer;
   fields were then read at the wrong offset.
7. **Runtime `include/System/Math.h`, `src/System/Math.c` (new):** `System.Math` natives
   (Sqrt, trig, Pow, Floor, Ceiling, banker's Round, Abs/Min/Max/Sign). Upstream had none.
8. **`IL2C.Core/Metadata/VariableInformation.cs`:** a clear error for locals of unresolvable
   type (e.g. `T[]` in an open generic class) instead of a `NullReferenceException`.

9. **`IL2C.Core/ILConveters/ObjConverters.cs` (new):** `ldobj`, `stobj` and `ldelem <T>`
   (`ldelem.any`). Upstream had none of them; `ldelem.any` is emitted for every array of structs
   (`Vector2[] a; a[i]`), the others for `ref T` in generic code.

10. **`IL2C.Core/ILConveters/BranchConverters.cs`:** `ble`/`ble.s` were translated as `>`
    instead of `<=` (upstream bug). Every `if (a > b)` that Roslyn emits as `ble` was inverted.
11. **`IL2C.Core/ILConveters/UnsignedBranchConverters.cs` (new):** `bge.un`, `bgt.un`, `ble.un`,
    `blt.un` (+ short forms): unsigned on integers, unordered (NaN) on floats.
12. **`IL2C.Core/ILConveters/MgrtConverters.cs` (new):** `neg`, `not`, `shl`, `shr`, `shr.un`,
    `div.un`, `rem.un`, `conv.r.un`, `switch`, `leave` (long form), `stind.i1/i2/i8/r4/r8/i`,
    `unbox`, `readonly.`, `volatile.`.
13. **`IL2C.Core/ILConveters/CallConverters.cs`:** calling a method of a base interface through a
    derived interface (`IEnumerator<T>` -> `IEnumerator.MoveNext`) casts to the base interface at
    runtime first; a clear error instead of "Sequence contains no matching element" when a
    virtual slot is not found.
14. **`IL2C.Core/Writers/TypeHelperWriter.cs`:** interface types no longer list their base
    interfaces in their runtime type (that referenced vtables that do not exist).
15. **`IL2C.Core/Metadata/TypeInformation.cs`:** generic methods of a type are ignored when IL2C
    collects its methods (e.g. `String.Create<TState>` of the .NET 8 BCL broke virtual calls on
    `String`). After mgrtlink no translated code calls a generic method.

16. **`IL2C.Core/Metadata/MetadataContext.cs` (`validTargetMembers`):** `System.Exception` is
    restricted to what the runtime's `System_Exception` implements (`_message`, ctors,
    `get_Message`, `ToString`, ...). Before, classes derived from `Exception` inherited .NET 8's
    private fields, `ISerializable` and virtuals the runtime lacks, and did not compile.
17. **Runtime `include/System/Exception.h`:** declares `System_Exception_ToString` (defined in
    `Exception.c` but not declared; vtables of derived types need it).

18. **Runtime `src/Core/il2c_allocator.c`:** the GC ran a full collection on every allocation
    and on every return of an object ("TODO: always collect"). Now it collects after
    `MGRT_GC_THRESHOLD` bytes (default 256 KB, per platform) and when malloc fails.
    `-DMGRT_GC_THRESHOLD=0` restores the old behaviour as a GC stress test.
19. **Runtime `src/Core/il2c.c` (`il2c_try_intialize_type__`):** a type initializer that touches
    its own type again (MonoGame's `Color..cctor` sets static properties) spun forever.
    Game code is single threaded, so an initialization in progress is our own; return.
20. **`TranslateContext.cs` (`GetRightExpression`):** enum values may be stored into integer
    and other enum slots (the CLR's stack type of an enum is its underlying integer).
21. **`TypeInformation.cs` (`ResolveToRuntimeType`):** enums map to their underlying type
    (array initializer data of `Buttons[]`).
22. **`StindConverters.cs`:** `stind.r4/r8` store any float value (IL2C keeps float sums as
    double), `stind.i1/i2/i4` store an int32 into smaller integers and enums.
23. **`MetadataUtilities.cs` (`OrderByOverloadPriority`):** a total order (parameter type names)
    instead of a comparer that made .NET's sort throw for types with many overloads.
24. **`MetadataContext.cs`:** a clear error for unresolvable types; **`AssemblyPreparer.cs`**:
    errors name the method they occur in.
25. **`Writers/TypeDependency.cs`:** method bodies are only read for translated types (reading
    .NET 8's bodies failed on function pointer types).
26. **`CallConverters.cs`:** System.Object methods (GetHashCode, Equals) through an interface
    reference; devirtualization picks explicit interface implementations first and checks the
    return type (upstream called `List<T>.GetEnumerator()` returning the struct for
    `IEnumerable.GetEnumerator()`).
27. **`Writers/TypeHelperWriter.cs`:** interface vtables use designated initializers (`.Name =`).
    The layout struct and the initializer listed the methods in different orders, so calls
    through an interface landed in the wrong method (`IList<T>.IndexOf` ran `set_Item`).
28. **Runtime:** `String.Concat` with four strings and with `string[]` (null as ""),
    `Math.IEEERemainder`, static `Object.Equals(a, b)`, `Type ==`/`!=`,
    `System_Exception_ToString` declared; `retro.c` flushes stdout after each line.

29. **`Metadata/MetadataUtilities.cs` (MethodSignatureComparer.Equals):** upstream returned true
    when *any* parameter matched (`FirstOrDefault(r => r)`), and arg0 always does for virtual
    methods, so all overloads with the same name and parameter count were "equal"
    (`Matrix.Equals(Matrix)` hid `Equals(object)` in vtables and devirtualization). Now `All`.
30. **`Writers/TypeDependency.cs` (OrderByDependant):** a real topological order of the headers
    over base types and value-type fields; upstream's insertion missed transitive dependencies.
31. **`CallConverters.cs` (FindImplementation):** exact parameter match before the loose one.
32. **Runtime:** `String.IsNullOrEmpty`.
33. **`LdelemConverters.cs`:** `ldelema` took the element type as the source type of the
    pointer expression, so `a[i] -= x` on an `int[]` failed to translate.
34. **Runtime (`System/MgrtFormat.c`):** `Int32/Int64/UInt32.ToString(string)` with the standard
    (D, G, X, N, F) and custom (`0`, `#`, `,`, `.`, literals, sections) formats, invariant
    culture; `mgrt_bcl_random_seed` for `new Random()` (`MGRT_SEED`, fixed under `MGRT_FRAMES`).
35. **Runtime:** `EventArgs.Empty`, a static object with the never-collected header of the
    const strings.
36. **`NewConverters.cs` + runtime (`System/MgrtString.c`):** `newobj System.String::.ctor(...)`
    calls a runtime function of the constructor's name that returns the new string
    (`new string(char[])`, `(char[], int, int)`, `(char, int)`).
37. **`ConvConverters.cs`:** `conv.*` accept enums (`(float)direction`).
38. **Runtime (`System/MgrtString.c`):** `IndexOf`, `LastIndexOf`, `Contains`, `StartsWith`,
    `EndsWith`, `Replace`, `ToLower/ToUpper(Invariant)`, `Trim(Start/End)`, `PadLeft/Right`,
    `Split` (char, char[], string; `StringSplitOptions`), `Join(string, string[])`; ordinal.
39. **`Core/il2c_gc.c`:** the mark phase only followed a type's own fields, never those of
    its base classes: everything reachable only through a base class field (e.g.
    `Game._components`) was collected. Found with `make gcstress`; `MGRT_GC_POISON` keeps
    collected objects with a broken vptr so a missed reference crashes where it is used.
40. **`DecodeContext.cs`, `FunctionWriter.cs`:** join points with different stack types. A
    stack slot has one C variable per type; when a second path reached an already decoded
    instruction with other types (`isJumping = A || B || AnyTouch()`: int32 `1` on one path,
    the call's bool on the other), IL2C neither re-decoded nor copied, so the instruction read
    a stale variable (the Platformer's jump never started). Branches now get a placeholder
    label that becomes `{ copies; goto label; }`; fall-throughs get the copies after their
    last instruction. Feature check 16.
41. **`LdtokenConverters.cs` + runtime (`System/RuntimeTypeHandle.h/.c`):** `typeof(T)`
    (`ldtoken T; Type.GetTypeFromHandle`).
42. **`HeaderWriter.cs`:** interfaces without methods (`IVertexType`) get Object's vtable layout.
43. **Runtime (`System/Delegate.c`):** `Delegate.GetInvocationList` (mgrtlink calls it directly).
44. **`TypeWriter.cs`:** internal base class fields keep their names in derived structs
    (libraries merged into the game access them); shadowed base fields get hidden names.
45. **`TypeWriter.cs`, `TypeHelperWriter.cs`:** `internal virtual`/`abstract` methods are in
    the vtables (only private ones, explicit interface implementations, are left out).
46. **Runtime (`System/MgrtNumbers.c`, `System/Environment.h`):** `Array.Copy`/`Clear`,
    `Single/Double.IsNaN/IsInfinity/IsFinite`, `Single.Parse`, `Environment.Exit/TickCount/NewLine`.
47. **`NewConverters.cs`:** `newobj` put the new object into the stack variable of an argument
    of the same type and overwrote it before the constructor read it (`new Vertices(vertices)`
    copied an empty list); such arguments are copied first. Feature check 17.
48. **`Core/il2c_gc.c`:** the final collection at exit looped until no instance remained, forever
    when one stayed; now at most four rounds.
49. **`TypeInformation.cs`:** `IsAssignableFrom` knows array covariance (`string[]` stored into
    an `object[]` element or passed as `object[]`).
50. **`MgrtConverters.cs` (`OverflowUtilities`) + runtime (`System/OverflowException.h/.c`):**
    `add.ovf`/`sub.ovf`/`mul.ovf` (+ `.un`) via `__builtin_*_overflow` and `conv.ovf.*` range
    checks; they throw `System.OverflowException` (`checked` code, LINQ `Sum`).
51. **`TypeHelperWriter.cs`:** explicit interface implementations inherited from a base class
    fill the derived class's interface vtable (`ArrayAdapter<T>`, collections deriving from
    `Collection<T>`).
52. **`TypeHelperWriter.cs`:** interface slots of an abstract class without an implementation are
    `NULL` instead of a translation error (a derived class fills them).
53. **`TranslateContext.cs`:** an interface reference assigned to a base interface
    (`IList<T>` to `IEnumerable<T>`) is converted with `il2c_isinst__` so the adjustor offset is
    right; receivers of calls (already adjusted) are left alone. Feature check 18.
54. **Runtime (`System/MgrtString.c`):** `String.Compare`/`CompareOrdinal`/`CompareTo` (ordinal
    by UTF-16 code unit, as the invariant culture for ASCII); mgrtlink maps `Comparer<string>`
    to it. Feature check 19 (`OrderBy` on strings).
55. **Runtime (`System/MgrtFloat.c`, `System/String.c`):** `float`/`double` `ToString()` and
    `ToString(format)` as .NET 8: shortest round-trip digits (`0.1f` is `"0.1"`, `1/3f` is
    `"0.33333334"`, `1e9f` is `"1E+09"`), `F`/`N`/`E`/`P`/`G`/`R` and custom formats (`"0.00"`,
    `"#,##0.#"`, sections) with .NET's rounding (standard formats round the exact binary value,
    `2.5.ToString("F0")` is `"2"`; custom formats round 7/15 significant digits away from zero,
    `2.5.ToString("0")` is `"3"`). `string.Format` handles alignment (`{0,5}`, `{1,-4}`) and
    format items for boxed primitives (`{0:X2}`, `{1:0.0}`), which do not implement
    `IFormattable` in the runtime. Replaces IL2C's `printf("%.8g")`. Feature check 21.
56. **`SymbolManipulator.cs`:** `float`/`double` literals are written with the invariant culture
    and round-trip digits; exponent literals (`1E+09f`) no longer get a `.0` appended (C compile
    error) and NaN/Infinity become `__builtin_nan`/`__builtin_inf`.

57. **Runtime (`System/MgrtNumbers.c`, `System/Math.c`, `il2c.h`):** `Single/Double/Int32.Parse`
    and `ToString` with an `IFormatProvider` (the mini BCL's `CultureInfo.InvariantCulture`;
    the provider is ignored, the runtime is the invariant culture), `Double/Int32.Parse(string)`,
    `Math.Clamp`.
58. **Runtime (`System/Single.c`, `Double.c`, `Int32.c`, `MgrtNumbers.c`):** `TryParse`/`Parse`
    did not reset `errno` before `wcstof` (an earlier failing C call made valid numbers fail)
    and accepted trailing text. Now as .NET with the invariant culture: whitespace around, a
    sign, digits with one decimal point, an exponent, `NaN`/`Infinity`; the whole string must
    be the number; float overflow gives Infinity (.NET Core 3.0+), Int32 overflow fails.

59. **Runtime (`System/Array.c`):** arrays of value types without references (`byte[]`, `float[]`,
    `Vector3[]`, vertex arrays) were marked element by element in every collection; now they
    are skipped. With a few models loaded a collection took 61 ms on the Dreamcast, now 0.3 ms.
60. **`TypeInformation.cs`, `MetadataUtilities.cs`:** element types one level deep. Cecil's
    `GetElementType()` returns the innermost type, so `Vector3[]&` (an `out` of
    `Dictionary<K, Vector3[]>.TryGetValue`) became `Vector3&`, and `int[][]` mangled like `int[]`.

61. **Runtime (`System/MgrtNumbers.c`):** `mgrt_single_bits`/`mgrt_bits_single`/
    `mgrt_double_bits`/`mgrt_bits_double` for the mini BCL's `BitConverter`, `BinaryReader` and
    `BinaryWriter`; `Environment.Exit` writes unsaved files first (weak, `runtime/core`).
62. **Runtime (`System/MgrtString.c`, `String.h`):** the `StringComparison` overloads of
    `Compare`, `Equals` (static and instance), `IndexOf`, `LastIndexOf`, `Contains`,
    `StartsWith`, `EndsWith`, `Compare(a, b, ignoreCase)`, and .NET Core's single-char
    `Trim`/`TrimStart`/`TrimEnd`.
63. **`String.h`:** `Trim`/`TrimStart`/`TrimEnd(char[])` and `Join(string, string[])` were
    defined without a declaration; C took them as returning `int`, so their result pointers
    were cut to 32 bits on 64-bit PCs. The PC build hid it: its `-w` also turned off
    `-Werror=implicit-function-declaration`; it now turns off only the warnings the
    generated code gives.
64. **`Platform/linux.c`, `Platform/retro.c`:** Console output as UTF-8 bytes (non-ASCII came
    out as `?`); stdout stays byte-oriented, so the runtime's own logs are not dropped after a
    `Console.WriteLine` (a wide write had made glibc drop them).
65. **`LdtokenConverters.cs`, `HeaderWriter.cs`:** array initializers (`RuntimeHelpers.InitializeArray`)
    copy the size of the C array (`sizeof`, the declaration now carries the length), not the
    size of the CLR data: `char` is `wchar_t`, 4 bytes on Linux and the Dreamcast, so
    `new[] { 'R', 'I', 'F', 'F' }` came out as two characters. `DecodeContext.cs`: a stack slot
    is reused only with the same hint, else the second initializer of a method lost its element
    type (the hint of the first one stayed) and was written as bytes.
66. **`TypeHelperWriter.cs`, `TypeInformation.cs` + runtime (`System/Enum.c`):** enum names. The
    runtime type information of an enum ends with its names (count, bit 31 for `[Flags]`, then
    value/name pairs); `Enum.ToString` gives the name, `[Flags]` combinations as "A, B" (largest
    flags first, as .NET), the number otherwise. `Enum.Equals`/`GetHashCode` compare the value
    (they were stubs: `Equals` was always false).
67. **`StelemConverters.cs`:** `stelem.i1` takes a `bool` and `stelem.i2` a `char` from the stack
    (`bool[] flags = { a, b }` stopped the translation with "Invalid store type").
68. **Runtime (`Core/il2c_gc.c`):** marking visits every base class, also one without reference
    fields of its own (fix 39 stopped there, so the fields of the classes above it were never
    marked: a `Type` in `ContentTypeReader`, under `ContentTypeReader<T>`, was collected).
69. **`ILConverters.cs`, `StindConverters.cs`, `LdtokenConverters.cs` + runtime (`System/Array.c`):**
    `isinst`/`castclass` to an array type (`obj as int[]`, `(T)obj` with `T = int[]`) compare
    the array's element type (`mgrt_array_isinst`, exact, no array covariance); `null` stores
    into a location of any reference type (`default(T)` for an array `T`); `typeof` of an array
    type is `System.Array`'s Type (arrays have no runtime type of their own, so the Types of two
    array types compare equal). mgrtlink's normalizer no longer takes `int[]` for a value type
    (Cecil resolves an array type to its element type), so `box`/`unbox.any` of it go.

70. **`NewConverters.cs`:** `newarr` of an array type (`new int[3][]`, `List<T[]>`) makes an array of
    `System.Array` elements (array types have no runtime type of their own).

71. **`TypeHelperWriter.cs` + runtime (`System/Type.c`, `Type.h`, `Object.c`):** `Type.Name` and
    `Type.Namespace` (MemberInfo's, called through Type's vtable); runtime type names write nested
    types with `+`, as .NET does; generic copies (mgrtlink's `List(Int32)`) are named as .NET
    names them: Name `List`1`, ToString and `Object.ToString` `System.Collections.Generic.List`1[Int32]`,
    FullName `...List`1[[Int32]]` (the arguments as the copy names them, without namespace and
    assembly: the one difference from .NET).

72. **Runtime (`Core/il2c_exception.c`):** an unhandled exception ends the program on the retro
    platform (`exit(1)` after its message). `debug_break` does nothing there, so the function
    returned although it is `noreturn`, and the Wii printed the message again and again.

73. **`ArithmeticalConverters.cs`:** `add`/`sub`/`mul`/`div` of two `float`s give a `float` (C
    `a * b` in single precision), as .NET's JIT computes them, instead of both operands cast to
    `double`. The PSP's FPU has single precision only, so every float operation (Farseer, the
    XNA math types) was a software double: Super Fuzlib's update took four times as long. `rem`
    stays `il2c_fmod` in double.

74. **Runtime (`include/il2c.h`, `il2c_private.h`, `Platform/heap.h`):** nxdk (the Xbox) is clang
    with a Windows target, which defines `_MSC_VER` and `_WIN32`: with `IL2C_RETRO` both are
    taken back before the runtime chooses its compiler and platform paths, so it takes the GCC
    ones (the build passes `-fgnuc-version`, which gives `__GNUC__`), and `alloca.h`, which nxdk
    does not have (its `malloc.h` has `alloca`), is left out there.

Known gaps: `typeof` cannot tell array types apart, and the `Type` of an array is `System.Array`'s
(`new int[0].GetType().Name` is "Array"); a generic type's FullName lacks its arguments'
namespaces and assemblies; no other reflection (members, attributes, `Activator`).
A stack variable reused for objects of different classes (nested `using`s) is assigned
without a cast (`-Wno-incompatible-pointer-types`, which GCC 14+ needs).

Also: unhandled exceptions print their type and message (stdout, the serial port on the
consoles); `MGRT_GC_POISON` / `make gcstress` (fix 39).

Still missing (rare or only for `unsafe` code): `localloc`, `cpblk`, `initblk`, `cpobj`, `calli`, `jmp`, `endfilter` (`catch ... when`),
`ldelem.i`/`stelem.i`, `ckfinite`, `mkrefany`/`refanyval`/`refanytype`, `arglist`, `tail.`.

## Known limits (upstream)

- **No generics.** Open generic types are explicitly unsupported, closed generic types are not
  implemented either (`docs/supported-features.md` upstream). We do not fix this in IL2C:
  `tools/translator/mgrtlink` removes generics on the IL level before IL2C runs.
- **BCL comes from the .NET 8 assemblies.** IL2C reads layout and virtuals of BCL base types
  from .NET 8's `System.Private.CoreLib`. For types the runtime implements this must be
  restricted in `validTargetMembers` (done for `Object`, `ValueType`, `Enum`, delegates,
  `Exception`); a game class deriving from another BCL class needs an entry there too.
- Missing BCL types and methods are only noticed by the C compiler/linker. Always build with
  `-Werror=implicit-function-declaration`, otherwise a missing `double` function silently
  returns `int`.
