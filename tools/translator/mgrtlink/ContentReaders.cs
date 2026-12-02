// Content type readers for the game's XNB content (framework/xna/Content/ContentReader.cs).
//
// An XNB names the readers of its objects ("Microsoft.Xna.Framework.Content.ListReader`1[[
// Microsoft.Xna.Framework.Matrix]]", "...ReflectiveReader`1[[SkinnedModel.SkinningData]]"); the
// runtime has no reflection to create them from the names. xnapipe lists the names the game's
// content uses (--readers-out); this pass adds Mgrt.ContentReaders, a MgrtContentReaderFactory
// whose Create(name) makes each of them, and sets ContentTypeReaderManager.Factory at the start
// of Mgrt.Entry.Run:
//
//   built-in readers (Int32Reader, MatrixReader, ...)   the framework's class of that name
//   ListReader`1, ArrayReader`1, DictionaryReader`2     the framework's generic class, told
//                                                       whether the elements are value types
//   NullableReader`1                                    the framework's generic class
//   EnumReader`1                                        a class made here: the value as Int32
//   a game's own reader (LevelGame.LevelReader)         that class, by its parameterless constructor
//   ReflectiveReader`1[[T]]                             a class made here: T's members in the
//                                                       order and with the rules of MonoGame's
//                                                       ReflectiveWriter (base type first, then
//                                                       properties, then fields; public ones, or
//                                                       [ContentSerializer] ones of any access;
//                                                       not [ContentSerializerIgnore]); value
//                                                       types read raw, the rest with a type id
//
// Runs before dead-code removal, so the private setters the readers call stay.

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Mgrt.Link
{
    internal sealed class ContentReaders
    {
        private const string ContentNs = "Microsoft.Xna.Framework.Content";
        private readonly ModuleDefinition module;
        private readonly List<ModuleDefinition> libs;
        private readonly TypeDefinition factory;
        private readonly Dictionary<string, TypeDefinition> generated = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
        private TypeDefinition readerBase, contentReader;

        private ContentReaders(ModuleDefinition module, IEnumerable<ModuleDefinition> libs)
        {
            this.module = module;
            this.libs = libs.ToList();
            factory = new TypeDefinition("Mgrt", "ContentReaders",
                TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, module.TypeSystem.Object);
        }

        public static void Add(ModuleDefinition module, IEnumerable<ModuleDefinition> libs, IList<string> names)
        {
            if (names.Count > 0) new ContentReaders(module, libs).Run(names);
            StripSerializerAttributes(module);
        }

        // [ContentSerializer] and its kin only steer this pass; they go, so the game keeps no
        // reference to the framework's attribute types.
        public static void StripSerializerAttributes(ModuleDefinition module)
        {
            foreach (var type in module.GetTypes())
            {
                Strip(type);
                foreach (var p in type.Properties) Strip(p);
                foreach (var f in type.Fields) Strip(f);
            }
        }

        private static void Strip(ICustomAttributeProvider p)
        {
            if (!p.HasCustomAttributes) return;
            for (int i = p.CustomAttributes.Count - 1; i >= 0; i--)
                if (p.CustomAttributes[i].AttributeType.FullName.StartsWith(ContentNs + ".ContentSerializer", StringComparison.Ordinal))
                    p.CustomAttributes.RemoveAt(i);
        }

        private TypeDefinition FrameworkType(string fullName)
        {
            foreach (var m in new[] { module }.Concat(libs))
            {
                var t = m.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        private TypeReference Import(TypeReference t) => t.Module == module ? t : module.ImportReference(t);
        private MethodReference Import(MethodReference m) => m.Module == module ? m : module.ImportReference(m);
        private FieldReference Import(FieldReference f) => f.Module == module ? f : module.ImportReference(f);

        private void Run(IList<string> names)
        {
            var factoryBase = FrameworkType(ContentNs + ".MgrtContentReaderFactory")
                ?? throw new LinkException("content readers: the framework has no MgrtContentReaderFactory");
            var manager = FrameworkType(ContentNs + ".ContentTypeReaderManager");
            readerBase = FrameworkType(ContentNs + ".ContentTypeReader`1");
            contentReader = FrameworkType(ContentNs + ".ContentReader");
            factory.BaseType = Import(factoryBase);
            module.Types.Add(factory);

            // .ctor
            var ctor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig |
                MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
            var cil = ctor.Body.GetILProcessor();
            cil.Emit(OpCodes.Ldarg_0);
            cil.Emit(OpCodes.Call, Import(factoryBase.Methods.First(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0)));
            cil.Emit(OpCodes.Ret);
            factory.Methods.Add(ctor);

            // Create(string): one comparison per name
            var baseCreate = factoryBase.Methods.First(m => m.Name == "Create");
            var create = new MethodDefinition("Create", MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig,
                Import(baseCreate.ReturnType));
            create.Parameters.Add(new ParameterDefinition("name", ParameterAttributes.None, module.TypeSystem.String));
            var il = create.Body.GetILProcessor();
            var equals = new MethodReference("op_Equality", module.TypeSystem.Boolean, module.TypeSystem.String) { HasThis = false };
            equals.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
            equals.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
            foreach (var name in names)
            {
                var next = Instruction.Create(OpCodes.Nop);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldstr, name);
                il.Emit(OpCodes.Call, equals);
                il.Emit(OpCodes.Brfalse, next);
                EmitReader(il, name);
                il.Emit(OpCodes.Ret);
                il.Append(next);
            }
            il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Ret);
            factory.Methods.Add(create);

            // Mgrt.Entry.Run starts with ContentTypeReaderManager.Factory = new Mgrt.ContentReaders()
            var run = module.GetType("Mgrt.Entry")?.Methods.FirstOrDefault(m => m.Name == "Run");
            if (run != null && manager != null)
            {
                var field = Import((FieldReference)manager.Fields.First(f => f.Name == "Factory"));
                var first = run.Body.Instructions[0];
                var rp = run.Body.GetILProcessor();
                rp.InsertBefore(first, rp.Create(OpCodes.Newobj, ctor));
                rp.InsertBefore(first, rp.Create(OpCodes.Stsfld, field));
            }
        }

        // --- names -----------------------------------------------------------------------------

        // "A.B`2[[C],[D`1[[E]]]]" -> ("A.B`2", ["C", "D`1[[E]]"])
        private static (string def, List<string> args) Split(string name)
        {
            int open = name.IndexOf('[');
            if (open < 0) return (name, new List<string>());
            var args = new List<string>();
            int depth = 0, start = -1;
            for (int i = open; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '[')
                {
                    depth++;
                    if (depth == 2) start = i + 1;
                }
                else if (c == ']')
                {
                    if (depth == 2) args.Add(name.Substring(start, i - start));
                    depth--;
                }
            }
            return (name.Substring(0, open), args);
        }

        private TypeReference ResolveType(string name)
        {
            var (def, args) = Split(name);
            switch (def)
            {
                case "System.Boolean": return module.TypeSystem.Boolean;
                case "System.Byte": return module.TypeSystem.Byte;
                case "System.SByte": return module.TypeSystem.SByte;
                case "System.Char": return module.TypeSystem.Char;
                case "System.Int16": return module.TypeSystem.Int16;
                case "System.UInt16": return module.TypeSystem.UInt16;
                case "System.Int32": return module.TypeSystem.Int32;
                case "System.UInt32": return module.TypeSystem.UInt32;
                case "System.Int64": return module.TypeSystem.Int64;
                case "System.UInt64": return module.TypeSystem.UInt64;
                case "System.Single": return module.TypeSystem.Single;
                case "System.Double": return module.TypeSystem.Double;
                case "System.String": return module.TypeSystem.String;
                case "System.Object": return module.TypeSystem.Object;
            }
            if (def.EndsWith("[]")) return ResolveType(def.Substring(0, def.Length - 2)).MakeArrayType();
            var type = FrameworkType(def.Replace('+', '/'))
                ?? throw new LinkException("content readers: no type " + def + " (named by the content's XNB)");
            var reference = Import(type);
            if (args.Count == 0) return reference;
            return reference.MakeGenericInstanceType(args.Select(ResolveType).ToArray());
        }

        private static bool IsValueType(TypeReference t)
        {
            if (t.IsValueType) return true;
            if (t is GenericInstanceType) return false;
            var d = t.Resolve();
            return d != null && d.IsValueType;
        }

        // --- making a reader ---------------------------------------------------------------------

        private void EmitReader(ILProcessor il, string name)
        {
            var (def, args) = Split(name);
            switch (def)
            {
                case ContentNs + ".ListReader`1":
                case ContentNs + ".ArrayReader`1":
                case ContentNs + ".DictionaryReader`2":
                case ContentNs + ".NullableReader`1":
                {
                    var generic = FrameworkType(def) ?? throw new LinkException("content readers: the framework has no " + def);
                    var argTypes = args.Select(ResolveType).ToArray();
                    var instance = Import(generic).MakeGenericInstanceType(argTypes);
                    var ctorDef = generic.Methods.First(m => m.IsConstructor && !m.IsStatic);
                    foreach (var p in ctorDef.Parameters)   // bool per type argument: is it a value type
                        il.Emit(IsValueType(argTypes[ctorDef.Parameters.IndexOf(p)]) ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    il.Emit(OpCodes.Newobj, OnInstance(Import(ctorDef), instance));
                    return;
                }
                case ContentNs + ".ReflectiveReader`1":
                    il.Emit(OpCodes.Newobj, Generated(name, () => MakeReflective(ResolveType(args[0]))).Methods.First(m => m.IsConstructor));
                    return;
                case ContentNs + ".EnumReader`1":
                    il.Emit(OpCodes.Newobj, Generated(name, () => MakeEnum(ResolveType(args[0]))).Methods.First(m => m.IsConstructor));
                    return;
            }
            var builtIn = args.Count == 0 ? FrameworkType(def) : null;
            if (builtIn == null)
                throw new LinkException("content readers: no reader " + name + " (neither built in nor a class of the game)");
            il.Emit(OpCodes.Newobj, Import(builtIn.Methods.First(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0)));
        }

        private TypeDefinition Generated(string name, Func<TypeDefinition> make)
        {
            if (!generated.TryGetValue(name, out var t))
            {
                t = make();
                generated[name] = t;
            }
            return t;
        }

        private static MethodReference OnInstance(MethodReference m, GenericInstanceType declaring)
        {
            var r = new MethodReference(m.Name, m.ReturnType, declaring)
            {
                HasThis = m.HasThis, ExplicitThis = m.ExplicitThis, CallingConvention = m.CallingConvention,
            };
            foreach (var p in m.Parameters) r.Parameters.Add(new ParameterDefinition(p.ParameterType));
            foreach (var gp in m.GenericParameters) r.GenericParameters.Add(new GenericParameter(gp.Name, r));
            return r;
        }

        // class Mgrt.Readers.<Name> : ContentTypeReader<T>, with .ctor and an empty Read(input, existing)
        private (TypeDefinition type, MethodDefinition read, GenericInstanceType baseType) ReaderClass(TypeReference target, string prefix)
        {
            var baseType = Import(readerBase).MakeGenericInstanceType(target);
            // top-level (IL2C orders the headers of nested types badly)
            var type = new TypeDefinition("Mgrt.Readers", prefix + generated.Count,
                TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, baseType);
            module.Types.Add(type);
            var ctor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig |
                MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
            var cil = ctor.Body.GetILProcessor();
            cil.Emit(OpCodes.Ldarg_0);
            cil.Emit(OpCodes.Call, OnInstance(Import(readerBase.Methods.First(m => m.IsConstructor && !m.IsStatic)), baseType));
            cil.Emit(OpCodes.Ret);
            type.Methods.Add(ctor);
            var read = new MethodDefinition("Read", MethodAttributes.FamORAssem | MethodAttributes.Virtual | MethodAttributes.HideBySig, target);
            read.Parameters.Add(new ParameterDefinition("input", ParameterAttributes.None, Import(contentReader)));
            read.Parameters.Add(new ParameterDefinition("existingInstance", ParameterAttributes.None, target));
            type.Methods.Add(read);
            return (type, read, baseType);
        }

        private TypeDefinition MakeEnum(TypeReference target)
        {
            var (type, read, _) = ReaderClass(target, "EnumReader_");
            var il = read.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_1);
            var binaryReader = FrameworkType("System.IO.BinaryReader") ?? throw new LinkException("content readers: no BinaryReader");
            il.Emit(OpCodes.Callvirt, Import(binaryReader.Methods.First(m => m.Name == "ReadInt32" && m.Parameters.Count == 0)));
            il.Emit(OpCodes.Ret);
            return type;
        }

        private TypeDefinition MakeReflective(TypeReference target)
        {
            var targetDef = target.Resolve() ?? throw new LinkException("content readers: cannot resolve " + target.FullName);
            var (type, read, _) = ReaderClass(target, "ReflectiveReader_");
            var il = read.Body.GetILProcessor();
            var obj = new VariableDefinition(target);
            read.Body.Variables.Add(obj);
            read.Body.InitLocals = true;
            bool valueType = targetDef.IsValueType;
            if (!valueType)
            {
                // existing ?? new T() (any parameterless constructor, as reflection would)
                var made = Instruction.Create(OpCodes.Nop);
                var defaultCtor = targetDef.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0)
                    ?? throw new LinkException("content readers: " + target.FullName + " has no parameterless constructor");
                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Stloc, obj);
                il.Emit(OpCodes.Ldloc, obj);
                il.Emit(OpCodes.Brtrue, made);
                il.Emit(OpCodes.Newobj, Import(defaultCtor));
                il.Emit(OpCodes.Stloc, obj);
                il.Append(made);
            }
            else
            {
                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Stloc, obj);
            }
            var chain = new List<TypeDefinition>();
            for (var t = targetDef; t != null && t.FullName != "System.Object" && t.FullName != "System.ValueType"; t = t.BaseType?.Resolve())
                chain.Insert(0, t);
            foreach (var t in chain)
                EmitMembers(il, t, obj, valueType);
            il.Emit(OpCodes.Ldloc, obj);
            il.Emit(OpCodes.Ret);
            return type;
        }

        private static CustomAttribute Attribute(ICustomAttributeProvider p, string name) =>
            p.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == ContentNs + "." + name);

        private void EmitMembers(ILProcessor il, TypeDefinition t, VariableDefinition obj, bool valueType)
        {
            foreach (var property in t.Properties)
            {
                if (property.HasParameters || property.GetMethod == null || property.GetMethod.IsStatic) continue;
                if (Attribute(property, "ContentSerializerIgnoreAttribute") != null) continue;
                var attr = Attribute(property, "ContentSerializerAttribute");
                if (property.SetMethod == null) continue;
                if (attr == null && (!property.GetMethod.IsPublic || !property.SetMethod.IsPublic)) continue;
                CheckShared(attr, t, property.Name);
                il.Emit(valueType ? OpCodes.Ldloca : OpCodes.Ldloc, obj);
                EmitRead(il, property.PropertyType);
                il.Emit(valueType ? OpCodes.Call : OpCodes.Callvirt, Import(property.SetMethod));
            }
            foreach (var field in t.Fields)
            {
                if (field.IsStatic || field.IsLiteral || field.Name.Contains("k__BackingField")) continue;
                if (Attribute(field, "ContentSerializerIgnoreAttribute") != null) continue;
                var attr = Attribute(field, "ContentSerializerAttribute");
                if (attr == null && (!field.IsPublic || field.IsInitOnly)) continue;
                CheckShared(attr, t, field.Name);
                il.Emit(valueType ? OpCodes.Ldloca : OpCodes.Ldloc, obj);
                EmitRead(il, field.FieldType);
                il.Emit(OpCodes.Stfld, Import((FieldReference)field));
            }
        }

        private static void CheckShared(CustomAttribute attr, TypeDefinition t, string member)
        {
            if (attr != null && attr.Properties.Any(p => p.Name == "SharedResource" && p.Argument.Value is bool b && b))
                throw new LinkException("content readers: shared resources are not supported yet (" + t.FullName + "." + member + ")");
        }

        // input.ReadRawObject<M>() for value types, input.ReadObject<M>() otherwise
        private void EmitRead(ILProcessor il, TypeReference memberType)
        {
            var name = IsValueType(memberType) ? "ReadRawObject" : "ReadObject";
            var method = contentReader.Methods.First(m => m.Name == name && m.HasGenericParameters && m.Parameters.Count == 0);
            var call = new GenericInstanceMethod(Import(method));
            call.GenericArguments.Add(Import(memberType));
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Callvirt, call);
        }
    }
}
