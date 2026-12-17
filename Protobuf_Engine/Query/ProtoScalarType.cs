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
using System.Drawing;
using BH.oM.Base.Attributes;

namespace BH.Engine.Adapters.Protobuf
{
    public static partial class Query
    {
        /***************************************************/
        /**** Public Methods                            ****/
        /***************************************************/

        [Description("Protobuf type of the values of a C# type that have a fixed encoding, the same in every schema. " +
            "The generated .proto files declare the fields with this type, and the protobuf writer and reader encode and decode the values with it.")]
        [Input("type", "The C# type. A nullable type gives the protobuf type of its underlying type.")]
        [Output("protoType", "Protobuf type, e.g. int32, string or google.protobuf.Timestamp. Null for types written as messages, and for the enums of the oM, which are protobuf enums.")]
        public static string ProtoScalarType(this Type type)
        {
            if (type == null)
                return null;

            type = Nullable.GetUnderlyingType(type) ?? type;

            // Enums of other libraries: the name of the value.
            if (type.IsEnum)
                return type.IsProtoEnum() ? null : "string";

            return m_ProtoScalarTypes.TryGetValue(type, out string protoType) ? protoType : null;
        }

        /***************************************************/
        /**** Private Fields                            ****/
        /***************************************************/

        private static readonly Dictionary<Type, string> m_ProtoScalarTypes = new Dictionary<Type, string>
        {
            { typeof(bool), "bool" },
            { typeof(double), "double" },
            { typeof(decimal), "double" },
            { typeof(float), "float" },
            { typeof(int), "int32" },
            { typeof(short), "int32" },
            { typeof(byte), "int32" },
            { typeof(sbyte), "int32" },
            { typeof(long), "int64" },
            { typeof(uint), "uint32" },
            { typeof(ushort), "uint32" },
            { typeof(ulong), "uint64" },
            { typeof(string), "string" },
            { typeof(char), "string" },
            { typeof(Guid), "string" },
            { typeof(Type), "string" }, // Full name
            { typeof(DateTime), "google.protobuf.Timestamp" },
            { typeof(DateTimeOffset), "google.protobuf.Timestamp" },
            { typeof(TimeSpan), "google.protobuf.Duration" },
            { typeof(Color), "fixed32" }, // ARGB
        };

        /***************************************************/
    }
}
