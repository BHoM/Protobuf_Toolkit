/*
 * This file is part of the Buildings and Habitats object Model (BHoM)
 * Copyright (c) 2015 - 2026, the respective contributors. All rights reserved.
 *
 * Each contributor holds copyright over their respective contributions.
 * The project versioning (Git) records all such contribution source information.
 *
 *
 * The BHoM is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Lesser General Public License as published by
 * the Free Software Foundation, either version 3.0 of the License, or
 * (at your option) any later version.
 *
 * The BHoM is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Lesser General Public License for more details.
 *
 * You should have received a copy of the GNU Lesser General Public License
 * along with this code. If not, see <https://www.gnu.org/licenses/lgpl-3.0.html>.
 */

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using BH.oM.Adapters.Protobuf;
using BH.oM.Base;

namespace BH.Engine.Adapters.Protobuf.Objects
{
    [Description("Walks the oM types by reflection and writes .proto files, mirroring the approach of the JSONSchema_Toolkit. - Concrete classes and enums are the roots. Interfaces and abstract classes are only emitted when a property uses them. - Inheritance is flattened: each message holds all public properties, inherited ones included. - Interfaces and abstract classes become union messages with a oneof over their implementations. - Each type is written to a file of its own, in one folder and package per namespace (or per assembly if ProtoConfig.SplitByNamespace is false, or per ProtoFileGroup),   e.g. bhom/structure/elements/bar.proto in package bhom.structure.elements. Types referencing each other in a cycle share a file, named after their interface.   Unions are resolved per assembly: unions whose implementations live in other assemblies   would create circular imports, so they are defined on the consumer side, given an 'Any other' slot, or skipped.   ProtoConfig.OpenUnionTypes are always google.protobuf.Any (with the any_of option naming the interface), and   ProtoConfig.ClosedUnionTypes are always the union of their own file, without an 'other' slot. - Field numbers come from the registry in the ProtoSchemaMap and are never changed once assigned.")]
    public class ProtoGenerator
    {
        /***************************************************/
        /**** Private Classes                           ****/
        /***************************************************/

        private class FileBuilder
        {
            public string Key = ""; // The unit the file is written for, or the first unit of the reference cycle sharing the file.
            public string Module = ""; // The assembly, or ProtoFileGroup, the file belongs to. Unions are resolved per module.
            public string PackageKey = "";
            public string Package = "";
            public string Path = "";
            public SortedDictionary<string, string> Definitions = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public SortedDictionary<string, string> Wrappers = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public SortedSet<string> Imports = new SortedSet<string>(StringComparer.Ordinal);
            public SortedSet<string> Assemblies = new SortedSet<string>(StringComparer.Ordinal);
        }

        private class SkipPropertyException : Exception
        {
            public Type UnionType { get; }
            public SkipPropertyException(Type unionType) { UnionType = unionType; }
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        private readonly List<Assembly> m_Assemblies;
        private readonly ProtoConfig m_Config;
        private Dictionary<string, Dictionary<string, int>> m_Registry;
        private readonly List<Type> m_AllTypes;
        private readonly Queue<Type> m_ToDo = new Queue<Type>();
        private readonly HashSet<Type> m_Seen = new HashSet<Type>();
        private readonly Dictionary<Type, string> m_Names = new Dictionary<Type, string>();
        private readonly Dictionary<string, FileBuilder> m_Files = new Dictionary<string, FileBuilder>();
        private readonly Dictionary<Type, List<Type>> m_Subtypes = new Dictionary<Type, List<Type>>();
        private readonly Dictionary<string, HashSet<string>> m_ClashingNames = new Dictionary<string, HashSet<string>>();
        private readonly Dictionary<string, string> m_ConsumerUnions = new Dictionary<string, string>(); // Consumer union unit -> message name.
        private readonly List<PropertyResolution> m_Resolutions = new List<PropertyResolution>();
        private Dictionary<string, HashSet<string>> m_FileDependencies;
        private readonly HashSet<(string, string)> m_FileEdges = new HashSet<(string, string)>(); // Imports between file keys.

        // A unit is one definition written to its own file: a type ("T|<full name>"), a helper message ("H|<package key>|<name>")
        // or a consumer side union ("C|<package key>|<interface full name>"). Units referencing each other in a cycle share a file.
        private readonly Dictionary<string, string> m_UnitGroups = new Dictionary<string, string>(); // Unit -> first unit of its reference cycle.
        private readonly Dictionary<string, string> m_GroupPackages = new Dictionary<string, string>(); // Cycle of units from several packages -> their common parent package.
        private readonly Dictionary<string, string> m_UnitPackages = new Dictionary<string, string>(); // Unit -> package key of its namespace.
        private readonly Dictionary<string, string> m_UnitStems = new Dictionary<string, string>(); // Unit -> file name, without folder and extension.
        private readonly HashSet<string> m_UnionUnits = new HashSet<string>();
        private readonly Dictionary<string, (string Package, string Folder)> m_PackageNames = new Dictionary<string, (string, string)>();
        private readonly Dictionary<string, HashSet<string>> m_PackageUsedNames = new Dictionary<string, HashSet<string>>();
        private readonly HashSet<string> m_Paths = new HashSet<string>();
        private string m_CurrentUnitPackage; // Package key of the namespace of the definition being generated: helper messages go there.
        private FileBuilder m_Current;
        private Type m_CurrentOwner;
        private PropertyInfo m_CurrentProperty;
        private string m_CurrentAnyOf; // Interface of the google.protobuf.Any field being generated, written as the any_of option.

        /***************************************************/
        /**** Constructors                              ****/
        /***************************************************/

        public ProtoGenerator(List<Assembly> assemblies, ProtoConfig config, Dictionary<string, Dictionary<string, int>> existingNumbers)
        {
            m_Assemblies = assemblies;
            m_Config = config;

            // Only the field numbers carry over from the previous schema: everything else is regenerated.
            m_Registry = new Dictionary<string, Dictionary<string, int>>();
            if (existingNumbers != null)
                foreach (KeyValuePair<string, Dictionary<string, int>> kvp in existingNumbers)
                    m_Registry[kvp.Key] = new Dictionary<string, int>(kvp.Value);

            m_AllTypes = assemblies.SelectMany(SafeTypes)
                .Where(t => ProtoTypes.IsOmType(t) && !t.ContainsGenericParameters && !IsExcluded(t))
                .ToList();

            FindClashingNames();
        }

        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        public ProtoGenerationResult Generate()
        {
            // A first pass with one file per definition finds the references between them.
            // Definitions referencing each other in a cycle then share a file, and the definitions are generated again.
            Dictionary<string, Dictionary<string, int>> registry = m_Registry.ToDictionary(kvp => kvp.Key, kvp => new Dictionary<string, int>(kvp.Value));
            BH.Engine.Base.Compute.StartSuppressRecordingEvents(true, true, true);
            try
            {
                Walk();
            }
            finally
            {
                BH.Engine.Base.Compute.StopSuppressRecordingEvents();
            }

            FindGroups();
            Reset(registry);
            Walk();

            List<FileBuilder> files = m_Files.Values.Where(f => f.Definitions.Count > 0 || f.Wrappers.Count > 0).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();

            return new ProtoGenerationResult
            {
                Files = new[] { OptionsFile() }.Concat(files.Select(ToProtoFile)).ToList(),
                Resolutions = m_Resolutions,
                ImportCycles = FindCycles(files.ToDictionary(f => f.Path, f => f.Imports.Where(i => !i.StartsWith("google/")).ToList()))
            };
        }

