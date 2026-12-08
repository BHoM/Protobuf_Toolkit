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

using System.Collections.Generic;
using System.ComponentModel;
using BH.oM.Base;

namespace BH.oM.Adapters.Protobuf
{
    [Description("Settings controlling which oM types are turned into Protocol Buffers (.proto) definitions and how they are split into files.")]
    public class ProtoConfig : IObject
    {
        /***************************************************/
        /**** Properties                                ****/
        /***************************************************/

        [Description("Organisations to include. Only assemblies whose AssemblyDescriptionAttribute links to github.com/<organisation>/ are included.")]
        public virtual List<string> OrganisationsToInclude { get; set; } = new List<string> { "BHoM" };

        [Description("Repositories to include, given as organisation/repository, for example BHoM/BHoM for the core object model. \n" +
            "Only assemblies whose AssemblyDescriptionAttribute points to one of these repositories are included. Leave empty to include every repository of the organisations above.")]
        public virtual List<string> RepositoriesToInclude { get; set; } = new List<string>();

        [Description("Root package and folder name of the generated files, for example bhom gives bhom/structure/elements/bar.proto in package bhom.structure.elements.")]
        public virtual string RootPackage { get; set; } = "bhom";

        [Description("If true, each namespace gets its own package and folder, for example BH.oM.Structure.Elements gives package <RootPackage>.structure.elements in <RootPackage>/structure/elements. \n" +
            "If false, each assembly gets one package, for example <RootPackage>.structure in <RootPackage>/structure. \n" +
            "Either way each type is written to a file of its own, named after it, e.g. <RootPackage>/structure/elements/bar.proto. Types referencing each other in a cycle share a file, \n" +
            "in the package of their common parent namespace if they come from several. Unions are resolved per assembly.")]
        public virtual bool SplitByNamespace { get; set; } = true;

        [Description("Groups of assemblies and namespaces that share one package instead of one package per namespace or assembly. \n" +
            "Unions are resolved per group: an interface of a group gets typed slots for all implementations in the group.")]
        public virtual List<ProtoFileGroup> FileGroups { get; set; } = new List<ProtoFileGroup>();

        [Description("Full names of interfaces or abstract classes whose properties are left out when the implementations live in other assemblies, for example BH.oM.Base.IFragment. \n" +
            "The field number of a skipped property is reserved so the property can be added later without breaking compatibility.")]
        public virtual List<string> SkippedUnionTypes { get; set; } = new List<string>();

        [Description("Full names of interfaces or abstract classes that are always exchanged as google.protobuf.Any, for example BH.oM.Base.IFragment. \n" +
            "Use this for open sets of implementations that live in many files, including other toolkits. The field is marked with the any_of option naming the interface.")]
        public virtual List<string> OpenUnionTypes { get; set; } = new List<string>();

        [Description("Full names of interfaces or abstract classes that are always exchanged as the typed union of their own file, for example BH.oM.Geometry.IGeometry. \n" +
            "Implementations in other assemblies have no slot and are not exchanged.")]
        public virtual List<string> ClosedUnionTypes { get; set; } = new List<string>();

        [Description("Full names of types that are not generated, for example BH.oM.Data.Collections.Table. \n" +
            "Properties using them are not exchanged and their field numbers are reserved; unions leave them out and reserve their slots. \n" +
            "Exceptions and attributes are never generated, whatever this says.")]
        public virtual List<string> ExcludedTypes { get; set; } = new List<string>();

        [Description("Namespaces whose types, including those of their sub-namespaces, are not generated, for example BH.oM.Programming. \n" +
            "Handled as if each of their types were in ExcludedTypes.")]
        public virtual List<string> ExcludedNamespaces { get; set; } = new List<string>();

        [Description("If true, a property typed as an interface whose implementations live in the file of the property owner and its dependencies gets a union defined in the owner's file, rather than falling back to google.protobuf.Any.")]
        public virtual bool ConsumerSideUnions { get; set; } = true;

        /***************************************************/
    }
}
