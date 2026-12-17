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
using System.IO;
using System.Linq;
using BH.Engine.Adapters.Protobuf.Objects;
using BH.oM.Base.Attributes;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Returns the folder the compiled protobuf schemas (.protoset descriptor sets) are installed in: the Protobuf folder of the BHoM resources folder.")]
        [Output("folder", "The folder holding the installed schemas.")]
        public static string SchemaFolder()
        {
            return Path.Combine(BH.Engine.Base.Query.BHoMFolderResources(), "Protobuf");
        }

        /***************************************************/

        [Description("Checks whether a type has a protobuf definition, and can therefore be converted to and from protobuf.")]
        [Input("type", "The C# type to check.")]
        [Input("schemaFile", "Path of a compiled descriptor set (.protoset). If empty, the installed schemas are checked.")]
        [Output("isInSchema", "True if the type has a protobuf message.")]
        public static bool IsInSchema(this Type type, string schemaFile = "")
        {
            return type != null && ProtoSchema.Find(type, schemaFile, true) != null;
        }

        /***************************************************/

        [Description("Returns the full names of the C# classes that have a protobuf message in a schema.")]
        [Input("schemaFile", "Path of a compiled descriptor set (.protoset). If empty, all registered schemas are used: those installed and those added with AddProtobufSchema.")]
        [Output("types", "Full names of the C# classes with a protobuf message.")]
        public static List<string> TypesInSchema(string schemaFile = "")
        {
            IEnumerable<ProtoSchema> schemas = string.IsNullOrWhiteSpace(schemaFile)
                ? ProtoSchema.Registered()
                : new[] { ProtoSchema.Load(schemaFile) }.Where(s => s != null);

            return schemas.SelectMany(s => s.MessagesByType.Keys).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        }

        /***************************************************/
    }
}