        /***************************************************/
        /**** Private Methods - Walking passes          ****/
        /***************************************************/

        private void Walk()
        {
            List<Type> roots = m_AllTypes
                .Where(t => !(t.IsAbstract && t.IsSealed) && !typeof(Attribute).IsAssignableFrom(t))
                .Where(t => t.IsEnum || (t.IsClass && !t.IsAbstract && typeof(IObject).IsAssignableFrom(t)))
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .ToList();

            foreach (Type root in roots)
                Enqueue(root);

            while (m_ToDo.Count > 0)
            {
                Type type = m_ToDo.Dequeue();
                m_Current = FileOf(type);
                m_CurrentUnitPackage = PackageKey(type);
                m_Current.Assemblies.Add(type.Assembly.GetName().Name);
                if (ProtoTypes.IsUnion(type))
                    m_UnionUnits.Add(UnitKey(type));
                try
                {
                    if (type.IsEnum)
                        m_Current.Definitions[type.FullName] = EnumDefinition(type);
                    else if (ProtoTypes.IsUnion(type))
                        m_Current.Definitions[type.FullName] = UnionDefinition(type);
                    else
                        m_Current.Definitions[type.FullName] = MessageDefinition(type);
                }
                catch (Exception e)
                {
                    BH.Engine.Base.Compute.RecordWarning($"Could not generate a definition for {type.FullName}: {e.Message}");
                }
            }
        }

        /***************************************************/

        // Clears everything the first pass generated, keeping the cycles it found. The field numbers go back to those of the previous schema.
        private void Reset(Dictionary<string, Dictionary<string, int>> registry)
        {
            m_Registry = registry;
            m_ToDo.Clear();
            m_Seen.Clear();
            m_Names.Clear();
            m_Files.Clear();
            m_Paths.Clear();
            m_PackageNames.Clear();
            m_PackageUsedNames.Clear();
            m_ConsumerUnions.Clear();
            m_Resolutions.Clear();
            m_FileEdges.Clear();
            m_ClashingNames.Clear();
            m_Current = null;
            m_CurrentUnitPackage = null;
            m_CurrentOwner = null;
            m_CurrentProperty = null;
            m_CurrentAnyOf = null;
            FindClashingNames();
        }

        /***************************************************/

        // Units referencing each other in a cycle share a file, named after the interface or abstract class of the cycle where there is one,
        // e.g. ICurve, PolyCurve and BoundaryCurve in bhom/geometry/i_curve.proto. A file has one package: units of several namespaces
        // in one cycle go to the package of their common parent namespace.
        private void FindGroups()
        {
            Dictionary<string, List<string>> graph = m_FileEdges
                .Where(e => e.Item1 != e.Item2)
                .GroupBy(e => e.Item1)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Item2).Distinct().ToList());

            foreach (List<string> cycle in FindCycles(graph))
            {
                string first = cycle
                    .OrderBy(u => m_UnionUnits.Contains(u) ? 0 : u.StartsWith("T|") ? 1 : 2)
                    .ThenBy(u => u, StringComparer.Ordinal)
                    .First();

                foreach (string unit in cycle)
                    m_UnitGroups[unit] = first;

                List<string> packages = cycle.Select(u => m_UnitPackages[u]).Distinct().ToList();
                if (packages.Count > 1)
                    m_GroupPackages[first] = CommonParentKey(packages);
            }
        }

        /***************************************************/

        // Key of the common parent namespace of the packages, e.g. Test_oM|BH.oM.Test for BH.oM.Test and BH.oM.Test.Results.
        private static string CommonParentKey(List<string> keys)
        {
            List<string> withNamespace = keys.Where(k => k.Contains("|")).ToList();
            if (withNamespace.Count < keys.Count)
                return keys.First(k => !k.Contains("|")); // A file group takes in the namespaces it has a cycle with.

            List<string> modules = withNamespace.Select(k => k.Split('|')[0]).Distinct().ToList();
            if (modules.Count > 1)
                BH.Engine.Base.Compute.RecordWarning($"Types of the namespaces {string.Join(", ", keys)} of different assemblies reference each other. They share one file.");

            List<string[]> namespaces = withNamespace.Select(k => k.Split('|')[1].Split('.')).ToList();
            int length = 0;
            while (namespaces.All(n => n.Length > length && n[length] == namespaces[0][length]))
                length++;

            return modules[0] + "|" + string.Join(".", namespaces[0].Take(length));
        }

        /***************************************************/
        /**** Private Methods - Files                   ****/
        /***************************************************/

        private static string UnitKey(Type type) => "T|" + type.FullName;

        /***************************************************/

        // The package of a type's namespace, or of its module if not split by namespace.
        private string PackageKey(Type type)
        {
            string module = ModuleKey(type);
            if (!m_Config.SplitByNamespace || m_Config.FileGroups.Any(g => g.Name == module))
                return module;

            return module + "|" + HomeNamespace(type);
        }

        /***************************************************/

        // The package a unit is written to: its own, or the common one of the reference cycle it shares a file with.
        private string FinalPackageKey(string unit, string packageKey)
        {
            return m_GroupPackages.TryGetValue(GroupKey(unit), out string common) ? common : packageKey;
        }

        private string FinalPackageKey(Type type) => FinalPackageKey(UnitKey(type), PackageKey(type));

        private string GroupKey(string unit) => m_UnitGroups.TryGetValue(unit, out string group) ? group : unit;

        /***************************************************/

        // The assembly, or ProtoFileGroup, a type belongs to. Unions are resolved per module.
        private string ModuleKey(Type type)
        {
            // A closed generic belongs with the assembly that depends on all the others,
            // e.g. BHoMGroup<Bar> belongs with Structure_oM rather than BHoM.
            if (type.IsConstructedGenericType)
                return AssemblyKey(HomeAssembly(type));

            if (type.Namespace != null)
            {
                string[] segments = type.Namespace.Split('.');
                ProtoFileGroup group = m_Config.FileGroups.FirstOrDefault(g => g.NamespaceSegments.Any(s => segments.Contains(s)));
                if (group != null)
                    return group.Name;
            }

            return AssemblyKey(type.Assembly);
        }

        /***************************************************/

        private string AssemblyKey(Assembly assembly)
        {
            string name = assembly.GetName().Name;
            ProtoFileGroup group = m_Config.FileGroups.FirstOrDefault(g => g.Assemblies.Contains(name));
            return group?.Name ?? name;
        }

        /***************************************************/

        private static Assembly HomeAssembly(Type type)
        {
            if (!type.IsConstructedGenericType)
                return type.Assembly;

            List<Assembly> candidates = new[] { type.Assembly }
                .Concat(type.GetGenericArguments().Select(HomeAssembly))
                .Where(a => a.GetName().Name != "System.Private.CoreLib" && a.GetName().Name != "mscorlib" && a.GetName().Name != "netstandard")
                .Distinct()
                .ToList();

            return candidates.FirstOrDefault(c => candidates.All(o => c == o || c.GetReferencedAssemblies().Any(r => r.Name == o.GetName().Name))) ?? type.Assembly;
        }

