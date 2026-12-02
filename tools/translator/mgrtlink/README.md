# mgrtlink

IL-to-IL pass that runs between Roslyn and IL2C (Mono.Cecil, .NET 8):

```
game.dll (Roslyn) --+
                    +-> mgrtlink -> one assembly, no generics, no BCL reference -> IL2C -> C
Mgrt.Bcl.dll ---+
```

```
mgrtlink <input.dll> <output.dll> [--bcl Mgrt.Bcl.dll] [--verbose]
```

`--verbose` lists every type and method copy.

## Monomorphization (`Monomorphizer.cs`)

IL2C cannot translate generics. mgrtlink replaces every generic type and method by non-generic
copies, one per set of type arguments actually used, and removes the generic definitions.
`List<int>` becomes a class named `List(Int32)`, `Swap<int>` a method named `Swap(Int32)` (no
`<>`, the names end up as file names). Starting points are all non-generic types of the game;
copies are created on demand while references are rewritten, so only instantiations reachable
from game code are emitted.

## BCL linking (`Monomorphizer.cs`)

The game is compiled against .NET 8. References to .NET types that our mini BCL
(`framework/bcl`) defines under the same full name are redirected to the BCL; members are
matched by name, generic arity and signature. A member the BCL does not have stops the build:
`mgrtlink: error: Unsupported BCL member: ...`. Used BCL types are copied into the game assembly
(whole types for now, not single methods; of their attributes only `[Flags]`, which IL2C needs
for `Enum.ToString`). Everything else (`Object`, `String`, `Int32`, ...)
stays a .NET reference and is mapped by IL2C to its runtime.

## Method-level reachability (`Monomorphizer.cs`)

Game types are translated whole. Of library types (mini BCL, XNA framework) and of copies of
generic types only what is used is copied:
- a method when it is referenced (call, newobj, ldftn, overrides), the static constructor always;
- a virtual method or interface implementation when its slot ("Type::Name/argc" of the method
  that introduced it) is called virtually somewhere (`callvirt`, `ldvirtftn`), or when a game
  class overrides it (Game.Update must exist in the copy of Game);
- interfaces of a copy are kept with all their implementations (code may store the copy in an
  interface variable), interface types keep all their (abstract) methods.

So `Vector3.ToString` (StringBuilder) or `BoundingSphere.CreateFromPoints(IEnumerable<Vector3>)`
only end up in the output when a game uses them.

## Libraries and the entry point

`--lib` takes the mini BCL and the XNA framework (and later Farseer); references are matched by
full type name, so a game compiled against MonoGame or against `framework/xna` links the same
way. `--entry` adds `Mgrt.Entry.Run()`, which calls `Main`; `runtime/core/mgrt_core.c` calls it.

Property and event signatures of the game's types are rewritten too (metadata only, but a left-over
reference to a linked library is an error; the error names where it is used).

## Multidimensional arrays (`MdArrays.cs`)

IL2C only has vectors. Before monomorphization, every `T[,]`/`T[,,]` of the game becomes the
mini BCL's `MgrtArray2<T>`/`MgrtArray3<T>` (row-major vector inside); the CLR's array methods
(`.ctor`, `Get`, `Set`, `Address`) and `System.Array` members called on such arrays (`Length`,
`Rank`, `GetLength`, `GetUpperBound`, `GetLowerBound`; receiver type found by walking back over
the pushed arguments) map to its members. The same `System.Array` members on vectors become
`ldlen`.

## Unreachable game code (`DeadCode.cs`)

Methods of the game no path from `Main` reaches (roots: entry point, static constructors,
virtual methods, methods whose address is taken) get a body that throws
`InvalidOperationException` naming them, so what only they use (the 2D Platformer's DebugView
overlay, called under `#if DEBUG`) is not linked in.

## Redirects (`[MgrtRedirect]`)

A mini BCL class marked `[MgrtRedirect("System.Array")]` stands in for static members of a
runtime type that C cannot provide (generic `Array.Sort<T>`): calls with the same name and
signature go to it.

Missing library members are collected and reported together at the end.

## Arrays as collection interfaces (`ArrayInterfaces.cs`, `StackTypes.cs`)

