////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using IL2C.Metadata;

namespace IL2C.Writers
{
    internal static class TypeDependency
    {
        private sealed class Context
        {
            private readonly Dictionary<ITypeInformation, HashSet<ITypeInformation>> dependTypeCache =
                new Dictionary<ITypeInformation, HashSet<ITypeInformation>>();
            private readonly Dictionary<(ITypeInformation, ITypeInformation), bool> isDependCache =
                new Dictionary<(ITypeInformation, ITypeInformation), bool>();
            private readonly HashSet<IAssemblyInformation> regions;

            public Context(IEnumerable<IAssemblyInformation> regions) =>
                this.regions = new HashSet<IAssemblyInformation>(regions);

            private ISet<ITypeInformation> GetDependentTypes(ITypeInformation type, bool onlyPublic)
            {
                if (!dependTypeCache.TryGetValue(type, out var results))
                {
                    results = new HashSet<ITypeInformation>();
                    dependTypeCache.Add(type, results);

                    var methods = type.DeclaredMethods.
                        Where(t => !onlyPublic || t.IsPublic).
                        ToArray();

                    foreach (var t in
                        new[] { type, type.BaseType }.
                        Concat(type.InterfaceTypes.
                            Where(t => !onlyPublic || t.IsPublic)).
                        Concat(type.NestedTypes.
                            Where(t => !onlyPublic || t.IsPublic)).
                        Concat(type.Fields.
                            Where(t => !onlyPublic || t.IsPublic).
                            Select(field => field.FieldType)).
                        Concat(methods.
                            Select(method => method.ReturnType)).
                        Concat(methods.
                            SelectMany(method => method.Parameters.Select(parameter => parameter.TargetType))).
                        // MonoGame Homebrew Toolkit: method bodies only of translated types (onlyPublic is
                        // set for external ones). Reading .NET 8's bodies failed on function
                        // pointer types, and they are never translated anyway.
                        Concat(onlyPublic ? Enumerable.Empty<ITypeInformation>() : methods.
                            SelectMany(method => method.CodeStream?.Select(ci => ci.Operand).
                                OfType<ITypeInformation>() ??
                                Enumerable.Empty<ITypeInformation>())).
                        Where(t => t != null).
                        Select(MetadataUtilities.UnwrapCoveredType).
                        Distinct())
                    {
                        results.Add(t);
                    }
                }

                return results;
            }

            public bool IsDepend(ITypeInformation to, ITypeInformation from)
            {
                if (!isDependCache.TryGetValue((to, from), out var result))
                {
                    // Calculate dependency only public members if refer to external assemblies.
                    var fromInRegion = regions.Contains(from.DeclaringModule.DeclaringAssembly);
                    var fromTypes = GetDependentTypes(from, !fromInRegion);
                    result = fromTypes.Contains(to);

                    isDependCache.Add((to, from), result);
                }

                return result;
            }
        }

        // MonoGame Homebrew Toolkit fix: a real topological order. Upstream inserted each type next to
        // the last one it depended on, which misses transitive dependencies (Texture2D came
        // before Texture, whose vtable typedef it uses). In a header a type needs before it:
        // its base type (vtable typedef, layout) and the value types of its instance fields
        // (layout). These cannot form cycles; everything else is reached through pointers and
        // forward declarations. Otherwise the input order is kept.
        public static IEnumerable<ITypeInformation> OrderByDependant(
            this IEnumerable<ITypeInformation> types,
            IEnumerable<IAssemblyInformation> regions)
        {
            var input = types.Select(MetadataUtilities.UnwrapCoveredType).Distinct().ToList();
            var inSet = new HashSet<ITypeInformation>(input);
            var done = new HashSet<ITypeInformation>();
            var result = new List<ITypeInformation>();

            void Visit(ITypeInformation t)
            {
                if (t == null || !inSet.Contains(t) || !done.Add(t)) return;
                if (t.BaseType != null) Visit(MetadataUtilities.UnwrapCoveredType(t.BaseType));
                if (!t.IsEnum)
                {
                    foreach (var f in t.Fields.Where(f => !f.IsStatic && f.FieldType.IsValueType))
                        Visit(MetadataUtilities.UnwrapCoveredType(f.FieldType));
                }
                result.Add(t);
            }

            foreach (var t in input) Visit(t);
            return result;
        }

        public static IEnumerable<ITypeInformation> OrderByDependant(
            this IEnumerable<ITypeInformation> types,
            params IAssemblyInformation[] regions)
        {
            return types.OrderByDependant((IEnumerable<IAssemblyInformation>)regions);
        }
    }
}
