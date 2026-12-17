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
using BH.Engine.Adapters.Protobuf.Objects;
using BH.oM.Base.Attributes;
using Google.Protobuf.Reflection;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Returns the properties of a type that are not part of its protobuf message, for example properties typed as interfaces implemented in other files, or as .NET types without a protobuf equivalent.")]
        [Input("type", "The C# type to check.")]
        [Input("schemaFile", "Path of a compiled descriptor set (.protoset). If empty, the installed schemas are used.")]
        [Output("properties", "Names of the properties that are not exchanged.")]
        public static List<string> NotExchangedProperties(this Type type, string schemaFile = "")
        {
            if (type == null)
                return new List<string>();

            ProtoSchema schema = ProtoSchema.Find(type, schemaFile);
            if (schema == null)
                return new List<string>();

            Dictionary<string, FieldDescriptor> fields = schema.PropertyFields(schema.MessageOf(type));
            return type.ProtoPropertiesByName().Keys.Where(p => !fields.ContainsKey(p)).ToList();
        }

        /***************************************************/
    }
}