        /***************************************************/

        // The namespace a type is written to. A closed generic goes with its generic definition when that is in its home assembly,
        // e.g. IColumnConfiguration<IGeometricalSection> with BH.oM.Structure.FloorSystem, and otherwise with the argument from the home assembly,
        // e.g. BHoMGroup<Bar> with BH.oM.Structure.Elements.
        private static string HomeNamespace(Type type)
        {
            if (!type.IsConstructedGenericType)
                return type.Namespace ?? "";

            Assembly home = HomeAssembly(type);
            Type definition = type.GetGenericTypeDefinition();
            if (definition.Assembly == home)
                return definition.Namespace ?? "";

            Type argument = type.GetGenericArguments().Reverse().FirstOrDefault(a => HomeAssembly(a) == home);
            return argument != null ? HomeNamespace(argument) : definition.Namespace ?? "";
        }

        /***************************************************/

        private FileBuilder FileOf(Type type)
        {
            return FileOf(UnitKey(type), PackageKey(type), () => FileStem(type));
        }

        /***************************************************/

        // File name of a type: its message name in snake case, without the I of an interface (ICurve -> curve.proto),
        // unless a type of that name is in the same package.
        private string FileStem(Type type) => FileStem(Name(type), type.IsInterface, FinalPackageKey(type));

