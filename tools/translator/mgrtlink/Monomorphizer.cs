// IL-to-IL monomorphization and BCL linking for the MonoGame Homebrew Toolkit.
//
// IL2C cannot translate generics, and its runtime only has a small part of the BCL. This pass
// runs before IL2C and produces one assembly without generic definitions:
//
// - Generic types and methods defined in the game are replaced by non-generic copies, one per
//   set of type arguments actually used (Pool<int> becomes the class "Pool<Int32>").
// - The game's references to .NET types that our mini BCL (framework/bcl) defines under the
//   same name (List<T>, Dictionary<,>, Func<>, ...) are redirected to the BCL's definitions.
//   Members are matched by name and signature; a member our BCL does not have stops the
//   build with its name.
// - BCL types are copied into the game assembly on demand (generic ones per instantiation), so
//   only what the game uses ends up in the output, and the output does not reference the BCL
//   assembly.
// - Everything else (System.Object, String, Int32, ...) stays a reference to .NET and is mapped
//   by IL2C to its own runtime.
//
// Not yet: nested types of generic types declared in the game are handled, but generic virtual
// methods are not; properties/events metadata is not copied (IL2C only needs the accessors).

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Mgrt.Link
{
    internal sealed class Monomorphizer
    {
        // Type arguments for the generic parameters of the current type and method.
        private sealed class Ctx
        {
            public static readonly Ctx Empty = new Ctx(null, null);
            public readonly TypeReference[] TypeArgs;
            public readonly TypeReference[] MethodArgs;
            public Ctx(TypeReference[] typeArgs, TypeReference[] methodArgs) { TypeArgs = typeArgs; MethodArgs = methodArgs; }
        }

        private static readonly TypeReference[] NoArgs = new TypeReference[0];

        private readonly ModuleDefinition module;
        // Libraries linked into the game: the mini BCL, the XNA framework, later Farseer.
        private readonly HashSet<ModuleDefinition> libs = new HashSet<ModuleDefinition>();
        private readonly Dictionary<string, TypeDefinition> bclTypes = new Dictionary<string, TypeDefinition>();

        private readonly Dictionary<string, TypeDefinition> typeClones = new Dictionary<string, TypeDefinition>();
        private readonly Dictionary<TypeDefinition, TypeReference[]> cloneArgs = new Dictionary<TypeDefinition, TypeReference[]>();
        private readonly Dictionary<(TypeDefinition, MethodDefinition), MethodDefinition> cloneMethods = new Dictionary<(TypeDefinition, MethodDefinition), MethodDefinition>();
        private readonly Dictionary<string, MethodDefinition> genericMethodClones = new Dictionary<string, MethodDefinition>();
        private readonly Queue<(MethodDefinition src, MethodDefinition dst, Ctx ctx)> pendingBodies = new Queue<(MethodDefinition, MethodDefinition, Ctx)>();

        // Method-level reachability for copied types (game code is always translated whole):
        // a copy gets a method when it is referenced; a virtual method or interface
        // implementation when its slot is called virtually somewhere ("Type::Name/argc" keys).
        private readonly Dictionary<TypeDefinition, TypeDefinition> cloneSource = new Dictionary<TypeDefinition, TypeDefinition>();
        private readonly HashSet<string> calledSlots = new HashSet<string>();
        private readonly HashSet<string> activeInterfaces = new HashSet<string>();
        private readonly Dictionary<string, List<(TypeDefinition clone, MethodDefinition md)>> candidatesBySlot =
            new Dictionary<string, List<(TypeDefinition, MethodDefinition)>>();

        public int GenericTypeCopies => cloneArgs.Count(kv => kv.Value.Length > 0 && !copiedFromBcl.Contains(kv.Key));
        public int BclTypeCopies => typeClones.Values.Count(t => t.Module == module && copiedFromBcl.Contains(t));
        public int MethodCopies => genericMethodClones.Count;
        private readonly HashSet<TypeDefinition> copiedFromBcl = new HashSet<TypeDefinition>();

        public IEnumerable<string> CopiedTypeNames =>
            typeClones.Values.Select(t => (copiedFromBcl.Contains(t) ? "lib   " : "game  ") + t.FullName).OrderBy(n => n);
        public IEnumerable<string> CopiedMethodNames =>
            genericMethodClones.Values.Select(m => m.DeclaringType.FullName + "::" + m.Name).OrderBy(n => n);

        public Monomorphizer(ModuleDefinition module, IEnumerable<ModuleDefinition> libraries)
        {
            this.module = module;
            foreach (var lib in libraries)
            {
                libs.Add(lib);
                foreach (var t in AllTypes(lib))
                {
                    if (t.Name == "<Module>" || t.Name.StartsWith("<PrivateImplementationDetails>")) continue;
                    if (bclTypes.TryGetValue(t.FullName, out var other))
                        throw new LinkException($"{t.FullName} is defined in {other.Module.Assembly.Name.Name} and {lib.Assembly.Name.Name}");
                    bclTypes[t.FullName] = t;
                    var redirect = t.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "MgrtRedirectAttribute");
                    if (redirect != null)
                    {
                        var target = (string)redirect.ConstructorArguments[0].Value;
                        if (!redirects.TryGetValue(target, out var list)) redirects[target] = list = new List<TypeDefinition>();
                        list.Add(t);
                    }
                }
            }
        }

        // Classes of static methods that stand in for static members of runtime types
        // ([MgrtRedirect("System.Array")]: generic Array.Sort<T> and the like, which a C runtime
        // cannot provide).
        private readonly Dictionary<string, List<TypeDefinition>> redirects = new Dictionary<string, List<TypeDefinition>>();

        private static string Shape(TypeReference t)
        {
            switch (t)
            {
                case GenericParameter gp: return (gp.Type == GenericParameterType.Method ? "!!" : "!") + gp.Position;
                case ArrayType at: return Shape(at.ElementType) + "[" + new string(',', at.Rank - 1) + "]";
                case ByReferenceType br: return Shape(br.ElementType) + "&";
                case GenericInstanceType git: return git.ElementType.FullName + "<" + string.Join(",", git.GenericArguments.Select(Shape)) + ">";
                default: return t.FullName;
            }
        }

        private MethodReference Redirect(MethodReference mr)
        {
            var element = mr is GenericInstanceMethod g ? g.ElementMethod : mr;
            if (element.HasThis || !redirects.TryGetValue(element.DeclaringType.FullName, out var classes)) return null;
            var shape = string.Join(",", element.Parameters.Select(p => Shape(p.ParameterType)));
            foreach (var c in classes)
            {
                var target = c.Methods.FirstOrDefault(m => m.IsStatic && m.Name == element.Name &&
                    m.GenericParameters.Count == element.GenericParameters.Count &&
                    m.Parameters.Count == element.Parameters.Count &&
                    string.Join(",", m.Parameters.Select(p => Shape(p.ParameterType))) == shape);
                if (target == null) continue;
                if (mr is GenericInstanceMethod gim)
                {
                    var inst = new GenericInstanceMethod(target);
                    foreach (var a in gim.GenericArguments) inst.GenericArguments.Add(a);
                    return inst;
                }
                return target;
            }
            return null;
        }

        // Library members the game uses that the libraries do not have.
        public readonly SortedSet<string> Missing = new SortedSet<string>(StringComparer.Ordinal);

        public void Run()
        {
            RunPasses();
            if (Missing.Count > 0)
                throw new LinkException("Unsupported BCL members (" + Missing.Count + "):\n  " + string.Join("\n  ", Missing));
        }

        private void RunPasses()
        {
            var roots = AllTypes(module).Where(t => !t.HasGenericParameters && !IsInsideGenericType(t)).ToList();

            // Game classes override library methods (Game.Update) and implement library
            // interfaces: the slots they fill must exist in the copies.
            foreach (var type in roots)
                foreach (var m in type.Methods.Where(m => m.IsVirtual && !m.HasGenericParameters))
                    foreach (var slot in CandidateSlots(type, m))
                        RecordSlot(slot);

            foreach (var type in roots)
                RewriteInPlace(type);

            while (pendingBodies.Count > 0)
            {
                var (src, dst, ctx) = pendingBodies.Dequeue();
                CloneBody(src, dst, ctx);
            }

            // Interfaces that are not active (cannot happen for copies any more, see
            // GetTypeClone; kept as a safety net) are dropped from the copies.
            foreach (var kv in cloneSource)
            {
                foreach (var impl in kv.Key.Interfaces.ToList())
                {
                    var it = impl.InterfaceType;
                    var name = it is TypeDefinition itd && cloneSource.TryGetValue(itd, out var src) ? src.FullName : ElementName(it);
                    // Interfaces without methods (IOrderedEnumerable<T>, IVertexType) are never
                    // "called"; they only make casts and assignments valid, so they stay.
                    var itDef = ResolveType(it);
                    if (itDef != null && itDef.IsInterface && !itDef.Methods.Any()) continue;
                    if (!activeInterfaces.Contains(name)) kv.Key.Interfaces.Remove(impl);
                }
            }

            // Remove the generic definitions; only their copies are translated.
            foreach (var type in AllTypes(module).ToList())
            {
                if (type.HasGenericParameters)
                {
                    if (type.IsNested) type.DeclaringType.NestedTypes.Remove(type);
                    else module.Types.Remove(type);
                    continue;
                }
                foreach (var m in type.Methods.Where(m => m.HasGenericParameters).ToList())
                    type.Methods.Remove(m);
            }
        }

        // ---------------------------------------------------------------- game code

        private void RewriteInPlace(TypeDefinition type)
        {
            if (type.BaseType != null) type.BaseType = Subst(type.BaseType, Ctx.Empty);
            foreach (var i in type.Interfaces) i.InterfaceType = Subst(i.InterfaceType, Ctx.Empty);
            foreach (var f in type.Fields) f.FieldType = Subst(f.FieldType, Ctx.Empty);
            // Property and event signatures are metadata only, but they must not keep a
            // reference to a linked library either.
            foreach (var p in type.Properties)
            {
                p.PropertyType = Subst(p.PropertyType, Ctx.Empty);
                foreach (var pp in p.Parameters) pp.ParameterType = Subst(pp.ParameterType, Ctx.Empty);
            }
            foreach (var e in type.Events) e.EventType = Subst(e.EventType, Ctx.Empty);

            foreach (var m in type.Methods.ToList())
            {
                if (m.HasGenericParameters) continue; // copied on demand
                m.ReturnType = Subst(m.ReturnType, Ctx.Empty);
                foreach (var p in m.Parameters) p.ParameterType = Subst(p.ParameterType, Ctx.Empty);
                for (int i = 0; i < m.Overrides.Count; i++) m.Overrides[i] = MapMethod(m.Overrides[i], Ctx.Empty);
                if (!m.HasBody) continue;
                foreach (var v in m.Body.Variables) v.VariableType = Subst(v.VariableType, Ctx.Empty);
                foreach (var ins in m.Body.Instructions)
                {
                    RecordVirtualCall(ins);
                    ins.Operand = MapOperand(ins.Operand, Ctx.Empty);
                }
                foreach (var h in m.Body.ExceptionHandlers)
                    if (h.CatchType != null) h.CatchType = Subst(h.CatchType, Ctx.Empty);
            }
        }

        // ---------------------------------------------------------------- where a type comes from

        // The definition behind a type reference if it is ours to rewrite: a type of the game
        // or of our BCL (also when the game names it as a .NET type). null for everything else.
        private TypeDefinition SourceDefinition(TypeReference t)
        {
            if (t is TypeDefinition td)
                return (td.Module == module || libs.Contains(td.Module)) ? td : null;
            if (t is TypeSpecification || t is GenericParameter)
                return null;
            return bclTypes.TryGetValue(t.FullName, out var def) ? def : null;
        }

        private bool IsFromBcl(TypeDefinition def) => libs.Contains(def.Module);

        // ---------------------------------------------------------------- substitution

        private TypeReference Subst(TypeReference t, Ctx ctx)
        {
            switch (t)
            {
                case null:
                    return null;
                case GenericParameter gp:
                {
                    var args = gp.Type == GenericParameterType.Type ? ctx.TypeArgs : ctx.MethodArgs;
                    return (args != null && gp.Position < args.Length) ? args[gp.Position] : gp;
                }
                case ArrayType at:
                    return at.IsVector ? new ArrayType(Subst(at.ElementType, ctx)) : new ArrayType(Subst(at.ElementType, ctx), at.Rank);
                case ByReferenceType br:
                    return new ByReferenceType(Subst(br.ElementType, ctx));
                case PointerType pt:
                    return new PointerType(Subst(pt.ElementType, ctx));
                case PinnedType pn:
                    return new PinnedType(Subst(pn.ElementType, ctx));
                case RequiredModifierType rm:
                    return new RequiredModifierType(Import(rm.ModifierType), Subst(rm.ElementType, ctx));
                case OptionalModifierType om:
                    return new OptionalModifierType(Import(om.ModifierType), Subst(om.ElementType, ctx));
                case GenericInstanceType git:
                {
                    var args = git.GenericArguments.Select(a => Subst(a, ctx)).ToArray();
                    var def = SourceDefinition(git.ElementType);
                    if (def != null && !args.Any(ContainsGenericParameter))
                        return GetTypeClone(def, args);
                    var result = new GenericInstanceType(Import(git.ElementType));
                    foreach (var a in args) result.GenericArguments.Add(a);
                    return result;
                }
                default:
                {
                    var def = SourceDefinition(t);
                    if (def != null && IsFromBcl(def) && !def.HasGenericParameters)
                        return GetTypeClone(def, NoArgs);
                    return Import(t);
                }
            }
        }

        private TypeReference Import(TypeReference t) =>
            (t == null || t.Module == module || t is GenericParameter) ? t : module.ImportReference(t);

        // Imports a type of a signature that is expressed in terms of generic parameters
        // (!0, !!0); those are encoded by position and stay as they are.
        private TypeReference ImportDeep(TypeReference t)
        {
            switch (t)
            {
                case GenericParameter _: return t;
                case GenericInstanceType git:
                {
                    var r = new GenericInstanceType(Import(git.ElementType));
                    foreach (var a in git.GenericArguments) r.GenericArguments.Add(ImportDeep(a));
                    return r;
                }
                case ArrayType at: return at.IsVector ? new ArrayType(ImportDeep(at.ElementType)) : new ArrayType(ImportDeep(at.ElementType), at.Rank);
                case ByReferenceType br: return new ByReferenceType(ImportDeep(br.ElementType));
                case PointerType pt: return new PointerType(ImportDeep(pt.ElementType));
                case RequiredModifierType rm: return new RequiredModifierType(Import(rm.ModifierType), ImportDeep(rm.ElementType));
                case OptionalModifierType om: return new OptionalModifierType(Import(om.ModifierType), ImportDeep(om.ElementType));
                default: return Import(t);
            }
        }

        private static bool ContainsGenericParameter(TypeReference t)
        {
            switch (t)
            {
                case GenericParameter _: return true;
                case GenericInstanceType git: return git.GenericArguments.Any(ContainsGenericParameter);
                case TypeSpecification ts: return ContainsGenericParameter(ts.ElementType);
                default: return false;
            }
        }

        private object MapOperand(object operand, Ctx ctx)
        {
            switch (operand)
            {
                case TypeReference t: return Subst(t, ctx);
                case FieldReference f: return MapField(f, ctx);
                case MethodReference m: return MapMethod(m, ctx);
                default: return operand;
            }
        }

        private FieldReference MapField(FieldReference fr, Ctx ctx)
        {
            var declaring = Subst(fr.DeclaringType, ctx);
            if (declaring is TypeDefinition clone && cloneArgs.ContainsKey(clone))
            {
                var f = clone.Fields.FirstOrDefault(x => x.Name == fr.Name);
                if (f == null) { Missing.Add($"field  {fr.FullName}"); return fr; }
                return f;
            }
            if (ReferenceEquals(declaring, fr.DeclaringType))
                return fr.Module == module ? fr : module.ImportReference(fr);
            return new FieldReference(fr.Name, ImportDeep(fr.FieldType), declaring);
        }

        private MethodReference MapMethod(MethodReference mr, Ctx ctx)
        {
            var redirected = Redirect(mr);
            if (redirected != null) return MapMethod(redirected, ctx);

            var gim = mr as GenericInstanceMethod;
            var element = gim != null ? gim.ElementMethod : mr;
            var declaringRef = element.DeclaringType;
            var declaringDef = SourceDefinition(declaringRef is GenericInstanceType g ? g.ElementType : declaringRef);
            var declaring = Subst(declaringRef, ctx);
            var methodArgs = gim?.GenericArguments.Select(a => Subst(a, ctx)).ToArray();

            if (declaringDef != null && (methodArgs == null || !methodArgs.Any(ContainsGenericParameter)))
            {
                var md = element as MethodDefinition;
                if (md == null || md.DeclaringType != declaringDef)
                    md = FindMethod(declaringDef, element);
                if (md == null)
                {
                    // Collected, so one run lists every missing member (Run throws at the end).
                    Missing.Add($"member {element.FullName}");
                    return mr.Module == module ? mr : module.ImportReference(mr);
                }

                TypeDefinition target;
                MethodDefinition method;
                if (declaring is TypeDefinition clone && cloneArgs.ContainsKey(clone))
                {
                    target = clone;
                    method = md.HasGenericParameters ? null : EnsureCloneMethod(clone, md);
                }
                else
                {
                    target = md.DeclaringType;
                    method = md.HasGenericParameters ? null : md;
                }

                if (method != null)
                    return method;
                return GetGenericMethodClone(target, md, methodArgs);
            }

            // Defined elsewhere (.NET, mapped by IL2C): keep the signature, which is expressed in
            // terms of the declaring type's own generic parameters, and substitute the instantiation.
            // A parameter of a BCL type (String.Split(char, StringSplitOptions)) is pointed at
            // our copy of it, so IL2C declares the type the call casts to.
            bool bclParameter = element.Parameters.Any(p => !(p.ParameterType is TypeSpecification) && !(p.ParameterType is GenericParameter) &&
                                                            SourceDefinition(p.ParameterType) != null);
            if (ReferenceEquals(declaring, declaringRef) && methodArgs == null && !bclParameter)
                return mr.Module == module ? mr : module.ImportReference(mr);
            // Cecil treats a reference whose declaring type is already imported as imported and
            // would leave return and parameter types pointing into the other module.
            var nr = new MethodReference(element.Name, ImportDeep(element.ReturnType), declaring)
            {
                HasThis = element.HasThis,
                ExplicitThis = element.ExplicitThis,
                CallingConvention = element.CallingConvention,
            };
            foreach (var gp in element.GenericParameters) nr.GenericParameters.Add(new GenericParameter(gp.Name, nr));
            foreach (var p in element.Parameters)
                nr.Parameters.Add(new ParameterDefinition(
                    !(p.ParameterType is TypeSpecification) && !(p.ParameterType is GenericParameter) && SourceDefinition(p.ParameterType) != null
                        ? Subst(p.ParameterType, Ctx.Empty) : ImportDeep(p.ParameterType)));
            if (methodArgs == null) return nr;
            var ngim = new GenericInstanceMethod(nr);
            foreach (var a in methodArgs) ngim.GenericArguments.Add(a);
            return ngim;
        }

        // Finds the method of `def` that a reference (possibly into a .NET assembly) means,
        // by name, generic arity and signature.
        private static MethodDefinition FindMethod(TypeDefinition def, MethodReference mr)
        {
            var sig = Signature(mr);
            return def.Methods.FirstOrDefault(m =>
                m.Name == mr.Name &&
                m.HasThis == mr.HasThis &&
                m.GenericParameters.Count == mr.GenericParameters.Count &&
                m.Parameters.Count == mr.Parameters.Count &&
                Signature(m) == sig);
        }

        private static string Signature(MethodReference m) =>
            SigType(m.ReturnType) + "(" + string.Join(",", m.Parameters.Select(p => SigType(p.ParameterType))) + ")";

        private static string SigType(TypeReference t)
        {
            switch (t)
            {
                case GenericParameter gp: return (gp.Type == GenericParameterType.Method ? "!!" : "!") + gp.Position;
                case GenericInstanceType git: return SigType(git.ElementType) + "<" + string.Join(",", git.GenericArguments.Select(SigType)) + ">";
                case ArrayType at: return SigType(at.ElementType) + "[" + new string(',', at.Rank - 1) + "]";
                case ByReferenceType br: return SigType(br.ElementType) + "&";
                case PointerType pt: return SigType(pt.ElementType) + "*";
                case RequiredModifierType rm: return SigType(rm.ElementType);
                case OptionalModifierType om: return SigType(om.ElementType);
                default: return t.FullName;
            }
        }

        // ---------------------------------------------------------------- copies

        private TypeDefinition GetTypeClone(TypeDefinition def, TypeReference[] args)
        {
            // The module is part of the key: <PrivateImplementationDetails> (array initializer
            // data) exists in every assembly under the same name.
            var key = def.Module.Name + "|" + def.FullName + "<" + string.Join(",", args.Select(a => a.FullName)) + ">";
            if (typeClones.TryGetValue(key, out var existing))
                return existing;

            var attrs = def.Attributes;
            if (def.IsNested)
                attrs = (attrs & ~TypeAttributes.VisibilityMask) | TypeAttributes.Public;
            var name = CloneName(def, args);
            var outer = def;
            while (outer.IsNested) outer = outer.DeclaringType;
            var ns = outer.Namespace;
            // e.g. <PrivateImplementationDetails> exists in several assemblies
            for (int n = 2; module.Types.Any(t => t.Namespace == ns && t.Name == name); n++)
                name = CloneName(def, args) + "$" + n;

            var clone = new TypeDefinition(ns, name, attrs)
            {
                PackingSize = def.PackingSize,
                ClassSize = def.ClassSize,
            };
            module.Types.Add(clone);
            typeClones.Add(key, clone);
            cloneArgs.Add(clone, args);
            if (IsFromBcl(def)) copiedFromBcl.Add(clone);

            var ctx = new Ctx(args, null);
            clone.BaseType = Subst(def.BaseType, ctx);
            foreach (var i in def.Interfaces)
                clone.Interfaces.Add(new InterfaceImplementation(Subst(i.InterfaceType, ctx)));
            foreach (var f in def.Fields)
            {
                var nf = new FieldDefinition(f.Name, f.Attributes, Subst(f.FieldType, ctx));
                if (f.HasConstant) nf.Constant = f.Constant;
                if (f.InitialValue != null && f.InitialValue.Length > 0) nf.InitialValue = f.InitialValue;
                clone.Fields.Add(nf);
            }

            // [Flags]: IL2C names the combinations in Enum.ToString (IL2C fix 66). Other
            // attributes are not needed by the translation and are not copied.
            foreach (var a in def.CustomAttributes)
                if (a.AttributeType.FullName == "System.FlagsAttribute")
                    clone.CustomAttributes.Add(new CustomAttribute(module.ImportReference(a.Constructor)));

            cloneSource.Add(clone, def);

            // Static constructor: always (static initialization of a used type).
            var cctor = def.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
            if (cctor != null) EnsureCloneMethod(clone, cctor);
            // Interfaces keep all their (abstract, bodiless) methods; IL2C needs them for the
            // layout. Whether a class implements the interface depends on calls (see Run).
            if (def.IsInterface)
            {
                foreach (var md in def.Methods.Where(m => !m.HasGenericParameters)) EnsureCloneMethod(clone, md);
                return clone;
            }
            // Virtual methods: when their slot is called somewhere (now or later).
            foreach (var md in def.Methods.Where(m => m.IsVirtual && !m.HasGenericParameters))
            {
                foreach (var slot in CandidateSlots(def, md))
                {
                    if (!candidatesBySlot.TryGetValue(slot, out var list)) candidatesBySlot[slot] = list = new List<(TypeDefinition, MethodDefinition)>();
                    list.Add((clone, md));
                    if (calledSlots.Contains(slot)) EnsureCloneMethod(clone, md);
                }
            }
            // The interfaces a copy implements stay (code may store the copy in a variable of
            // the interface type without calling it yet), so their implementations are needed.
            foreach (var impl in def.Interfaces)
            {
                var itd = ResolveType(impl.InterfaceType);
                if (itd != null)
                    foreach (var im in itd.Methods) RecordSlot(SlotKey(im));
            }
            return clone;
        }

        // The method of a copy that corresponds to `md` of its source, created on first use.
        private MethodDefinition EnsureCloneMethod(TypeDefinition clone, MethodDefinition md)
        {
            if (cloneMethods.TryGetValue((clone, md), out var existing)) return existing;
            var ctx = new Ctx(cloneArgs[clone], null);
            var m = CreateMethodShell(clone, md, md.Name, ctx);
            cloneMethods.Add((clone, md), m);
            foreach (var o in md.Overrides) m.Overrides.Add(MapMethod(o, ctx));
            return m;
        }

        // --- slots ------------------------------------------------------------------------

        private void RecordVirtualCall(Instruction ins)
        {
            if ((ins.OpCode.Code == Code.Callvirt || ins.OpCode.Code == Code.Ldvirtftn) && ins.Operand is MethodReference mr)
            {
                var md = ResolveMethod(mr);
                RecordSlot(md != null ? SlotKey(Root(md)) : ElementName(mr.DeclaringType) + "::" + mr.Name + "/" + mr.Parameters.Count);
            }
        }

        private void RecordSlot(string slot)
        {
            if (!calledSlots.Add(slot)) return;
            var typeName = slot.Substring(0, slot.IndexOf("::"));
            var td = ResolveTypeByName(typeName);
            if (td != null && td.IsInterface)
            {
                // A used interface: every implementation of all its methods is needed.
                activeInterfaces.Add(typeName);
                foreach (var im in td.Methods) RecordSlot(SlotKey(im));
            }
            if (candidatesBySlot.TryGetValue(slot, out var list))
                foreach (var (clone, md) in list.ToList()) EnsureCloneMethod(clone, md);
        }

        // The slots a virtual method of `type` fills: the slot it overrides, and the interface
        // methods it implements (explicitly or by name).
        private IEnumerable<string> CandidateSlots(TypeDefinition type, MethodDefinition md)
        {
            var result = new HashSet<string> { SlotKey(Root(md)) };
            foreach (var o in md.Overrides)
            {
                var od = ResolveMethod(o);
                result.Add(od != null ? SlotKey(Root(od)) : ElementName(o.DeclaringType) + "::" + o.Name + "/" + o.Parameters.Count);
            }
            // Interfaces of the type and of its base classes: an override of a base method that
            // implements an interface method fills that interface slot too.
            for (var t = type; t != null; t = t.BaseType != null ? ResolveType(t.BaseType) : null)
            {
                foreach (var impl in t.Interfaces)
                {
                    var itd = ResolveType(impl.InterfaceType);
                    if (itd == null) continue;
                    foreach (var im in AllInterfaceMethods(itd).Where(x => x.Name == md.Name && x.Parameters.Count == md.Parameters.Count))
                        result.Add(SlotKey(im));
                }
            }
            return result;
        }

        // The methods of an interface and of the interfaces it extends.
        private IEnumerable<MethodDefinition> AllInterfaceMethods(TypeDefinition itd)
        {
            foreach (var m in itd.Methods) yield return m;
            foreach (var b in itd.Interfaces)
            {
                var bd = ResolveType(b.InterfaceType);
                if (bd != null)
                    foreach (var m in AllInterfaceMethods(bd)) yield return m;
            }
        }

        private static string SlotKey(MethodDefinition md) => md.DeclaringType.FullName + "::" + md.Name + "/" + md.Parameters.Count;

        // The method that introduced the slot `md` fills (walks overrides up the base types).
        private MethodDefinition Root(MethodDefinition md)
        {
            while (md.IsVirtual && !md.IsNewSlot && !md.DeclaringType.IsInterface)
            {
                MethodDefinition found = null;
                var bt = md.DeclaringType.BaseType;
                while (bt != null && found == null)
                {
                    var bd = ResolveType(bt);
                    if (bd == null) break;
                    found = bd.Methods.FirstOrDefault(x => x.IsVirtual && x.Name == md.Name && x.Parameters.Count == md.Parameters.Count);
                    bt = bd.BaseType;
                }
                if (found == null || found == md) break;
                md = found;
            }
            return md;
        }

        private MethodDefinition ResolveMethod(MethodReference mr)
        {
            var element = mr is GenericInstanceMethod g ? g.ElementMethod : mr;
            var declaring = element.DeclaringType is GenericInstanceType git ? git.ElementType : element.DeclaringType;
            var def = SourceDefinition(declaring);
            if (def != null)
                return element is MethodDefinition emd && emd.DeclaringType == def ? emd : FindMethod(def, element);
            try { return element.Resolve(); } catch (AssemblyResolutionException) { return null; }
        }

        private TypeDefinition ResolveType(TypeReference t)
        {
            var e = t is GenericInstanceType git ? git.ElementType : t;
            var def = SourceDefinition(e);
            if (def != null) return def;
            if (e is TypeSpecification || e is GenericParameter) return null;
            try { return e.Resolve(); } catch (AssemblyResolutionException) { return null; }
        }

        private TypeDefinition ResolveTypeByName(string fullName)
        {
            if (bclTypes.TryGetValue(fullName, out var lib)) return lib;
            var own = AllTypes(module).FirstOrDefault(t => t.FullName == fullName);
            if (own != null) return own;
            try { return module.TypeSystem.Object.Resolve()?.Module.GetType(fullName); } catch (AssemblyResolutionException) { return null; }
        }

        private static string ElementName(TypeReference t) =>
            (t is GenericInstanceType git ? git.ElementType : t).FullName;

        // Names of copies: List<int> becomes "List(Int32)", Dictionary<K,V>.Entry becomes
        // "Dictionary(String,Int32)+Entry". IL2C uses the names for file names, so no < > here.
        private static string CloneName(TypeDefinition def, TypeReference[] args)
        {
            var own = def.Name.Split('`')[0];
            if (!def.IsNested)
                return args.Length == 0 ? def.Name : own + ArgList(args);
            // Nested types repeat the generic parameters of their declaring types.
            var outerArity = def.DeclaringType.GenericParameters.Count;
            var outerName = CloneName(def.DeclaringType, args.Take(outerArity).ToArray());
            var ownArgs = args.Skip(outerArity).ToArray();
            // '+' as in the CLR's own names: IL2C reads '.' as a namespace separator.
            return outerName + "+" + (ownArgs.Length == 0 ? own : own + ArgList(ownArgs));
        }

        private static string ArgList(TypeReference[] args) =>
            "(" + string.Join(",", args.Select(ShortName)) + ")";

        private MethodDefinition GetGenericMethodClone(TypeDefinition target, MethodDefinition md, TypeReference[] methodArgs)
        {
            var key = target.FullName + "::" + md.FullName + "<" + string.Join(",", methodArgs.Select(a => a.FullName)) + ">";
            if (genericMethodClones.TryGetValue(key, out var existing))
                return existing;

            cloneArgs.TryGetValue(target, out var typeArgs);
            var ctx = new Ctx(typeArgs, methodArgs);
            var name = md.Name + ArgList(methodArgs);
            var intrinsic = Intrinsics.IsIntrinsic(md) && methodArgs.Length == 1;
            var m = CreateMethodShell(target, md, name, ctx, queueBody: !intrinsic);
            genericMethodClones.Add(key, m);
            if (intrinsic && !Intrinsics.TryGenerate(md, m, methodArgs[0], module))
                pendingBodies.Enqueue((md, m, ctx));
            return m;
        }

        private MethodDefinition CreateMethodShell(TypeDefinition target, MethodDefinition src, string name, Ctx ctx, bool queueBody = true)
        {
            var m = new MethodDefinition(name, src.Attributes, module.TypeSystem.Void)
            {
                ImplAttributes = src.ImplAttributes,
                SemanticsAttributes = src.SemanticsAttributes,
                HasThis = src.HasThis,
                ExplicitThis = src.ExplicitThis,
                CallingConvention = src.CallingConvention == MethodCallingConvention.Generic
                    ? MethodCallingConvention.Default : src.CallingConvention,
            };
            target.Methods.Add(m);
            m.ReturnType = Subst(src.ReturnType, ctx);
            foreach (var p in src.Parameters)
                m.Parameters.Add(new ParameterDefinition(p.Name, p.Attributes, Subst(p.ParameterType, ctx)));
            if (src.HasPInvokeInfo)
            {
                // The module reference ("__Internal") must belong to the output module.
                var moduleName = src.PInvokeInfo.Module.Name;
                var moduleRef = module.ModuleReferences.FirstOrDefault(r => r.Name == moduleName);
                if (moduleRef == null) module.ModuleReferences.Add(moduleRef = new ModuleReference(moduleName));
                m.PInvokeInfo = new PInvokeInfo(src.PInvokeInfo.Attributes, src.PInvokeInfo.EntryPoint, moduleRef);
            }
            if (src.HasBody && queueBody) pendingBodies.Enqueue((src, m, ctx));
            return m;
        }

        private void CloneBody(MethodDefinition src, MethodDefinition dst, Ctx ctx)
        {
            var sb = src.Body;
            var db = dst.Body; // created on first access
            db.InitLocals = sb.InitLocals;
            db.MaxStackSize = sb.MaxStackSize;
            foreach (var v in sb.Variables)
                db.Variables.Add(new VariableDefinition(Subst(v.VariableType, ctx)));

            var map = new Dictionary<Instruction, Instruction>();
            foreach (var ins in sb.Instructions)
            {
                var n = Instruction.Create(OpCodes.Nop);
                n.OpCode = ins.OpCode;
                n.Operand = ins.Operand;
                map.Add(ins, n);
                db.Instructions.Add(n);
            }
            foreach (var n in db.Instructions)
            {
                switch (n.Operand)
                {
                    case Instruction target: n.Operand = map[target]; break;
                    case Instruction[] targets: n.Operand = targets.Select(t => map[t]).ToArray(); break;
                    case VariableDefinition v: n.Operand = db.Variables[v.Index]; break;
                    case ParameterDefinition p:
                        n.Operand = p == sb.ThisParameter ? db.ThisParameter : dst.Parameters[p.Index];
                        break;
                    default:
                        RecordVirtualCall(n);
                        n.Operand = MapOperand(n.Operand, ctx);
                        break;
                }
            }
            foreach (var h in sb.ExceptionHandlers)
            {
                db.ExceptionHandlers.Add(new ExceptionHandler(h.HandlerType)
                {
                    TryStart = Map(map, h.TryStart),
                    TryEnd = Map(map, h.TryEnd),
                    HandlerStart = Map(map, h.HandlerStart),
                    HandlerEnd = Map(map, h.HandlerEnd),
                    FilterStart = Map(map, h.FilterStart),
                    CatchType = Subst(h.CatchType, ctx),
                });
            }
            // The source lines (sequence points of the PDB), for IL2C's #line directives
            // (make ... DEBUG_LINES=1): a copied method keeps the lines of the one it was made from.
            if (src.DebugInformation.HasSequencePoints)
            {
                var at = new Dictionary<int, Instruction>();
                foreach (var ins in sb.Instructions)
                    if (!at.ContainsKey(ins.Offset)) at.Add(ins.Offset, map[ins]);
                foreach (var sp in src.DebugInformation.SequencePoints)
                {
                    if (!at.TryGetValue(sp.Offset, out var first)) continue;
                    dst.DebugInformation.SequencePoints.Add(new SequencePoint(first, sp.Document)
                    {
                        StartLine = sp.StartLine, StartColumn = sp.StartColumn,
                        EndLine = sp.EndLine, EndColumn = sp.EndColumn,
                    });
                }
            }
        }

        private static Instruction Map(Dictionary<Instruction, Instruction> map, Instruction i) =>
            i == null ? null : map[i];

        // ---------------------------------------------------------------- helpers

        private static string ShortName(TypeReference t)
        {
            switch (t)
            {
                case ArrayType at: return ShortName(at.ElementType) + "[]";
                case GenericInstanceType git:
                    return git.ElementType.Name.Split('`')[0] + ArgList(git.GenericArguments.ToArray());
                default: return t.Name;
            }
        }

        private static bool IsInsideGenericType(TypeDefinition t)
        {
            for (var d = t.DeclaringType; d != null; d = d.DeclaringType)
                if (d.HasGenericParameters) return true;
            return false;
        }

        private static IEnumerable<TypeDefinition> AllTypes(ModuleDefinition module)
        {
            var stack = new Stack<TypeDefinition>(module.Types);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                yield return t;
                foreach (var n in t.NestedTypes) stack.Push(n);
            }
        }
    }

    internal sealed class LinkException : Exception
    {
        public LinkException(string message) : base(message) { }
    }
}