IL passes a `T[]` where `IEnumerable<T>`, `ICollection<T>`, `IList<T>`,
`IReadOnlyCollection<T>`, `IReadOnlyList<T>` or `IEnumerable` is expected without any
instruction; the runtime's arrays have no interface vtables. `StackTypes` computes the type and
the producing instructions of every stack slot (forward data flow), and wherever an array flows
into an argument, field, local, return value or cast of such an interface, the pass inserts the
mini BCL's `ArrayAdapter<T>.Wrap(array)` (a fixed-size `IList<T>` over the array, so writes go
through). Runs before monomorphization on the game and the libraries. Feature check 18.

## String concatenation with chars (`SpanConcat.cs`)

C# 12 compiles `"a" + c` to `String.Concat(ReadOnlySpan<char>, ...)` over spans; the runtime has
none. The pass drops `String.op_Implicit`, turns the span of one char into `new string(c, 1)` and
calls `Concat(string, ...)` instead. Feature check 20.

## Copies per module

Copies of types are keyed by module and name: `<PrivateImplementationDetails>` (the data of
array initializers such as `new int[] { 1, 2 }`) exists in every assembly under the same name,
and a library's copy must not be the BCL's.

## BCL enum parameters of runtime methods

A runtime method with a parameter of a mini BCL type (`String.Split(char,
StringSplitOptions)`) gets that parameter pointed at the copy of the type, so IL2C declares the
enum the call casts to.

## Asset list (`ContentAssets.cs`)

`--assets <file>` writes the string constants the game passes to `ContentManager.Load<T>`;
`xnapipe --assets` then leaves the other assets of `Content.mgcb` out of the package (console
memory). A name that is not a constant writes `*`: everything is kept. With `--assets-only`
mgrtlink stops after that (the build runs it before the content pipeline).

## Content readers (`ContentReaders.cs`)

`--readers <file>`: the reader names of the game's XNB content (`xnapipe --readers-out`).
mgrtlink adds `Mgrt.ContentReaders`, whose `Create(name)` makes each of them, and sets
`ContentTypeReaderManager.Factory` at the start of `Mgrt.Entry.Run`. Built-in readers are the
framework's classes of that name. `ListReader`1`, `ArrayReader`1` and `DictionaryReader`2` are
the framework's generic classes, told whether their elements are value types. `EnumReader`1` and
`ReflectiveReader`1` become classes made here, in `Mgrt.Readers`. A reflective reader reads the
type's members as MonoGame's `ReflectiveWriter` writes them: base class first, then properties,
then fields; public ones, or `[ContentSerializer]` ones of any access (private setters are
called directly); `[ContentSerializerIgnore]` is skipped. Value types are read raw, everything
else with a type id. This runs before dead-code removal, so the setters stay. The
`[ContentSerializer*]` attributes are removed afterwards. Any other name is a class of the game
(its own `ContentTypeReader`, as its writer's `GetRuntimeReader` names it), made with its
parameterless constructor. Not yet: shared resources.

## Intrinsics (`Intrinsics.cs`)

`RuntimeIntrinsics.Compare/Equals/GetHashCode<T>` of the BCL get a generated IL body when T is
a primitive or an enum (`clt`/`cgt`/`ceq`, no boxing). Primitives do not implement our copies of
`IComparable<T>`/`IEquatable<T>`.

## Normalization (`Normalizer.cs`)

Rewrites what IL2C does not handle, after monomorphization:
- `box`/`unbox.any`/`initobj` of a reference type (from generic code with T = string or an
  interface): no-op / `castclass` / store null
- `constrained. T callvirt` with a reference type T: arguments spilled to locals, receiver
  dereferenced, plain `callvirt`
- `starg`: the parameter is replaced by a local (IL2C keeps parameters out of the GC frame)
- all instructions in short form where possible (Cecil `OptimizeMacros`)

## Not yet

- nested types inside generic types of the game are handled, generic virtual methods are not
- properties/events metadata on copies of library types (IL2C only needs the accessor methods)
- `IEquatable<T>` path for structs in `EqualityComparer<T>` (structs box today)
- merging further assemblies (framework, Farseer)