        private string FileStem(string name, bool isInterface, string packageKey)
        {
            if (isInterface && name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]))
            {
                string stripped = name.Substring(1);
                if (!m_AllTypes.Any(t => FinalPackageKey(t) == packageKey && SimpleName(t) == stripped))
                    name = stripped;
            }
            return Snake(name);
        }

        /***************************************************/

        // Each unit has a file of its own, named after it, in the folder of its package: e.g. BH.oM.Structure.Elements.Bar
        // -> bhom/structure/elements/bar.proto, package bhom.structure.elements. Units referencing each other in a cycle share a file.
        private FileBuilder FileOf(string unit, string packageKey, Func<string> stem)
        {
            if (!m_UnitPackages.ContainsKey(unit))
                m_UnitPackages[unit] = packageKey;
            if (!m_UnitStems.ContainsKey(unit))
                m_UnitStems[unit] = stem();

            string key = GroupKey(unit);
            if (m_Files.TryGetValue(key, out FileBuilder file))
                return file;

            string finalPackage = FinalPackageKey(unit, packageKey);
            (string package, string folder) = PackageName(finalPackage);
            string name = m_UnitStems.TryGetValue(key, out string groupStem) ? groupStem : m_UnitStems[unit];
            string path = folder + "/" + name + ".proto";
            for (int i = 2; path == OptionsPath || m_Paths.Contains(path); i++)
                path = folder + "/" + name + "_" + i + ".proto";
            m_Paths.Add(path);

            file = new FileBuilder
            {
                Key = key,
                Module = finalPackage.Split('|')[0],
                PackageKey = finalPackage,
                Package = package,
                Path = path
            };
            m_Files[key] = file;
            return file;
        }

        /***************************************************/

        // BH.oM.Structure.SectionProperties -> package bhom.structure.section_properties, in the folder bhom/structure/section_properties.
        private (string Package, string Folder) PackageName(string packageKey)
        {
            if (m_PackageNames.TryGetValue(packageKey, out (string, string) known))
                return known;

            string module = packageKey.Split('|')[0];
            string[] parts = new string[0];
            if (packageKey.Contains("|"))
            {
                string ns = packageKey.Split('|')[1];
                if (ns.StartsWith("BH.oM."))
                    ns = ns.Substring("BH.oM.".Length);
                parts = ns.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries).Select(Snake).ToArray();
            }
            if (parts.Length == 0)
                parts = new[] { module == "BHoM" ? "base" : Snake(module.Replace("_oM", "").Replace(".", "_")) };

            // The same namespace in two assemblies: the second package gets the assembly name as a suffix.
            string package = m_Config.RootPackage + "." + string.Join(".", parts);
            if (m_PackageNames.Values.Any(p => p.Package == package))
            {
                parts[parts.Length - 1] += "_" + Snake(module.Replace("_oM", ""));
                package = m_Config.RootPackage + "." + string.Join(".", parts);
            }

            (string, string) result = (package, m_Config.RootPackage + "/" + string.Join("/", parts));
            m_PackageNames[packageKey] = result;
            return result;
        }

        /***************************************************/

        private ProtoFile ToProtoFile(FileBuilder file)
        {
            // Definitions of C# types use the bhom custom options linking messages and fields to the C# types and properties.
            // Files holding only helper messages do not, and protoc warns about unused imports.
            if (file.Definitions.Count > 0)
                file.Imports.Add(OptionsPath);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("// AUTO-GENERATED by Protobuf_Toolkit from the compiled oM assemblies. Do not edit by hand.");
            sb.AppendLine("// Field numbers never change once assigned: numbers no longer in use are reserved.");
            sb.AppendLine($"// Assemblies: {string.Join(", ", file.Assemblies)}");
            sb.AppendLine("syntax = \"proto3\";");
            sb.AppendLine($"package {file.Package};");
            sb.AppendLine();
            foreach (string import in file.Imports)
                sb.AppendLine($"import \"{import}\";");
            if (file.Imports.Count > 0)
                sb.AppendLine();

            foreach (string definition in file.Definitions.Values)
            {
                sb.Append(definition);
                sb.AppendLine();
            }

            if (file.Wrappers.Count > 0)
            {
                sb.AppendLine("// ---- Helper wrappers (protobuf cannot nest 'repeated' directly) ----");
                sb.AppendLine();
                foreach (string wrapper in file.Wrappers.Values)
                {
                    sb.Append(wrapper);
                    sb.AppendLine();
                }
            }

            return new ProtoFile
            {
                Path = file.Path,
                Package = file.Package,
                Imports = file.Imports.ToList(),
                Assemblies = file.Assemblies.ToList(),
                Content = sb.ToString().Replace("\r\n", "\n")
            };
        }

        /***************************************************/

        private string OptionsPath => m_Config.RootPackage + "/options.proto";

        /***************************************************/

        // Reference to one option of the options messages, e.g. (.bhom.message_info).csharp_type.
        private string Option(string kind, string name) => $"(.{m_Config.RootPackage}.{kind}).{name}";

        private string MessageOption(string name) => Option("message_info", name);

        private string EnumOption(string name) => Option("enum_info", name);

        // Options of a field: the C# property, and for google.protobuf.Any fields generated from an interface, the interface.
        private string FieldOptions(string property, string anyOf)
        {
            if (string.IsNullOrEmpty(anyOf))
                return $"[{Option("field_info", "property")} = {Quote(property)}]";

            return $"[(.{m_Config.RootPackage}.field_info) = {{ property: {Quote(property)} any_of: {Quote(anyOf)} }}]";
        }

        /***************************************************/

        private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";

        /***************************************************/

        // The custom options linking the generated definitions back to the C# oM. Other platforms can ignore them.
        private ProtoFile OptionsFile()
        {
            // The version is only written here, so a new BHoM release does not change every file.
            Version version = typeof(IObject).Assembly.GetName().Version;
            string bhomVersion = $"{version.Major}.{version.Minor}";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("// AUTO-GENERATED by Protobuf_Toolkit. Do not edit by hand.");
            sb.AppendLine($"// Generated from BHoM {bhomVersion} (BHoM.dll {version}).");
            sb.AppendLine("// Custom options linking the generated messages and fields to the C# BHoM types and properties they represent.");
            sb.AppendLine("// Clients on other platforms can ignore them.");
            sb.AppendLine("syntax = \"proto3\";");
            sb.AppendLine($"package {m_Config.RootPackage};");
            sb.AppendLine();
            sb.AppendLine("import \"google/protobuf/descriptor.proto\";");
            sb.AppendLine();
            sb.AppendLine("// The BHoM version the schema was generated from, also readable from the compiled schema.");
            sb.AppendLine($"option (.{m_Config.RootPackage}.schema_info).bhom_version = {Quote(bhomVersion)};");
            sb.AppendLine();
            sb.AppendLine("// Options on messages, e.g. option (.bhom.message_info).csharp_type = \"BH.oM.Structure.Elements.Bar\";");
            sb.AppendLine("message MessageInfo {");
            sb.AppendLine("  // Full name of the C# type the message represents. For a union, the interface or abstract class.");
            sb.AppendLine($"  string csharp_type = {ProtoSchema.CSharpTypeNumber};");
            sb.AppendLine("  // Members whose field numbers are reserved, as <property or type name>=<number>, so the numbers are never reused.");
            sb.AppendLine($"  repeated string reserved_member = {ProtoSchema.ReservedMemberNumber};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("// Options on fields, e.g. [(.bhom.field_info).property = \"Start\"].");
            sb.AppendLine("message FieldInfo {");
            sb.AppendLine("  // Name of the C# property the field represents.");
            sb.AppendLine($"  string property = {ProtoSchema.PropertyNumber};");
            sb.AppendLine("  // For google.protobuf.Any fields: full name of the C# interface or abstract class the values implement.");
            sb.AppendLine("  // Values of other types are ignored by the BHoM reader.");
            sb.AppendLine($"  string any_of = {ProtoSchema.AnyOfNumber};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("// Options on enums, e.g. option (.bhom.enum_info).csharp_enum = \"BH.oM.Structure.Elements.BarFEAType\";");
            sb.AppendLine("message EnumInfo {");
            sb.AppendLine("  // Full name of the C# enum the enum represents.");
            sb.AppendLine($"  string csharp_enum = {ProtoSchema.CSharpEnumNumber};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("// Options on this file, describing the whole schema. Every generated file imports this one, so they travel with any copy of the schema.");
            sb.AppendLine("message SchemaInfo {");
            sb.AppendLine("  // Version of BHoM (BHoM.dll) the schema was generated from, as <major>.<minor>, e.g. \"10.0\".");
            sb.AppendLine($"  string bhom_version = {ProtoSchema.BHoMVersionNumber};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("// Options on enum values, e.g. [(.bhom.enum_value_info).display_text = \"Singly Symmetric Major\"].");
            sb.AppendLine("message EnumValueInfo {");
            sb.AppendLine("  // Text to show for the value in user interfaces, from its DisplayText attribute.");
            sb.AppendLine($"  string display_text = {ProtoSchema.DisplayTextNumber};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("// One number for each kind of options, so new options never need a new number.");
            sb.AppendLine("extend google.protobuf.MessageOptions {");
            sb.AppendLine($"  MessageInfo message_info = {ProtoSchema.InfoOption};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("extend google.protobuf.FieldOptions {");
            sb.AppendLine($"  FieldInfo field_info = {ProtoSchema.InfoOption};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("extend google.protobuf.EnumOptions {");
            sb.AppendLine($"  EnumInfo enum_info = {ProtoSchema.InfoOption};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("extend google.protobuf.EnumValueOptions {");
            sb.AppendLine($"  EnumValueInfo enum_value_info = {ProtoSchema.InfoOption};");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("extend google.protobuf.FileOptions {");
            sb.AppendLine($"  SchemaInfo schema_info = {ProtoSchema.InfoOption};");
            sb.AppendLine("}");

            return new ProtoFile
            {
                Path = OptionsPath,
                Package = m_Config.RootPackage,
                Imports = new List<string> { "google/protobuf/descriptor.proto" },
                Content = sb.ToString().Replace("\r\n", "\n")
            };
        }

        /***************************************************/

        // Reserves the numbers of members that are no longer part of a message, so they are never reused.
        private void Reserve(StringBuilder sb, IEnumerable<KeyValuePair<string, int>> members, string comment)
        {
            foreach (KeyValuePair<string, int> member in members.OrderBy(m => m.Value))
            {
                if (comment != null)
                    sb.AppendLine($"  // {comment}");
                sb.AppendLine($"  reserved {member.Value};");
                sb.AppendLine($"  option {MessageOption("reserved_member")} = {Quote(member.Key + "=" + member.Value)};");
            }
        }

        /***************************************************/

        // Reference to a type from the current file: qualified and imported when it lives in another file.
        private string Reference(Type type)
        {
            return Reference(FileOf(type), Name(type));
        }

        /***************************************************/

        private string Reference(FileBuilder target, string name)
        {
            if (target == m_Current)
                return name;

            m_FileEdges.Add((m_Current.Key, target.Key));
            m_Current.Imports.Add(target.Path);
            return "." + target.Package + "." + name;
        }

        /***************************************************/

        private string WellKnown(string typeName, string file)
        {
            m_Current.Imports.Add(file);
            return typeName;
        }

        /***************************************************/

        // Modules a given module can import without creating a cycle: those holding the assemblies its own assemblies reference.
        private HashSet<string> Dependencies(string moduleKey)
        {
            if (m_FileDependencies == null)
            {
                Dictionary<string, Assembly> byName = m_Assemblies.ToDictionary(a => a.GetName().Name);
                m_FileDependencies = new Dictionary<string, HashSet<string>>();
                Dictionary<Assembly, HashSet<string>> transitive = m_Assemblies.ToDictionary(a => a, a => TransitiveReferences(a, byName));

                foreach (Type type in m_AllTypes)
                {
                    string key = ModuleKey(type);
                    if (!m_FileDependencies.TryGetValue(key, out HashSet<string> set))
                        m_FileDependencies[key] = set = new HashSet<string>();

                    set.Add(AssemblyKey(type.Assembly));
                    if (transitive.TryGetValue(type.Assembly, out HashSet<string> references))
                        foreach (string reference in references)
                            set.Add(AssemblyKey(byName[reference]));
                }

                foreach (KeyValuePair<string, HashSet<string>> kvp in m_FileDependencies)
                    kvp.Value.Remove(kvp.Key);
            }

            return m_FileDependencies.TryGetValue(moduleKey, out HashSet<string> result) ? result : new HashSet<string>();
        }

        /***************************************************/

        private static HashSet<string> TransitiveReferences(Assembly assembly, Dictionary<string, Assembly> byName)
        {
            HashSet<string> seen = new HashSet<string>();
            Stack<string> stack = new Stack<string>(assembly.GetReferencedAssemblies().Select(r => r.Name));
            while (stack.Count > 0)
            {
                string name = stack.Pop();
                if (!byName.ContainsKey(name) || !seen.Add(name))
                    continue;

                foreach (AssemblyName reference in byName[name].GetReferencedAssemblies())
                    stack.Push(reference.Name);
            }
            return seen;
        }

        /***************************************************/
        /**** Private Methods - Walking                 ****/
        /***************************************************/

        private void Enqueue(Type type)
        {
            if (m_Seen.Add(type))
                m_ToDo.Enqueue(type);
        }

        /***************************************************/

        private List<Type> Subtypes(Type type)
        {
            if (m_Subtypes.TryGetValue(type, out List<Type> result))
                return result;

            result = m_AllTypes
                .Where(s => type.IsAssignableFrom(s) && s.IsClass && !s.IsAbstract)
                .OrderBy(s => s.FullName, StringComparer.Ordinal)
                .ToList();
            m_Subtypes[type] = result;
            return result;
        }

        /***************************************************/

        // Unions are resolved per module (assembly or file group), not per file: implementations in other namespace files of the
        // same module still get a typed slot, as the namespace files are merged where that would create circular imports.
        private bool IsCrossModuleUnion(Type type)
        {
            return ProtoTypes.IsUnion(type) && Subtypes(type).Any(s => ModuleKey(s) != ModuleKey(type));
        }

        /***************************************************/

        // A union with no implementations in its own module is a plain google.protobuf.Any.
        private bool IsAnyUnion(Type type)
        {
            string home = ModuleKey(type);
            return ProtoTypes.IsUnion(type) && !Subtypes(type).Any(s => ModuleKey(s) == home);
        }

        /***************************************************/

        // Readable C# name of a type, e.g. Func<String, Object, Boolean>, for comments.
        private static string CSharpName(Type type)
        {
            if (!type.IsGenericType)
                return type.Name;

            return type.Name.Split('`')[0] + "<" + string.Join(", ", type.GetGenericArguments().Select(CSharpName)) + ">";
        }

        /***************************************************/

        // Types that are never generated: C# attributes and exceptions, which are a C# concern rather than data, and the types and
        // namespaces (with their sub-namespaces) in ProtoConfig.ExcludedTypes and ExcludedNamespaces. A closed generic is excluded
        // when its definition or one of its arguments is.
        private bool IsExcluded(Type type)
        {
            if (type == null)
                return false;

            if (typeof(Attribute).IsAssignableFrom(type) || typeof(Exception).IsAssignableFrom(type))
                return true;

            if (type.IsConstructedGenericType)
                return IsExcluded(type.GetGenericTypeDefinition()) || type.GetGenericArguments().Any(IsExcluded);

            if (m_Config.ExcludedTypes != null && m_Config.ExcludedTypes.Contains(type.FullName))
                return true;

            string ns = type.Namespace ?? "";
            return m_Config.ExcludedNamespaces != null && m_Config.ExcludedNamespaces.Any(n => ns == n || ns.StartsWith(n + ".", StringComparison.Ordinal));
        }

        /***************************************************/

        // Interfaces always exchanged as google.protobuf.Any, e.g. IFragment.
        private bool IsOpenUnion(Type type)
        {
            return ProtoTypes.IsUnion(type) && m_Config.OpenUnionTypes != null && m_Config.OpenUnionTypes.Contains(type.FullName);
        }

        /***************************************************/

        // Interfaces always exchanged as the union of their own file, without an 'other' slot, e.g. IGeometry.
        private bool IsClosedUnion(Type type)
        {
            return ProtoTypes.IsUnion(type) && m_Config.ClosedUnionTypes != null && m_Config.ClosedUnionTypes.Contains(type.FullName);
        }

        /***************************************************/

        private bool CanDefineOnConsumerSide(Type union)
        {
            HashSet<string> dependencies = Dependencies(m_Current.Module);
            List<Type> subtypes = Subtypes(union);
            return subtypes.Count > 0 && subtypes.All(s => ModuleKey(s) == m_Current.Module || dependencies.Contains(ModuleKey(s)));
        }

        /***************************************************/

        private void Resolve(Type union, UnionResolution resolution)
        {
            if (m_CurrentOwner == null || m_CurrentProperty == null)
                return;

            m_Resolutions.Add(new PropertyResolution
            {
                TypeName = m_CurrentOwner.FullName,
                PropertyName = m_CurrentProperty.Name,
                UnionTypeName = union.FullName,
                Resolution = resolution
            });
        }

        /***************************************************/
        /**** Private Methods - Naming                  ****/
        /***************************************************/

        // Names that occur more than once within a package always get their namespace as a prefix,
        // so the name a type gets does not depend on the order the types are generated in.
        private void FindClashingNames()
        {
            foreach (IGrouping<string, Type> package in m_AllTypes.GroupBy(FinalPackageKey))
            {
                m_ClashingNames[package.Key] = new HashSet<string>(package
                    .GroupBy(SimpleName)
                    .Where(g => g.Count() > 1)
                    .Select(g => g.Key));
            }
        }

        /***************************************************/

        private static string SimpleName(Type type)
        {
            string name = type.Name;
            if (type.IsGenericType)
                name = name.Split('`')[0] + "_" + string.Join("_", type.GetGenericArguments().Select(a => a.Name));
            return Ascii(name);
        }

        /***************************************************/

        private string Name(Type type)
        {
            if (m_Names.TryGetValue(type, out string name))
                return name;

            string package = FinalPackageKey(type);
            name = SimpleName(type);
            if (m_ClashingNames.TryGetValue(package, out HashSet<string> clashing) && clashing.Contains(name))
                name = Ascii(type.Namespace.Replace("BH.oM.", "").Replace(".", "_")) + "_" + name;

            UsedNames(package).Add(name);
            m_Names[type] = name;
            return name;
        }

        /***************************************************/

        private HashSet<string> UsedNames(string packageKey)
        {
            if (!m_PackageUsedNames.TryGetValue(packageKey, out HashSet<string> names))
                m_PackageUsedNames[packageKey] = names = new HashSet<string>();
            return names;
        }

        /***************************************************/

        private static string Snake(string name)
        {
            string original = name;
            name = Ascii(name.Replace("BHoM", "Bhom"));
            if (name.Length == 0)
                name = "u" + string.Concat(original.Select(c => ((int)c).ToString("x4")));

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '_')
                        sb.Append('_');
                    continue;
                }

                if (char.IsUpper(c) && i > 0 && sb.Length > 0 && sb[sb.Length - 1] != '_'
                    && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsUpper(name[i - 1]))))
                    sb.Append('_');

                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /***************************************************/

        // Protobuf identifiers must be ASCII: accents are stripped (É -> E) and anything else is dropped.
        private static string Ascii(string text)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in text.Normalize(NormalizationForm.FormD))
            {
                if (c < 128 && (char.IsLetterOrDigit(c) || c == '_'))
                    sb.Append(c);
            }
            return sb.Length > 0 && char.IsDigit(sb[0]) ? "_" + sb : sb.ToString();
        }

        /***************************************************/

        private int FieldNumber(Type owner, string member, int floor)
        {
            if (!m_Registry.TryGetValue(owner.FullName, out Dictionary<string, int> numbers))
                m_Registry[owner.FullName] = numbers = new Dictionary<string, int>();

            if (numbers.TryGetValue(member, out int number))
                return number;

            number = numbers.Count == 0 ? floor : Math.Max(floor, numbers.Values.Max() + 1);
            numbers[member] = number;
            return number;
        }

        /***************************************************/
        /**** Private Methods - Definitions             ****/
        /***************************************************/

        private string MessageDefinition(Type type)
        {
            StringBuilder sb = new StringBuilder();
            Comment(sb, type.GetCustomAttribute<DescriptionAttribute>()?.Description, "");
            sb.AppendLine($"message {Name(type)} {{");
            sb.AppendLine($"  option {MessageOption("csharp_type")} = {Quote(type.FullName)};");

            HashSet<string> current = new HashSet<string>();
            m_CurrentOwner = type;
            int firstNumber = ProtoTypes.FirstPropertyNumber(type);
            if (firstNumber == 10 && type.GetInterfaces().Any(i => i.FullName == ProtoTypes.GeometryInterfaceName))
                BH.Engine.Base.Compute.RecordWarning($"{type.FullName} implements both IGeometry and IBHoMObject. Geometry types are expected never to be BHoMObjects; its properties are numbered from 10.");

            foreach (PropertyInfo property in ProtoTypes.Properties(type))
            {
                if (!current.Add(property.Name))
                    continue; // A property hidden with 'new' in a subclass: only the first is exchanged.

                int baseIndex = ProtoTypes.BaseIndex(property.Name);
                int number = FieldNumber(type, property.Name, baseIndex >= 0 ? baseIndex + 1 : firstNumber);
                m_CurrentProperty = property;

                string fieldType;
                string note;
                m_CurrentAnyOf = null;
                try
                {
                    fieldType = FieldType(property.PropertyType, out note);
                }
                catch (SkipPropertyException skip)
                {
                    string reason = typeof(Attribute).IsAssignableFrom(skip.UnionType) ? $"{skip.UnionType.Name} is a C# attribute type"
                        : typeof(Exception).IsAssignableFrom(skip.UnionType) ? $"{skip.UnionType.Name} is a C# exception type"
                        : IsExcluded(skip.UnionType) ? $"{skip.UnionType.Name} is excluded in ProtoConfig"
                        : typeof(Delegate).IsAssignableFrom(skip.UnionType) ? $"{CSharpName(skip.UnionType)} is a C# delegate"
                        : !ProtoTypes.IsOmType(skip.UnionType) ? $"{skip.UnionType.FullName} has no protobuf equivalent"
                        : $"{skip.UnionType.Name} is implemented in other files";
                    Reserve(sb, new[] { new KeyValuePair<string, int>(property.Name, number) }, $"{property.Name} is not exchanged: {reason}.");
                    continue;
                }

                string unit = QuantityText(property);
                string trailing = string.Join(" ", new[] { unit, note }.Where(x => !string.IsNullOrEmpty(x)));
                Comment(sb, property.GetCustomAttribute<DescriptionAttribute>()?.Description, "  ");
                sb.AppendLine($"  {fieldType} {Snake(property.Name)} = {number} {FieldOptions(property.Name, m_CurrentAnyOf)};{(trailing.Length > 0 ? "  // " + trailing : "")}");
            }
            m_CurrentOwner = null;
            m_CurrentProperty = null;

            // Properties removed from the C# class keep their numbers reserved.
            if (m_Registry.TryGetValue(type.FullName, out Dictionary<string, int> numbers))
                Reserve(sb, numbers.Where(n => !current.Contains(n.Key)), "No longer a property of the C# type.");

            sb.AppendLine("}");
            return sb.ToString();
        }

        /***************************************************/

        private string UnionDefinition(Type type)
        {
            List<Type> subtypes = Subtypes(type);
            StringBuilder sb = new StringBuilder();
            Comment(sb, type.GetCustomAttribute<DescriptionAttribute>()?.Description, "");
            sb.AppendLine($"// C# {(type.IsInterface ? "interface" : "abstract class")}: {type.FullName}");
            sb.AppendLine($"message {Name(type)} {{");
            sb.AppendLine($"  option {MessageOption("csharp_type")} = {Quote(type.FullName)};");
            sb.AppendLine("  oneof value {");

            HashSet<string> slots = new HashSet<string>();
            foreach (Type subtype in subtypes)
            {
                Enqueue(subtype);
                if (ModuleKey(subtype) != m_Current.Module)
                    continue;

                int number = FieldNumber(type, subtype.FullName, 1);
                sb.AppendLine($"    {Reference(subtype)} {Snake(Name(subtype))} = {number};");
                slots.Add(subtype.FullName);
            }

            List<Type> external = subtypes.Where(s => ModuleKey(s) != m_Current.Module).ToList();
            if (external.Count > 0)
            {
                List<string> packages = external.Select(s => FileOf(s).Package).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
                if (IsClosedUnion(type))
                {
                    // Closed union: only the implementations of this assembly are exchanged.
                    sb.AppendLine($"    // Implementations defined in other assemblies are not exchanged ({external.Count}, in packages {string.Join(", ", packages)})");
                }
                else
                {
                    sb.AppendLine($"    // Implementations defined in other assemblies ({external.Count}, in packages {string.Join(", ", packages)})");
                    sb.AppendLine($"    {WellKnown("google.protobuf.Any", "google/protobuf/any.proto")} other = {ProtoTypes.OtherFieldNumber};");
                }
            }

            sb.AppendLine("  }");
            ReserveUnusedSlots(sb, type, slots);
            sb.AppendLine("}");
            return sb.ToString();
        }

        /***************************************************/

        // Numbers given to implementations of an interface are the same in every union of that interface, and never reused:
        // numbers of implementations without a slot in this union are reserved.
        private void ReserveUnusedSlots(StringBuilder sb, Type union, HashSet<string> slots)
        {
            if (m_Registry.TryGetValue(union.FullName, out Dictionary<string, int> numbers))
                Reserve(sb, numbers.Where(n => !slots.Contains(n.Key)), null);
        }

        /***************************************************/

        private string ConsumerUnion(Type union)
        {
            // One consumer side union per interface and package, in a file of its own.
            string unit = "C|" + m_CurrentUnitPackage + "|" + union.FullName;
            string packageKey = FinalPackageKey(unit, m_CurrentUnitPackage);
            if (!m_ConsumerUnions.TryGetValue(unit, out string name))
            {
                name = Ascii(union.Name);
                if (UsedNames(packageKey).Contains(name) || m_AllTypes.Any(t => FinalPackageKey(t) == packageKey && SimpleName(t) == name))
                    name += "_Union";
                UsedNames(packageKey).Add(name);
                m_ConsumerUnions[unit] = name;
            }

            string unionName = name;
            FileBuilder file = FileOf(unit, m_CurrentUnitPackage, () => FileStem(unionName, union.IsInterface, packageKey));
            if (file.Definitions.ContainsKey(unit))
                return Reference(file, name);

            FileBuilder caller = m_Current;
            m_Current = file;
            m_Current.Assemblies.UnionWith(caller.Assemblies);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"// Union of {union.FullName}, which is declared in {union.Assembly.GetName().Name}.");
            sb.AppendLine("// Defined in this package because all implementations live in its assembly and the assemblies it depends on, which the interface's own package cannot import.");
            sb.AppendLine($"message {name} {{");
            sb.AppendLine($"  option {MessageOption("csharp_type")} = {Quote(union.FullName)};");
            sb.AppendLine("  oneof value {");

            HashSet<string> slots = new HashSet<string>();
            foreach (Type subtype in Subtypes(union))
            {
                Enqueue(subtype);
                int number = FieldNumber(union, subtype.FullName, 1); // Same numbers wherever this interface appears.
                sb.AppendLine($"    {Reference(subtype)} {Snake(Name(subtype))} = {number};");
                slots.Add(subtype.FullName);
            }

            sb.AppendLine("  }");
            ReserveUnusedSlots(sb, union, slots);
            sb.AppendLine("}");
            m_Current.Definitions[unit] = sb.ToString();
            m_Current = caller;
            return Reference(file, name);
        }

        /***************************************************/

        private string EnumDefinition(Type type)
        {
            StringBuilder sb = new StringBuilder();
            Comment(sb, type.GetCustomAttribute<DescriptionAttribute>()?.Description, "");
            sb.AppendLine($"enum {Name(type)} {{");
            sb.AppendLine($"  option {EnumOption("csharp_enum")} = {Quote(type.FullName)};");

            string prefix = Snake(Name(type)).ToUpperInvariant();
            string[] names = Enum.GetNames(type);
            List<long> values = names.Select(n => System.Convert.ToInt64(Enum.Parse(type, n))).ToList();
            if (values.Distinct().Count() != values.Count)
                sb.AppendLine("  option allow_alias = true;  // The C# enum has duplicate values.");
            if (!values.Contains(0))
                sb.AppendLine($"  {prefix}_UNSPECIFIED = 0;  // proto3 requires a zero value.");
            for (int i = 0; i < names.Length; i++)
            {
                // The Description of the value becomes its leading comment, which protoc keeps as documentation for the generated code.
                // The DisplayText becomes an option, so it is also available from the compiled schema.
                FieldInfo member = type.GetField(names[i], BindingFlags.Public | BindingFlags.Static);
                Comment(sb, member?.GetCustomAttribute<DescriptionAttribute>()?.Description, "  ");
                string displayText = member?.GetCustomAttribute<BH.oM.Base.Attributes.DisplayTextAttribute>()?.Text;
                string options = string.IsNullOrWhiteSpace(displayText) ? "" : $" [{Option("enum_value_info", "display_text")} = {Quote(displayText)}]";
                sb.AppendLine($"  {prefix}_{Snake(names[i]).ToUpperInvariant()} = {values[i]}{options};");
            }

            sb.AppendLine("}");
            return sb.ToString();
        }

        /***************************************************/
        /**** Private Methods - Field types             ****/
        /***************************************************/

        private string FieldType(Type type, out string note)
        {
            note = null;
            Type nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null)
                return "optional " + ElementType(nullable, ref note);

            if (type == typeof(string))
                return "optional string"; // Explicit presence, so a null string is not read back as empty.

            if (type.FullName == ProtoTypes.FragmentSetName)
            {
                string element = ElementType(type.Assembly.GetType(ProtoTypes.FragmentInterfaceName), ref note);
                note = "FragmentSet" + (note != null ? "; " + note : "");
                return "repeated " + element;
            }

            if (ProtoTypes.IsDictionary(type, out Type keyType, out Type valueType))
            {
                if (valueType == typeof(object))
                    note = "values are BHoM messages, google.protobuf wrappers, or google.protobuf.Struct/ListValue";

                if (ProtoTypes.IsMapKey(keyType) && !ProtoTypes.IsCollection(valueType, out _))
                    return $"map<{ElementType(keyType, ref note)}, {ElementType(valueType, ref note)}>";

                return "repeated " + Wrapper(keyType, valueType);
            }

            if (ProtoTypes.IsCollection(type, out Type itemType))
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(HashSet<>))
                    note = "unique values";

                if (ProtoTypes.IsCollection(itemType, out Type innerType))
                    return "repeated " + Wrapper(innerType, null);

                return "repeated " + ElementType(itemType, ref note);
            }

            return ElementType(type, ref note);
        }

        /***************************************************/

        private string ElementType(Type type, ref string note)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;

            if (type == typeof(bool)) return "bool";
            if (type == typeof(double) || type == typeof(decimal)) return "double";
            if (type == typeof(float)) return "float";
            if (type == typeof(int) || type == typeof(short) || type == typeof(byte) || type == typeof(sbyte)) return "int32";
            if (type == typeof(long)) return "int64";
            if (type == typeof(uint) || type == typeof(ushort)) return "uint32";
            if (type == typeof(ulong)) return "uint64";
            if (type == typeof(string) || type == typeof(char) || type == typeof(Guid)) return "string";
            if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) return WellKnown("google.protobuf.Timestamp", "google/protobuf/timestamp.proto");
            if (type == typeof(TimeSpan)) return WellKnown("google.protobuf.Duration", "google/protobuf/duration.proto");
            if (type.FullName == "System.Drawing.Color") { note = "ARGB"; return "fixed32"; }
            if (type == typeof(Type)) { note = "C# type full name"; return "string"; }
            if (ProtoTypes.IsAnyValue(type))
            {
                if (type != typeof(object))
                    note = $"any {type.Name}: a message, or a google.protobuf wrapper for single values";
                return WellKnown("google.protobuf.Any", "google/protobuf/any.proto");
            }
            if (ProtoTypes.IsTuple(type)) return Tuple(type);

            // Attributes, exceptions, and the types and namespaces excluded in the config.
            if (IsExcluded(type))
                throw new SkipPropertyException(type);

            if (type.IsEnum && !ProtoTypes.IsOmType(type))
            {
                note = $"{type.FullName} value name";
                return "string";
            }

            if (ProtoTypes.IsOmType(type))
            {
                if (type.ContainsGenericParameters)
                {
                    note = "open generic type";
                    return WellKnown("google.protobuf.Any", "google/protobuf/any.proto");
                }

                if (IsOpenUnion(type))
                {
                    Resolve(type, UnionResolution.Any);
                    foreach (Type subtype in Subtypes(type))
                        Enqueue(subtype);
                    m_CurrentAnyOf = type.FullName;
                    return WellKnown("google.protobuf.Any", "google/protobuf/any.proto");
                }

                if (IsClosedUnion(type))
                {
                    if (IsCrossModuleUnion(type))
                        Resolve(type, UnionResolution.Closed);
                    Enqueue(type);
                    return Reference(type);
                }

                if (ProtoTypes.IsUnion(type) && Subtypes(type).Count == 0)
                {
                    Resolve(type, UnionResolution.Any);
                    note = "no implementations in scope";
                    m_CurrentAnyOf = type.FullName;
                    return WellKnown("google.protobuf.Any", "google/protobuf/any.proto");
                }

                if (IsCrossModuleUnion(type))
                {
                    if (m_Config.ConsumerSideUnions && CanDefineOnConsumerSide(type))
                    {
                        Resolve(type, UnionResolution.ConsumerSideUnion);
                        return ConsumerUnion(type);
                    }

                    if (m_Config.SkippedUnionTypes.Contains(type.FullName))
                    {
                        Resolve(type, UnionResolution.Skipped);
                        throw new SkipPropertyException(type);
                    }

                    if (IsAnyUnion(type))
                    {
                        Resolve(type, UnionResolution.Any);
                        foreach (Type subtype in Subtypes(type))
                            Enqueue(subtype);
                        m_CurrentAnyOf = type.FullName;
                        return WellKnown("google.protobuf.Any", "google/protobuf/any.proto");
                    }

                    Resolve(type, UnionResolution.TypedWithOther);
                }

                Enqueue(type);
                return Reference(type);
            }

            // .NET types without a protobuf equivalent, e.g. MethodBase or DataTable: the property is not exchanged.
            throw new SkipPropertyException(type);
        }

        /***************************************************/

        // Wrapper messages for nested collections ({1: repeated items}) and dictionaries with other keys ({1: key, 2: value}).
        private string Wrapper(Type first, Type second)
        {
            return HelperMessage(() =>
            {
                string note = null;
                if (second == null)
                {
                    string inner = ElementType(first, ref note);
                    string name = "ListOf" + WrapperPart(inner);
                    return (name, $"message {name} {{\n  repeated {inner} items = 1;\n}}\n");
                }
                else
                {
                    string key = ElementType(first, ref note);
                    // A collection value is repeated, and a collection of collections, e.g. double[,], a list of ListOf<item> rows.
                    string value = !ProtoTypes.IsCollection(second, out Type item) ? ElementType(second, ref note)
                        : ProtoTypes.IsCollection(item, out Type inner) ? "repeated " + Wrapper(inner, null)
                        : "repeated " + ElementType(item, ref note);
                    string name = $"{WrapperPart(key)}To{WrapperPart(value)}Entry";
                    return (name, $"message {name} {{\n  {key} key = 1;\n  {value} value = 2;\n}}\n");
                }
            });
        }

        /***************************************************/

        // Wrapper message for System.Tuple: {1: Item1, 2: Item2, ...}.
        private string Tuple(Type type)
        {
            return HelperMessage(() =>
            {
                List<string> fields = new List<string>();
                List<string> parts = new List<string>();
                Type[] arguments = type.GetGenericArguments();
                for (int i = 0; i < arguments.Length; i++)
                {
                    string fieldType = FieldType(arguments[i], out _);
                    fields.Add($"  {fieldType} item{i + 1} = {i + 1};");
                    parts.Add(WrapperPart(fieldType));
                }

                string name = "TupleOf" + string.Join("And", parts);
                return (name, $"message {name} {{\n{string.Join("\n", fields)}\n}}\n");
            });
        }

        /***************************************************/

        // Writes a helper message to a file of its own in the package of the definition being generated, and returns the reference to it.
        // The name of the helper comes from the types it holds, and how they are referenced depends on the file it is written in,
        // so it is generated twice: once in a scratch file for the name, and once in its own file.
        private string HelperMessage(Func<(string Name, string Definition)> generate)
        {
            FileBuilder caller = m_Current;
            Type owner = m_CurrentOwner;
            PropertyInfo property = m_CurrentProperty;
            string anyOf = m_CurrentAnyOf;

            const string scratch = "scratch";
            string name;
            try
            {
                m_Current = new FileBuilder { Key = scratch, Module = caller.Module, PackageKey = caller.PackageKey, Package = caller.Package };
                m_CurrentOwner = null; // No property resolutions are recorded for the scratch run.
                m_CurrentProperty = null;
                name = generate().Name;
            }
            finally
            {
                m_FileEdges.RemoveWhere(e => e.Item1 == scratch);
                m_Current = caller;
                m_CurrentOwner = owner;
                m_CurrentProperty = property;
                m_CurrentAnyOf = anyOf;
            }

            string unit = "H|" + m_CurrentUnitPackage + "|" + name;
            FileBuilder file = FileOf(unit, m_CurrentUnitPackage, () => Snake(name));
            // Generated again for every property using it, so the union resolutions of each property are recorded.
            try
            {
                m_Current = file;
                file.Assemblies.UnionWith(caller.Assemblies);
                file.Wrappers[name] = generate().Definition;
            }
            finally
            {
                m_Current = caller;
            }

            return Reference(file, name);
        }

        /***************************************************/

        private static string WrapperPart(string protoType)
        {
            // The last part of the type name, e.g. Point for .bhom.geometry.Point, and ListOfPoint for repeated .bhom.geometry.Point.
            bool repeated = protoType.StartsWith("repeated ");
            string last = protoType.Substring(repeated ? "repeated ".Length : 0).Split('.').Last();
            return (repeated ? "ListOf" : "") + string.Concat(last.Split('_').Select(s => s.Length > 0 ? char.ToUpper(s[0]) + s.Substring(1) : s));
        }

        /***************************************************/
        /**** Private Methods - Helpers                 ****/
        /***************************************************/

        private static string QuantityText(PropertyInfo property)
        {
            foreach (object attribute in property.GetCustomAttributes(true))
            {
                Type attributeType = attribute.GetType();
                for (Type b = attributeType; b != null; b = b.BaseType)
                {
                    if (b.Name == "QuantityAttribute")
                    {
                        string siUnit = attributeType.GetProperty("SIUnit")?.GetValue(attribute) as string;
                        return $"[{attributeType.Name.Replace("Attribute", "")}{(string.IsNullOrEmpty(siUnit) ? "" : ", " + siUnit)}]";
                    }
                }
            }
            return "";
        }

        /***************************************************/

        private static void Comment(StringBuilder sb, string text, string indent)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            foreach (string line in text.Replace("\r", "").Split('\n'))
                sb.AppendLine($"{indent}// {line.Trim()}");
        }

        /***************************************************/

        private static IEnumerable<Type> SafeTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
        }

        /***************************************************/

        // Strongly connected components with more than one file (Tarjan's algorithm).
        private static List<List<string>> FindCycles(Dictionary<string, List<string>> graph)
        {
            int index = 0;
            Dictionary<string, int> indices = new Dictionary<string, int>();
            Dictionary<string, int> lowLinks = new Dictionary<string, int>();
            HashSet<string> onStack = new HashSet<string>();
            Stack<string> stack = new Stack<string>();
            List<List<string>> result = new List<List<string>>();

            void Visit(string node)
            {
                indices[node] = lowLinks[node] = index++;
                stack.Push(node);
                onStack.Add(node);
                foreach (string next in graph.TryGetValue(node, out List<string> edges) ? edges : new List<string>())
                {
                    if (!indices.ContainsKey(next))
                    {
                        Visit(next);
                        lowLinks[node] = Math.Min(lowLinks[node], lowLinks[next]);
                    }
                    else if (onStack.Contains(next))
                    {
                        lowLinks[node] = Math.Min(lowLinks[node], indices[next]);
                    }
                }

                if (lowLinks[node] == indices[node])
                {
                    List<string> component = new List<string>();
                    string member;
                    do
                    {
                        member = stack.Pop();
                        onStack.Remove(member);
                        component.Add(member);
                    } while (member != node);

                    if (component.Count > 1)
                        result.Add(component.OrderBy(c => c, StringComparer.Ordinal).ToList());
                }
            }

            foreach (string node in graph.Keys)
            {
                if (!indices.ContainsKey(node))
                    Visit(node);
            }

            return result;
        }

        /***************************************************/
    }
}
